"""Google identity verification and account linking for the game backend."""
import json
import time
import urllib.request

from project_s_account_reset import encoded, retired_player_key
from project_s_apple_auth import ProviderAuth, digest, identity_key, valid_secret, verify_token

SESSION_HEADER = "x-projects-google-session"
ISSUERS = ("accounts.google.com", "https://accounts.google.com")
KEYS_URL = "https://www.googleapis.com/oauth2/v3/certs"


class GoogleAuth(ProviderAuth):
    def __init__(self, table, db, pool, audience, region, allow_signup=False, allow_link=False,
                 additional_audience=""):
        super().__init__(table, db, pool, region, "login.projects.google", "google")
        self.audience = audience
        self.additional_audience = additional_audience
        self.allow_signup, self.allow_link = allow_signup, allow_link
        self.keys = []
        self.keys_expire = 0

    def config(self):
        if not self.audience or not self.pool:
            raise self.error("UNAVAILABLE", 503)
        return {"allowSignup": self.allow_signup, "allowLink": self.allow_link}

    def reconcile_identity_change(self, subject, account, identity):
        """Move only explicitly marked legacy live-test accounts to the live pool."""
        old_identity, player, approval = (account.get("identityId"), account.get("playerId"),
                                           account.get("approvedEmailHash"))
        if not all(isinstance(value, str) and value for value in (old_identity, player, approval)):
            return None
        old_key, new_key = identity_key(old_identity), identity_key(identity)
        old_mapping, new_mapping = self.read(old_key), self.read(new_key)
        legacy_player_key = self.key("player", player)
        legacy_player = self.read(legacy_player_key)
        if (not old_mapping or old_mapping.get("playerId") != player
                or old_mapping.get("googleSubject") != subject
                or old_mapping.get("googleLiveTestNewAccount") is not True
                or any(field in old_mapping for field in ("appleSubject", "appleLinked", "googleLinked"))):
            return None
        if legacy_player and legacy_player.get("subject") != subject:
            return None
        if new_mapping and (new_mapping.get("playerId") != player
                or new_mapping.get("googleSubject") != subject
                or new_mapping.get("googleLiveTestNewAccount") is True
                or any(field in new_mapping for field in ("appleSubject", "appleLinked", "googleLinked"))):
            return None

        actions = [
            {"Update": {"TableName": self.table.name, "Key": encoded(self.key("subject", subject)),
                "UpdateExpression": "SET identityId = :identity REMOVE approvedEmailHash, signupTicket",
                "ConditionExpression": "playerId = :player AND identityId = :old AND approvedEmailHash = :approval",
                "ExpressionAttributeValues": encoded({":identity": identity, ":player": player,
                    ":old": old_identity, ":approval": approval})}},
            {"Delete": {"TableName": self.table.name, "Key": encoded(old_key),
                "ConditionExpression": "playerId = :player AND googleSubject = :subject AND googleLiveTestNewAccount = :yes",
                "ExpressionAttributeValues": encoded({":player": player, ":subject": subject, ":yes": True})}},
            self.check(retired_player_key(player), "attribute_not_exists(pk)"),
            self.check({"pk": "retired-identity#" + old_identity, "sk": "reset"}, "attribute_not_exists(pk)"),
            self.check({"pk": "retired-identity#" + identity, "sk": "reset"}, "attribute_not_exists(pk)"),
        ]
        if legacy_player:
            actions.append({"Delete": {"TableName": self.table.name, "Key": encoded(legacy_player_key),
                "ConditionExpression": "subject = :subject",
                "ExpressionAttributeValues": encoded({":subject": subject})}})
        if new_mapping:
            actions.append(self.check(new_key,
                "playerId = :player AND googleSubject = :subject AND attribute_not_exists(googleLiveTestNewAccount)",
                {":player": player, ":subject": subject}))
        else:
            actions.append(self.put({**new_key, "playerId": player, "googleSubject": subject}))
        self.commit(actions)
        return {**account, "identityId": identity, "approvedEmailHash": None}

    def public_keys(self):
        if time.time() < self.keys_expire:
            return self.keys
        try:
            with urllib.request.urlopen(KEYS_URL, timeout=5) as response:
                keys = json.load(response)["keys"]
                directives = response.headers.get("Cache-Control", "").split(",")
            ttl = next((part.strip().partition("=")[2] for part in directives
                        if part.strip().startswith("max-age=")), "0")
            self.keys = keys
            self.keys_expire = time.time() + (min(int(ttl), 3600) if ttl.isdecimal() else 0)
            return keys
        except (OSError, ValueError, TypeError, KeyError):
            raise self.error("UNAVAILABLE", 503) from None

    def proof(self, payload, mode, identity, config):
        challenge, token = payload.get("challenge"), payload.get("identityToken")
        if not valid_secret(challenge) or not isinstance(token, str) or not 0 < len(token) <= 8192:
            raise self.error("REQUEST_INVALID", 400)
        key = self.key("challenge", challenge)
        entry = self.read(key)
        now = int(time.time())
        if not entry or entry["expiresAt"] <= now or entry["mode"] != mode or entry["identity"] != (identity or ""):
            raise self.error("CHALLENGE_EXPIRED", 409)
        # During an OAuth project migration the Android release must keep
        # accepting its existing audience while iOS uses the production project's
        # web client. Both still identify a player by Google's signed `sub`.
        audiences = (self.audience, self.additional_audience) if self.additional_audience else self.audience
        subject = verify_token(token, audiences, self.public_keys(), entry["nonce"], ISSUERS, "GOOGLE_PROOF_INVALID")
        self.commit([{"Delete": {
            "TableName": self.table.name, "Key": encoded(key),
            "ConditionExpression": "expiresAt > :now AND nonce = :nonce",
            "ExpressionAttributeValues": encoded({":now": int(time.time()), ":nonce": entry["nonce"]}),
        }}])
        return digest(subject)

    def link(self, identity, mapping, payload, guest_epoch=None):
        config = self.config()
        if not config["allowLink"]:
            raise self.error("UNAVAILABLE", 503)
        player = mapping["playerId"]
        version = payload.get("snapshotVersion")
        if type(version) is not int or version < 0:
            raise self.error("REQUEST_INVALID", 400)
        if mapping.get("appleSubject") or mapping.get("appleLinked"):
            raise self.error("ACCOUNT_CHANGED", 409)
        withdrawal_guard = self.withdrawal.authorize(player, guest_epoch)
        subject = self.proof(payload, "link", identity, config)
        account_key = self.key("subject", subject)
        if self.read(account_key) or self.read(self.key("player", player)):
            raise self.error("ALREADY_LINKED", 409)
        cognito, value = self.cognito(subject)
        google_identity = value["IdentityId"]
        if google_identity == identity:
            raise self.error("ACCOUNT_CHANGED", 409)
        reply, session = self.new_session(subject, player, cognito, value, guest_epoch)
        self.commit([
            self.put({**account_key, "playerId": player, "identityId": google_identity, "guestIdentityId": identity}),
            withdrawal_guard,
            self.put({**self.key("player", player), "subject": subject}),
            self.put({**identity_key(google_identity), "playerId": player, self.subject_field: subject}),
            self.check(retired_player_key(player), "attribute_not_exists(pk)"),
            self.check({"pk": "apple-player#" + player, "sk": "auth"}, "attribute_not_exists(pk)"),
            self.check({"pk": "player#" + player, "sk": "player-snapshot"}, "snapshotVersion = :version",
                       {":version": version}),
            {"Update": {"TableName": self.table.name, "Key": encoded(identity_key(identity)),
                        "UpdateExpression": "SET googleLinked = :yes",
                        "ConditionExpression": ("playerId = :player AND attribute_not_exists(googleLinked)"
                                                " AND attribute_not_exists(appleLinked) AND attribute_not_exists(appleSubject)"),
                        "ExpressionAttributeValues": encoded({":yes": True, ":player": player})}},
            *session,
        ])
        return {**reply, "linked": True}
