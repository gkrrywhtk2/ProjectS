"""Development-only Sign in with Apple, backed by the existing game player ID."""
import base64
import hashlib
import hmac
import json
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


def verify_token(token, audience, keys, nonce=None):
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
        if (value["iss"] != ISSUER or value["aud"] != audience or value["exp"] <= time.time()
                or not isinstance(value["sub"], str) or not value["sub"]
                or nonce is not None and not hmac.compare_digest(value.get("nonce", ""), nonce)):
            raise ValueError()
        return value["sub"]
    except (rsa.VerificationError, ValueError, TypeError, AttributeError, KeyError, StopIteration):
        raise BossError("APPLE_PROOF_INVALID", 401) from None


class AppleAuth:
    def __init__(self, table, db, pool, secret_arn, region, provider="login.projects.apple"):
        self.table, self.db = table, db
        self.pool, self.secret_arn, self.region, self.provider = pool, secret_arn, region, provider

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
            raise BossError("APPLE_ACCOUNT_CHANGED", 409) from None

    def config(self):
        if not self.secret_arn:
            raise BossError("APPLE_UNAVAILABLE", 503)
        value = json.loads(boto3.client("secretsmanager").get_secret_value(SecretId=self.secret_arn)["SecretString"])
        if not value.get("clientId") or not value.get("clientSecret"):
            raise BossError("APPLE_UNAVAILABLE", 503)
        return value

    def challenge(self, mode, identity=None):
        config = self.config()
        if mode == "link" and (not identity or not config.get("allowLink", False)):
            raise BossError("APPLE_UNAVAILABLE", 503)
        if mode not in ("link", "sign-in"):
            raise BossError("APPLE_REQUEST_INVALID", 400)
        challenge = secrets.token_urlsafe(32)
        nonce = secrets.token_urlsafe(32)
        self.table.put_item(Item={**item_key("apple-challenge", challenge), "nonce": nonce,
                                  "mode": mode, "identity": identity or "",
                                  "expiresAt": int(time.time()) + CHALLENGE_SECONDS})
        return {"challenge": challenge, "nonce": nonce}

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
        return digest(config["clientId"] + ":" + subject)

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

    def new_session(self, subject, player, cognito, value):
        reply = self.prepare_session(subject, player, cognito, value)
        token = secrets.token_urlsafe(32)
        session = {**item_key("apple-session", digest(token)), "subject": subject,
                   "playerId": player, "identityId": reply["identityId"],
                   "expiresAt": int(time.time()) + SESSION_SECONDS}
        return {**reply, "refreshToken": token}, self.put(session)

    def sign_in(self, payload):
        config = self.config()
        subject = self.proof(payload, "sign-in", None, config)
        account_key = item_key("apple-subject", subject)
        account = self.read(account_key)
        if not account:
            if not config.get("allowSignup", False):
                raise BossError("APPLE_NOT_LINKED", 409)
            pending = secrets.token_urlsafe(32)
            self.table.put_item(Item={**item_key("apple-signup", digest(pending)), "subject": subject,
                                      "expiresAt": int(time.time()) + CHALLENGE_SECONDS})
            return {"signupTicket": pending}
        return self.open_account(subject, account)

    def open_account(self, subject, account):
        cognito, value = self.cognito(subject)
        if value["IdentityId"] != account["identityId"]:
            raise BossError("APPLE_ACCOUNT_CHANGED", 409)
        reply, session = self.new_session(subject, account["playerId"], cognito, value)
        self.commit([session, self.check(retired_player_key(account["playerId"]), "attribute_not_exists(pk)")])
        return reply

    def finish_signup(self, payload):
        if not self.config().get("allowSignup", False):
            raise BossError("APPLE_NOT_LINKED", 409)
        ticket = payload.get("signupTicket")
        entry = self.read(item_key("apple-signup", digest(ticket))) if valid_secret(ticket) else None
        if not entry or entry["expiresAt"] < time.time():
            raise BossError("APPLE_CHALLENGE_EXPIRED", 409)
        subject = entry["subject"]
        key = item_key("apple-subject", subject)
        account = self.read(key)
        if account:
            # A signup confirmation must not open a guest which won a concurrent link.
            if account.get("signupTicket") != digest(ticket):
                raise BossError("APPLE_ACCOUNT_CHANGED", 409)
            return self.open_account(subject, account)
        player = str(uuid.uuid4())
        cognito, value = self.cognito(subject)
        reply, session = self.new_session(subject, player, cognito, value)
        self.commit([
            self.put({**key, "playerId": player, "identityId": value["IdentityId"], "signupTicket": digest(ticket)}),
            self.put({**identity_key(value["IdentityId"]), "playerId": player, "appleSubject": subject}),
            self.put({**item_key("apple-player", player), "subject": subject}), session,
        ])
        return reply

    def link(self, identity, payload):
        config = self.config()
        if not config.get("allowLink", False):
            raise BossError("APPLE_UNAVAILABLE", 503)
        key = identity_key(identity)
        mapping = self.read(key)
        version = payload.get("snapshotVersion")
        if not mapping or mapping.get("appleSubject") or mapping.get("appleLinked") or type(version) is not int or version < 0:
            raise BossError("APPLE_ACCOUNT_CHANGED", 409)
        player = mapping["playerId"]
        subject = self.proof(payload, "link", identity, config)
        account_key = item_key("apple-subject", subject)
        if self.read(account_key):
            raise BossError("APPLE_ALREADY_LINKED", 409)
        cognito, value = self.cognito(subject)
        reply, session = self.new_session(subject, player, cognito, value)
        if value["IdentityId"] == identity:
            raise BossError("APPLE_ACCOUNT_CHANGED", 409)
        self.commit([
            self.put({**account_key, "playerId": player, "identityId": value["IdentityId"]}),
            self.put({**item_key("apple-player", player), "subject": subject}),
            self.put({**identity_key(value["IdentityId"]), "playerId": player, "appleSubject": subject}),
            self.check(retired_player_key(player), "attribute_not_exists(pk)"),
            self.check({"pk": "player#" + player, "sk": "player-snapshot"}, "snapshotVersion = :version",
                       {":version": version}),
            {"Update": {"TableName": self.table.name, "Key": encoded(key),
                        "UpdateExpression": "SET appleLinked = :yes",
                        "ConditionExpression": "playerId = :player AND attribute_not_exists(appleLinked)",
                        "ExpressionAttributeValues": encoded({":yes": True, ":player": player})}},
            session,
        ])
        return reply

    def session(self, token, allow_rotated=False):
        value = self.read(item_key("apple-session", digest(token))) if valid_secret(token) else None
        if not value or value["expiresAt"] <= time.time() or value.get("rotatedTo") and not allow_rotated:
            raise BossError("APPLE_SESSION_EXPIRED", 401)
        return value

    def refresh(self, payload):
        token, next_token = payload.get("refreshToken"), payload.get("nextToken")
        if not valid_secret(next_token) or token == next_token:
            raise BossError("APPLE_REQUEST_INVALID", 400)
        entry = self.session(token, allow_rotated=True)
        next_hash = digest(next_token)
        previous_rotation = entry.get("rotatedTo")
        if previous_rotation and not hmac.compare_digest(previous_rotation, next_hash):
            raise BossError("APPLE_SESSION_EXPIRED", 401)
        subject, player = entry["subject"], entry["playerId"]
        cognito, value = self.cognito(subject)
        if value["IdentityId"] != entry["identityId"] or self.read(retired_player_key(player)):
            raise BossError("APPLE_SESSION_EXPIRED", 401)
        reply = self.prepare_session(subject, player, cognito, value)
        if previous_rotation:
            self.session(next_token)
            return reply
        replacement = {**entry, **item_key("apple-session", next_hash)}
        self.commit([
            self.put(replacement),
            {"Update": {"TableName": self.table.name, "Key": encoded(item_key("apple-session", digest(token))),
                        "UpdateExpression": "SET rotatedTo = :next, expiresAt = :retryUntil",
                        "ConditionExpression": "attribute_exists(pk) AND attribute_not_exists(rotatedTo)",
                        "ExpressionAttributeValues": encoded({":next": next_hash, ":retryUntil": min(entry["expiresAt"], int(time.time()) + 300)})}},
            self.check(retired_player_key(player), "attribute_not_exists(pk)"),
        ])
        return reply

    def logout(self, payload):
        token = payload.get("refreshToken")
        if valid_secret(token):
            self.table.delete_item(Key=item_key("apple-session", digest(token)))
        return {"completed": True}

    def authorize(self, identity, token):
        mapping = self.read(identity_key(identity))
        if mapping and mapping.get("appleLinked"):
            raise BossError("APPLE_SIGN_IN_REQUIRED", 403)
        if mapping and mapping.get("appleSubject"):
            session = self.session(token)
            if session["identityId"] != identity or session["playerId"] != mapping["playerId"]:
                raise BossError("APPLE_SESSION_EXPIRED", 401)
        return mapping
