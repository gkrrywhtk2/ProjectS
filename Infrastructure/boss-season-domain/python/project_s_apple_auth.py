"""Sign in with Apple, backed by the existing game player ID."""
import base64
import hashlib
import hmac
import json
import os
import re
import secrets
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid

import boto3
from botocore.exceptions import ClientError
from project_s_account_reset import encoded, retired_player_key
from project_s_boss.domain import BossError
from project_s_account_withdrawal import Withdrawal
from project_s_single_session import SingleSession

ISSUER = "https://appleid.apple.com"
SESSION_HEADER = "x-projects-apple-session"
SESSION_SECONDS = 30 * 86400
CHALLENGE_SECONDS = 300


def digest(value):
    return hashlib.sha256(value.encode("utf-8")).hexdigest()


def decode(value):
    return base64.urlsafe_b64decode(value + "=" * (-len(value) % 4))


def item_key(prefix, value):
    return {"pk": prefix + "#" + value, "sk": "auth"}


def identity_key(identity):
    return {"pk": "identity#" + identity, "sk": "mapping"}


def valid_secret(value):
    return isinstance(value, str) and 32 <= len(value) <= 120 and value.isascii()


def apple_client_secret(config, now):
    """Sign a short-lived Apple client secret with a server-only P-256 key."""
    from cryptography.hazmat.primitives import hashes, serialization
    from cryptography.hazmat.primitives.asymmetric import ec, utils

    team_id, key_id, client_id, pem = (config.get("teamId"), config.get("keyId"),
                                        config.get("clientId"), config.get("privateKey"))
    if (not isinstance(team_id, str) or not re.fullmatch(r"[A-Z0-9]{10}", team_id)
            or not isinstance(key_id, str) or not re.fullmatch(r"[A-Z0-9]{10}", key_id)
            or not isinstance(client_id, str) or not re.fullmatch(r"[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+", client_id)
            or not isinstance(pem, str) or type(now) is not int or now <= 0):
        raise ValueError("Invalid Apple signing configuration")
    key = serialization.load_pem_private_key(pem.encode("utf-8"), password=None)
    if not isinstance(key, ec.EllipticCurvePrivateKey) or not isinstance(key.curve, ec.SECP256R1):
        raise ValueError("Invalid Apple signing key")

    def part(value):
        return base64.urlsafe_b64encode(json.dumps(value, separators=(",", ":")).encode()).rstrip(b"=")

    signing_input = b".".join((part({"alg": "ES256", "kid": key_id, "typ": "JWT"}),
        part({"iss": team_id, "iat": now, "exp": now + 600, "aud": ISSUER, "sub": client_id})))
    der_signature = key.sign(signing_input, ec.ECDSA(hashes.SHA256()))
    r, s = utils.decode_dss_signature(der_signature)
    signature = r.to_bytes(32, "big") + s.to_bytes(32, "big")
    return (signing_input + b"." + base64.urlsafe_b64encode(signature).rstrip(b"=")).decode("ascii")


def verify_token(token, audience, keys, nonce=None, issuers=(ISSUER,), error_code="APPLE_PROOF_INVALID"):
    import rsa

    try:
        header, claims, signature = token.split(".")
        header_data = json.loads(decode(header))
        value = json.loads(decode(claims))
        key = next(k for k in keys if k["kid"] == header_data["kid"] and k["kty"] == "RSA")
        if header_data["alg"] != "RS256":
            raise ValueError()
        public_key = rsa.PublicKey(int.from_bytes(decode(key["n"]), "big"),
                                   int.from_bytes(decode(key["e"]), "big"))
        if rsa.verify((header + "." + claims).encode("ascii"), decode(signature), public_key) != "SHA-256":
            raise ValueError()
        audiences = (audience,) if isinstance(audience, str) else audience
        if (not isinstance(audiences, (tuple, list)) or not audiences
                or any(not isinstance(item, str) or not item for item in audiences)):
            raise ValueError()
        if (value["iss"] not in issuers or not isinstance(value["aud"], str)
                or value["aud"] not in audiences or value["exp"] <= time.time()
                or not isinstance(value["sub"], str) or not value["sub"]
                or nonce is not None and not hmac.compare_digest(value.get("nonce", ""), nonce)):
            raise ValueError()
        return value["sub"]
    except (rsa.VerificationError, ValueError, TypeError, AttributeError, KeyError, StopIteration):
        raise BossError(error_code, 401) from None


