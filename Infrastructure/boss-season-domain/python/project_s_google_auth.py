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
    def __init__(self, table, db, pool, audience, region, allow_signup=False, allow_link=False):
        super().__init__(table, db, pool, region, "login.projects.google", "google")
        self.audience = audience
        self.allow_signup, self.allow_link = allow_signup, allow_link
        self.keys = []
        self.keys_expire = 0

    def config(self):
        if not self.audience or not self.pool:
            raise self.error("UNAVAILABLE", 503)
        return {"allowSignup": self.allow_signup, "allowLink": self.allow_link}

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
        subject = verify_token(token, self.audience, self.public_keys(), entry["nonce"], ISSUERS, "GOOGLE_PROOF_INVALID")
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
