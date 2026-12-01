"""Isolated Google tester sign-in primitives behind the disabled test route.

Approved email identities are HMAC digests stored in server-controlled ACTIVE
approval rows. Existing development Google/Apple sign-in classes are unchanged.
"""
import hmac
import json
import re
import secrets
import time
import uuid

from project_s_account_reset import encoded, retired_player_key
from project_s_apple_auth import CHALLENGE_SECONDS, digest, identity_key, item_key, valid_secret
from project_s_google_auth import GoogleAuth
from project_s_google_live_test_identity import verify_live_test_identity


class GoogleLiveTestAuth(GoogleAuth):
    def __init__(self, table, db, pool, audience, region, *, approval_key, approved_email_digests):
        super().__init__(table, db, pool, audience, region, allow_signup=True, allow_link=False)
        self.provider = "login.projects.google.live"
        # Keep tester challenges, subjects, signups, and sessions out of the
        # production Google key space while preserving stable API errors.
        self.subject_field = "googleLiveTestSubject"
        self.linked_field = "googleLiveTestLinked"
        self.approval_key = approval_key
        self.approved_email_digests = approved_email_digests

    def key(self, kind, value):
        return item_key("google-live-test-" + kind, value)

    @staticmethod
    def approval_key_for(value):
        return {"pk": "google-live-test-approval#" + value, "sk": "auth"}

    def approval_guard(self, value):
        return {"ConditionCheck": {"TableName": self.table.name, "Key": encoded(self.approval_key_for(value)),
            "ConditionExpression": "#s = :active", "ExpressionAttributeNames": {"#s": "status"},
            "ExpressionAttributeValues": encoded({":active": "ACTIVE"})}}

    def subject_guard(self, subject, player, identity, approval):
        return self.check(self.key("subject", subject),
            "playerId = :player AND identityId = :identity AND approvedEmailHash = :approval",
            {":player": player, ":identity": identity, ":approval": approval})

    def _approval(self, value):
        if not isinstance(value, str) or not re.fullmatch(r"[0-9a-f]{64}", value) or value not in self.approved_email_digests:
            print(json.dumps({"event": "google_live_test_rejected", "stage": "approval", "reason": "digest_not_in_secret_list"}))
            raise self.error("TEST_NOT_APPROVED", 403)
        record = self.read(self.approval_key_for(value))
        if not record or record.get("status") != "ACTIVE":
            print(json.dumps({"event": "google_live_test_rejected", "stage": "approval", "reason": "approval_row_missing_or_inactive"}))
            raise self.error("TEST_NOT_APPROVED", 403)

    def proof(self, payload, mode, identity, config):
        challenge, token = payload.get("challenge"), payload.get("identityToken")
        if mode != "sign-in" or identity or not valid_secret(challenge) or not isinstance(token, str) or not 0 < len(token) <= 8192:
            raise self.error("REQUEST_INVALID", 400)
        key = self.key("challenge", challenge)
        entry = self.read(key)
        now = int(time.time())
        if not entry or entry.get("expiresAt", 0) <= now or entry.get("mode") != mode or entry.get("identity") != "":
            raise self.error("CHALLENGE_EXPIRED", 409)
        result = verify_live_test_identity(token, audience=self.audience, keys=self.public_keys(), nonce=entry["nonce"],
            approval_key=self.approval_key, approved_email_digests=self.approved_email_digests)
        approval = result["approvalDigest"]
        self._approval(approval)
        self.commit([{"Delete": {"TableName": self.table.name, "Key": encoded(key),
            "ConditionExpression": "expiresAt > :now AND nonce = :nonce",
            "ExpressionAttributeValues": encoded({":now": now, ":nonce": entry["nonce"]})}},
            self.approval_guard(approval)])
        return result

    def sign_in(self, payload):
        proof = self.proof(payload, "sign-in", None, self.config())
        subject, approval = proof["subjectDigest"], proof["approvalDigest"]
        account = self.read(self.key("subject", subject))
        if not account:
            pending = secrets.token_urlsafe(32)
            self.commit([self.put({**self.key("signup", digest(pending)), "subject": subject,
                "approvedEmailHash": approval, "expiresAt": int(time.time()) + CHALLENGE_SECONDS}),
                self.approval_guard(approval)])
            return {"signupTicket": pending}
        return self._open_test_account(subject, account, approval)

    def _open_test_account(self, subject, account, approval, explicit=True):
        if account.get("approvedEmailHash") != approval:
            print(json.dumps({"event": "google_live_test_rejected", "stage": "account", "reason": "existing_subject_approval_mismatch"}))
            raise self.error("TEST_NOT_APPROVED", 403)
        self._approval(approval)
        cognito, value = self.cognito(subject)
        if value["IdentityId"] != account.get("identityId"):
            raise self.error("ACCOUNT_CHANGED", 409)
        player = account["playerId"]
        prepared = self.prepare_session(subject, player, cognito, value)
        epoch, guards = self.withdrawal.sign_in(player) if explicit else (None, [self.withdrawal.authorize(player)])
        reply, session = self.new_session(subject, player, cognito, value, epoch, prepared)
        self.commit([*session, *guards, self.check(retired_player_key(player), "attribute_not_exists(pk)"),
                     self.subject_guard(subject, player, value["IdentityId"], approval), self.approval_guard(approval)])
        return reply

    def finish_signup(self, payload):
        self.config()
        ticket = payload.get("signupTicket")
        entry = self.read(self.key("signup", digest(ticket))) if valid_secret(ticket) else None
        now = int(time.time())
        if not entry or entry.get("expiresAt", 0) <= now:
            raise self.error("CHALLENGE_EXPIRED", 409)
        subject, approval = entry["subject"], entry.get("approvedEmailHash")
        self._approval(approval)
        account = self.read(self.key("subject", subject))
        if account:
            if account.get("signupTicket") != digest(ticket):
                raise self.error("ACCOUNT_CHANGED", 409)
            return self._open_test_account(subject, account, approval, explicit=False)
        player = str(uuid.uuid4())
        cognito, value = self.cognito(subject)
        reply, session = self.new_session(subject, player, cognito, value)
        self.commit([
            self.put({**self.key("subject", subject), "playerId": player, "identityId": value["IdentityId"],
                      "signupTicket": digest(ticket), "approvedEmailHash": approval}),
            self.put({**identity_key(value["IdentityId"]), "playerId": player, self.subject_field: subject,
                      "googleLiveTestNewAccount": True}),
            self.put({**self.key("player", player), "subject": subject}), *session,
            self.check(self.key("signup", digest(ticket)),
                "expiresAt > :now AND subject = :subject AND approvedEmailHash = :approval",
                {":now": now, ":subject": subject, ":approval": approval}),
            self.approval_guard(approval),
        ])
        return reply

    def refresh(self, payload):
        token, next_token = payload.get("refreshToken"), payload.get("nextToken")
        if not valid_secret(next_token) or token == next_token:
            raise self.error("REQUEST_INVALID", 400)
        entry = self.session(token, allow_rotated=True)
        next_hash, subject, player = digest(next_token), entry["subject"], entry["playerId"]
        prior = entry.get("rotatedTo")
        if prior and not hmac.compare_digest(prior, next_hash):
            raise self.error("SESSION_EXPIRED", 401)
        account = self.read(self.key("subject", subject))
        approval = (account or {}).get("approvedEmailHash")
        self._approval(approval)
        withdrawal = self.withdrawal.authorize(player, entry.get("sessionEpoch"))
        cognito, value = self.cognito(subject)
        if value["IdentityId"] != entry["identityId"] or self.read(retired_player_key(player)):
            raise self.error("SESSION_EXPIRED", 401)
        reply = self.prepare_session(subject, player, cognito, value)
        guards = [self.subject_guard(subject, player, value["IdentityId"], approval), self.approval_guard(approval),
                  self.check(retired_player_key(player), "attribute_not_exists(pk)"), withdrawal]
        if prior:
            self.session(next_token)
            guards.append(self.check(self.key("session", next_hash),
                "playerId = :player AND identityId = :identity AND subject = :subject AND expiresAt > :now AND attribute_not_exists(rotatedTo)",
                {":player": player, ":identity": value["IdentityId"], ":subject": subject, ":now": int(time.time())}))
            self.commit(guards)
            return reply
        replacement = {**entry, **self.key("session", next_hash), "sessionFamily": entry.get("sessionFamily") or digest(token)}
        self.commit([self.put(replacement), self.session_index(replacement),
            {"Update": {"TableName": self.table.name, "Key": encoded(self.key("session", digest(token))),
                "UpdateExpression": "SET rotatedTo = :next, expiresAt = :retryUntil",
                "ConditionExpression": "attribute_exists(pk) AND attribute_not_exists(rotatedTo)",
                "ExpressionAttributeValues": encoded({":next": next_hash, ":retryUntil": min(entry["expiresAt"], int(time.time()) + 300)})}},
            *guards])
        return reply

    def authorize_mapping(self, identity, token, mapping):
        result = super().authorize_mapping(identity, token, mapping)
        if not mapping or not mapping.get(self.subject_field):
            raise self.error("TEST_SIGN_IN_REQUIRED", 403)
        subject = mapping[self.subject_field]
        account = self.read(self.key("subject", subject))
        if not account or account.get("identityId") != identity or account.get("playerId") != mapping.get("playerId"):
            raise self.error("ACCOUNT_CHANGED", 409)
        self._approval(account.get("approvedEmailHash"))
        session = self.session(token)
        self.withdrawal.authorize(mapping["playerId"], session.get("sessionEpoch"))
        return result