class ProviderAuth:
    def key(self, kind, value):
        return item_key(self.prefix + "-" + kind, value)

    def error(self, code, status):
        return BossError(self.prefix.upper() + "_" + code, status)

    def __init__(self, table, db, pool, region, provider, prefix):
        self.table, self.db = table, db
        self.pool, self.region, self.provider, self.prefix = pool, region, provider, prefix
        self.withdrawal = Withdrawal(table, db)
        self.presence = SingleSession(table)
        self.subject_field = prefix + "Subject"
        self.linked_field = prefix + "Linked"

    def read(self, key):
        return self.table.get_item(Key=key, ConsistentRead=True).get("Item")

    def put(self, item):
        return {"Put": {"TableName": self.table.name, "Item": encoded(item),
                        "ConditionExpression": "attribute_not_exists(pk)"}}

    def check(self, key, condition, values=None):
        check = {"TableName": self.table.name, "Key": encoded(key), "ConditionExpression": condition}
        if values is not None:
            check["ExpressionAttributeValues"] = encoded(values)
        return {"ConditionCheck": check}

    def commit(self, actions):
        try:
            self.db.transact_write_items(TransactItems=actions)
        except ClientError as error:
            if error.response["Error"]["Code"] != "TransactionCanceledException":
                raise
            for action in actions:
                item = action.get("Put", {}).get("Item", {})
                if item.get("sk", {}).get("S") != "provider-session-presence":
                    continue
                player = item.get("pk", {}).get("S", "").removeprefix("player#")
                family = item.get("family", {}).get("S")
                if player and family and self.presence.invalidate_other(player, family):
                    raise self.error("DUPLICATE_SESSION", 409) from None
            raise self.error("ACCOUNT_CHANGED", 409) from None

    @staticmethod
    def presence_enabled():
        return os.environ.get("PROJECT_S_SINGLE_SESSION") == "true"

    def challenge(self, mode, identity=None):
        config = self.config()
        if mode == "link" and (not identity or not config.get("allowLink", False)):
            raise self.error("UNAVAILABLE", 503)
        if mode not in ("link", "sign-in"):
            raise self.error("REQUEST_INVALID", 400)
        challenge = secrets.token_urlsafe(32)
        nonce = secrets.token_urlsafe(32)
        self.table.put_item(Item={**self.key("challenge", challenge), "nonce": nonce,
                                  "mode": mode, "identity": identity or "",
                                  "expiresAt": int(time.time()) + CHALLENGE_SECONDS})
        return {"challenge": challenge, "nonce": nonce}

    def cognito(self, subject):
        client = boto3.client("cognito-identity", region_name=self.region)
        value = client.get_open_id_token_for_developer_identity(
            IdentityPoolId=self.pool, Logins={self.provider: subject}, TokenDuration=900)
        return client, value

    def prepare_session(self, subject, player, cognito, value):
        credentials = cognito.get_credentials_for_identity(
            IdentityId=value["IdentityId"],
            Logins={"cognito-identity.amazonaws.com": value["Token"]})["Credentials"]
        return {"playerId": player, "identityId": value["IdentityId"],
                "accessKeyId": credentials["AccessKeyId"], "secretKey": credentials["SecretKey"],
                "sessionToken": credentials["SessionToken"],
                "expiresAt": int(credentials["Expiration"].timestamp())}

    def new_session(self, subject, player, cognito, value, epoch=None, prepared=None):
        reply = prepared or self.prepare_session(subject, player, cognito, value)
        token = secrets.token_urlsafe(32)
        session = {**self.key("session", digest(token)), "sessionFamily": digest(token), "subject": subject,
                   "playerId": player, "identityId": reply["identityId"],
                   "expiresAt": int(time.time()) + SESSION_SECONDS}
        if epoch:
            session["sessionEpoch"] = epoch
        actions = [self.put(session), self.session_index(session)]
        if self.presence_enabled():
            session["presenceRequired"] = True
            actions[0] = self.put(session)
            lease = self.presence.acquire_action(player, session["sessionFamily"])
            if lease is None:
                if self.presence.invalidate_other(player, session["sessionFamily"]):
                    raise self.error("DUPLICATE_SESSION", 409)
                raise self.error("ACCOUNT_CHANGED", 409)
            actions.append(lease)
        return {**reply, "refreshToken": token}, actions

    def session_index(self, session):
        return self.put({"pk": "player#" + session["playerId"],
                         "sk": "auth-index#" + session["pk"], "expiresAt": session["expiresAt"]})

    def sign_in(self, payload):
        config = self.config()
        subject, fields = self.proof_fields(self.proof(payload, "sign-in", None, config))
        account_key = self.key("subject", subject)
        account = self.read(account_key)
        if not account:
            if not config.get("allowSignup", False):
                raise self.error("NOT_LINKED", 409)
            pending = secrets.token_urlsafe(32)
            self.table.put_item(Item={**self.key("signup", digest(pending)), "subject": subject, **fields,
                                      "expiresAt": int(time.time()) + CHALLENGE_SECONDS})
            return {"signupTicket": pending}
        return self.open_account(subject, account, fields=fields)

    @staticmethod
    def proof_fields(proof):
        return proof if isinstance(proof, tuple) else (proof, {})

    def open_account(self, subject, account, explicit=True, fields=None):
        cognito, value = self.cognito(subject)
        if value["IdentityId"] != account["identityId"]:
            account = self.reconcile_identity_change(subject, account, value["IdentityId"])
            if not account:
                raise self.error("ACCOUNT_CHANGED", 409)
        player = account["playerId"]
        prepared = self.prepare_session(subject, player, cognito, value)
        if explicit:
            epoch, guards = self.withdrawal.sign_in(player)
        else:
            epoch, guards = None, [self.withdrawal.authorize(player)]
        reply, session = self.new_session(subject, player, cognito, value, epoch, prepared)
        if fields:
            guards.append({"Update": {"TableName": self.table.name, "Key": encoded(self.key("subject", subject)),
                "UpdateExpression": "SET revocationCiphertext = :token",
                "ConditionExpression": "playerId = :p",
                "ExpressionAttributeValues": encoded({":token": fields["revocationCiphertext"], ":p": player})}})
        self.commit([*session, *guards, self.check(retired_player_key(player), "attribute_not_exists(pk)")])
        return reply

    def reconcile_identity_change(self, subject, account, identity):
        """Provider-specific identity migrations are denied unless explicitly implemented."""
        return None

    def finish_signup(self, payload):
        if not self.config().get("allowSignup", False):
            raise self.error("NOT_LINKED", 409)
        ticket = payload.get("signupTicket")
        entry = self.read(self.key("signup", digest(ticket))) if valid_secret(ticket) else None
        if not entry or entry["expiresAt"] < time.time():
            raise self.error("CHALLENGE_EXPIRED", 409)
        subject = entry["subject"]
        key = self.key("subject", subject)
        account = self.read(key)
        if account:
            # A signup confirmation must not open a guest which won a concurrent link.
            if account.get("signupTicket") != digest(ticket):
                raise self.error("ACCOUNT_CHANGED", 409)
            return self.open_account(subject, account, explicit=False)
        player = str(uuid.uuid4())
        cognito, value = self.cognito(subject)
        reply, session = self.new_session(subject, player, cognito, value)
        self.commit([
            self.put({**key, "playerId": player, "identityId": value["IdentityId"], "signupTicket": digest(ticket),
                      **({"revocationCiphertext": entry["revocationCiphertext"]} if entry.get("revocationCiphertext") else {})}),
            self.put({**identity_key(value["IdentityId"]), "playerId": player, self.subject_field: subject}),
            self.put({**self.key("player", player), "subject": subject}), *session,
        ])
        return reply

    def session(self, token, allow_rotated=False):
        value = self.read(self.key("session", digest(token))) if valid_secret(token) else None
        if not value or value["expiresAt"] <= time.time() or value.get("rotatedTo") and not allow_rotated:
            raise self.error("SESSION_EXPIRED", 401)
        # Sessions created before protection was enabled cannot participate in
        # the lease. Retire them permanently on first use so disabling the
        # feature later cannot silently make an already-rejected token valid.
        if self.presence_enabled() and value.get("presenceRequired") is not True:
            self.table.delete_item(Key=self.key("session", digest(token)))
            raise self.error("SESSION_EXPIRED", 401)
        if value.get("presenceRequired") is True or self.presence_enabled():
            family = value.get("sessionFamily")
            if (value.get("presenceRequired") is not True or not isinstance(family, str)
                    or not self.presence.touch(value["playerId"], family)):
                raise self.error("SESSION_EXPIRED", 401)
        return value

    def presence_guard(self, session):
        if session.get("presenceRequired") is not True and not self.presence_enabled():
            return None
        if session.get("presenceRequired") is not True or not session.get("sessionFamily"):
            raise self.error("SESSION_EXPIRED", 401)
        return self.presence.guard(session["playerId"], session["sessionFamily"])

    def refresh(self, payload):
        token, next_token = payload.get("refreshToken"), payload.get("nextToken")
        if not valid_secret(next_token) or token == next_token:
            raise self.error("REQUEST_INVALID", 400)
        entry = self.session(token, allow_rotated=True)
        next_hash = digest(next_token)
        previous_rotation = entry.get("rotatedTo")
        if previous_rotation and not hmac.compare_digest(previous_rotation, next_hash):
            raise self.error("SESSION_EXPIRED", 401)
        subject, player = entry["subject"], entry["playerId"]
        try:
            withdrawal_guard = self.withdrawal.authorize(player, entry.get("sessionEpoch"))
        except BossError:
            raise self.error("SESSION_EXPIRED", 401) from None
        cognito, value = self.cognito(subject)
        if value["IdentityId"] != entry["identityId"] or self.read(retired_player_key(player)):
            raise self.error("SESSION_EXPIRED", 401)
        reply = self.prepare_session(subject, player, cognito, value)
        if previous_rotation:
            self.session(next_token)
            return reply
        replacement = {**entry, **self.key("session", next_hash),
                       "sessionFamily": entry.get("sessionFamily") or digest(token)}
        presence = self.presence_guard(entry)
        self.commit([
            self.put(replacement), self.session_index(replacement),
            {"Update": {"TableName": self.table.name, "Key": encoded(self.key("session", digest(token))),
                        "UpdateExpression": "SET rotatedTo = :next, expiresAt = :retryUntil",
                        "ConditionExpression": "attribute_exists(pk) AND attribute_not_exists(rotatedTo)",
                        "ExpressionAttributeValues": encoded({":next": next_hash, ":retryUntil": min(entry["expiresAt"], int(time.time()) + 300)})}},
            self.check(retired_player_key(player), "attribute_not_exists(pk)"), withdrawal_guard,
            *([{"ConditionCheck": {"TableName": self.table.name, "Key": encoded(presence[0]),
                  "ConditionExpression": presence[1], "ExpressionAttributeValues": encoded(presence[2]),
                  "ExpressionAttributeNames": presence[3]}}] if presence else []),
        ])
        return reply

    def logout(self, payload):
        token = payload.get("refreshToken")
        if valid_secret(token):
            session_key = self.key("session", digest(token))
            entry = self.read(session_key)
            if entry and entry.get("presenceRequired") is True:
                try:
                    self.db.transact_write_items(TransactItems=[
                        {"Delete": {"TableName": self.table.name, "Key": encoded(session_key)}},
                        self.presence.release_action(entry["playerId"], entry["sessionFamily"]),
                    ])
                except ClientError as error:
                    if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
                        raise
                    # A newer family may already own the lease; never close it.
                    self.table.delete_item(Key=session_key)
            else:
                self.table.delete_item(Key=session_key)
        return {"completed": True}

    def authorize(self, identity, token):
        return self.authorize_mapping(identity, token, self.read(identity_key(identity)))

    def authorize_mapping(self, identity, token, mapping):
        if mapping and mapping.get(self.linked_field):
            raise self.error("SIGN_IN_REQUIRED", 403)
        if mapping and mapping.get(self.subject_field):
            session = self.session(token)
            if session["identityId"] != identity or session["playerId"] != mapping["playerId"]:
                raise self.error("SESSION_EXPIRED", 401)
        return mapping

class AppleAuth(ProviderAuth):
    def __init__(self, table, db, pool, secret_arn, region, provider="login.projects.apple"):
        super().__init__(table, db, pool, region, provider, "apple")
        self.secret_arn = secret_arn

    def config(self):
        if not self.secret_arn:
            raise BossError("APPLE_UNAVAILABLE", 503)
        value = json.loads(boto3.client("secretsmanager").get_secret_value(SecretId=self.secret_arn)["SecretString"])
        if not isinstance(value, dict):
            raise BossError("APPLE_UNAVAILABLE", 503)
        if "privateKey" in value:
            try:
                signed = apple_client_secret(value, int(time.time()))
            except (ImportError, ValueError, TypeError, AttributeError, KeyError):
                raise BossError("APPLE_UNAVAILABLE", 503) from None
            value = {key: item for key, item in value.items() if key != "privateKey"}
            value["clientSecret"] = signed
        if not value.get("clientId") or not value.get("clientSecret"):
            raise BossError("APPLE_UNAVAILABLE", 503)
        return value

    def proof(self, payload, mode, identity, config):
        challenge = payload.get("challenge")
        token, code = payload.get("identityToken"), payload.get("authorizationCode")
        if (not valid_secret(challenge) or not isinstance(token, str) or not 0 < len(token) <= 8192
                or not isinstance(code, str) or not 0 < len(code) <= 2048):
            raise BossError("APPLE_REQUEST_INVALID", 400)
        key = item_key("apple-challenge", challenge)
        entry = self.read(key)
        if (not entry or entry["expiresAt"] < time.time() or entry["mode"] != mode
                or entry["identity"] != (identity or "")):
            raise BossError("APPLE_CHALLENGE_EXPIRED", 409)
        try:
            self.table.delete_item(Key=key, ConditionExpression="attribute_exists(pk)")
        except ClientError as error:
            if error.response["Error"]["Code"] != "ConditionalCheckFailedException":
                raise
            raise BossError("APPLE_CHALLENGE_EXPIRED", 409) from None
        try:
            with urllib.request.urlopen(ISSUER + "/auth/keys", timeout=5) as response:
                keys = json.load(response)["keys"]
            subject = verify_token(token, config["clientId"], keys, entry["nonce"])
            form = urllib.parse.urlencode({"client_id": config["clientId"], "client_secret": config["clientSecret"],
                                          "code": code, "grant_type": "authorization_code"}).encode()
            request = urllib.request.Request(ISSUER + "/auth/token", data=form, method="POST")
            with urllib.request.urlopen(request, timeout=7) as response:
                exchanged = json.load(response)
            if verify_token(exchanged["id_token"], config["clientId"], keys) != subject:
                raise BossError("APPLE_PROOF_INVALID", 401)
        except urllib.error.HTTPError as error:
            raise BossError("APPLE_PROOF_INVALID" if error.code == 400 else "APPLE_UNAVAILABLE",
                            401 if error.code == 400 else 503) from None
        except (OSError, KeyError):
            raise BossError("APPLE_UNAVAILABLE", 503) from None
        hashed_subject = digest(config["clientId"] + ":" + subject)
        token, kms_key = exchanged.get("refresh_token"), os.environ.get("APPLE_WITHDRAWAL_KEY_ID")
        if not token or not kms_key:
            return hashed_subject
        sealed = boto3.client("kms").encrypt(KeyId=kms_key, Plaintext=token.encode(),
                                              EncryptionContext={"ProjectS": "AppleAccountWithdrawal"})["CiphertextBlob"]
        return hashed_subject, {"revocationCiphertext": base64.b64encode(sealed).decode("ascii")}

    def revoke_for_withdrawal(self, sealed):
        config = self.config()
        token = boto3.client("kms").decrypt(KeyId=os.environ["APPLE_WITHDRAWAL_KEY_ID"],
            CiphertextBlob=base64.b64decode(sealed),
            EncryptionContext={"ProjectS": "AppleAccountWithdrawal"})["Plaintext"].decode()
        form = urllib.parse.urlencode({"client_id": config["clientId"], "client_secret": config["clientSecret"],
                                      "token_type_hint": "refresh_token", "token": token}).encode()
        request = urllib.request.Request(ISSUER + "/auth/revoke", data=form, method="POST")
        with urllib.request.urlopen(request, timeout=5):
            pass

    def link(self, identity, payload, guest_epoch=None):
        config = self.config()
        if not config.get("allowLink", False):
            raise BossError("APPLE_UNAVAILABLE", 503)
        key = identity_key(identity)
        mapping = self.read(key)
        version = payload.get("snapshotVersion")
        if (not mapping or mapping.get("appleSubject") or mapping.get("appleLinked") or mapping.get("googleLinked") or mapping.get("googleSubject")
                or type(version) is not int or version < 0):
            raise BossError("APPLE_ACCOUNT_CHANGED", 409)
        player = mapping["playerId"]
        withdrawal_guard = self.withdrawal.authorize(player, guest_epoch)
        subject, fields = self.proof_fields(self.proof(payload, "link", identity, config))
        account_key = item_key("apple-subject", subject)
        if self.read(account_key):
            raise BossError("APPLE_ALREADY_LINKED", 409)
        cognito, value = self.cognito(subject)
        reply, session = self.new_session(subject, player, cognito, value, guest_epoch)
        if value["IdentityId"] == identity:
            raise BossError("APPLE_ACCOUNT_CHANGED", 409)
        self.commit([
            self.put({**account_key, "playerId": player, "identityId": value["IdentityId"], "guestIdentityId": identity, **fields}),
            withdrawal_guard,
            self.put({**item_key("apple-player", player), "subject": subject}),
            self.put({**identity_key(value["IdentityId"]), "playerId": player, "appleSubject": subject}),
            self.check(retired_player_key(player), "attribute_not_exists(pk)"),
            self.check(item_key("google-player", player), "attribute_not_exists(pk)"),
            self.check({"pk": "player#" + player, "sk": "player-snapshot"}, "snapshotVersion = :version",
                       {":version": version}),
            {"Update": {"TableName": self.table.name, "Key": encoded(key),
                        "UpdateExpression": "SET appleLinked = :yes",
                        "ConditionExpression": "playerId = :player AND attribute_not_exists(appleLinked) AND attribute_not_exists(googleLinked)",
                        "ExpressionAttributeValues": encoded({":yes": True, ":player": player})}},
            *session,
        ])
        return reply
