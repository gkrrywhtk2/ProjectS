"""Identity and session fencing for restricted live Google purchases.

Guest and Google test sessions use separate fences. These primitives alone do
not enable live purchase routes or create approved tester records.
"""
import hashlib
import re
import time
from project_s_account_withdrawal import active_condition
from project_s_google_live_iap import (LiveGooglePurchaseError, _decoded, _digest, _encoded, _lifecycle_guards,
    _player_id, _purchase_key, _receipt_values, _test_void_key, _wallet_key, _wallet_values)


class LiveGuestPurchaseDynamo:
    def __init__(self, raw, table_name, identity_id, player_id):
        if not isinstance(identity_id, str) or not 1 <= len(identity_id) <= 512:
            raise LiveGooglePurchaseError("ACCOUNT_CHANGED")
        self.raw, self.table_name = raw, table_name
        self.identity_id, self.player_id = identity_id, _player_id(player_id)
        self.mapping_key = {"pk": "identity#" + identity_id, "sk": "mapping"}
        self.retired_identity_key = {"pk": "retired-identity#" + identity_id, "sk": "reset"}
        self.retired_player_key = {"pk": "retired-player#" + self.player_id, "sk": "reset"}
        self.withdrawal_key = {"pk": "account-withdrawal#" + self.player_id, "sk": "state"}

    def __getattr__(self, name):
        return getattr(self.raw, name)

    def _guards(self):
        auth = {"ConditionCheck": {"TableName": self.table_name, "Key": _encoded(self.mapping_key),
            "ConditionExpression": "playerId = :player AND attribute_not_exists(appleLinked) "
                "AND attribute_not_exists(googleLinked) AND attribute_not_exists(appleSubject) "
                "AND attribute_not_exists(googleSubject)",
            "ExpressionAttributeValues": _encoded({":player": self.player_id})}}
        identity = {"ConditionCheck": {"TableName": self.table_name, "Key": _encoded(self.retired_identity_key),
                                       "ConditionExpression": "attribute_not_exists(pk)"}}
        return [auth, identity, *_lifecycle_guards(self.table_name, self.player_id)]

    def transact_write_items(self, **kwargs):
        items = list(kwargs["TransactItems"])
        # The domain already supplies lifecycle guards for grant. Keep an
        # identical guard once; reject any conflicting action on the same key.
        for guard in self._guards():
            expected = guard["ConditionCheck"]
            matches = []
            for action in items:
                kind, body = next(iter(action.items()))
                key = body.get("Item") if kind == "Put" else body.get("Key")
                if body.get("TableName") == self.table_name and isinstance(key, dict) and all(
                        key.get(field) == value for field, value in expected["Key"].items()):
                    matches.append(action)
            if matches and matches != [guard]:
                raise LiveGooglePurchaseError("SESSION_GUARD_CONFLICT")
            if not matches:
                items.append(guard)
        return self.raw.transact_write_items(**{**kwargs, "TransactItems": items})

    def transact_get_items(self, **kwargs):
        requested = kwargs["TransactItems"]
        checks = [self.mapping_key, self.retired_identity_key, self.retired_player_key, self.withdrawal_key]
        extra = [{"Get": {"TableName": self.table_name, "Key": _encoded(key)}} for key in checks]
        response = self.raw.transact_get_items(**{**kwargs, "TransactItems": [*requested, *extra]})
        rows = response.get("Responses") or []
        if len(rows) != len(requested) + len(checks):
            raise LiveGooglePurchaseError("ACCOUNT_CHANGED")
        def unpack(row):
            value = row.get("Item")
            return _decoded(value) if isinstance(value, dict) and value else None
        mapping, retired_identity, retired_player, withdrawal = map(unpack, rows[-len(checks):])
        if (not mapping or mapping.get("playerId") != self.player_id
                or any(field in mapping for field in ("appleLinked", "googleLinked", "appleSubject", "googleSubject"))
                or retired_identity is not None or retired_player is not None
                or (withdrawal or {}).get("withdrawalStatus", "ACTIVE") != "ACTIVE"):
            raise LiveGooglePurchaseError("ACCOUNT_CHANGED")
        return {**response, "Responses": rows[:len(requested)]}


class LiveGoogleAccountPurchaseDynamo(LiveGuestPurchaseDynamo):
    """Fence public purchases to the authenticated Google account session.

    The generic guest adapter intentionally rejects linked mappings. Public
    Android billing may use a Google-linked identity, so it gets a separate
    adapter that checks the identity mapping, session, Google subject, and
    account lifecycle in the same transaction as the purchase write.
    Apple-only and dual-provider mappings are rejected.
    """
    def __init__(self, raw, table_name, identity_id, player_id, subject, session_token, session_epoch=None,
                 presence_family=None):
        super().__init__(raw, table_name, identity_id, player_id)
        if (not isinstance(subject, str) or not re.fullmatch(r"[0-9a-f]{64}", subject)
                or not isinstance(session_token, str) or not 32 <= len(session_token) <= 120
                or not session_token.isascii()):
            raise LiveGooglePurchaseError("ACCOUNT_CHANGED")
        self.subject = subject
        self.session_epoch = session_epoch
        if presence_family is not None and (not isinstance(presence_family, str)
                or not re.fullmatch(r"[0-9a-f]{64}", presence_family)):
            raise LiveGooglePurchaseError("ACCOUNT_CHANGED")
        self.presence_family = presence_family
        self.session_key = {"pk": "google-session#" + hashlib.sha256(session_token.encode()).hexdigest(), "sk": "auth"}
        self.subject_key = {"pk": "google-subject#" + subject, "sk": "auth"}

    def _guards(self):
        now = int(time.time())
        mapping = {"ConditionCheck": {"TableName": self.table_name, "Key": _encoded(self.mapping_key),
            "ConditionExpression": "playerId = :player AND googleSubject = :subject "
                "AND attribute_not_exists(googleLinked) AND attribute_not_exists(appleLinked) "
                "AND attribute_not_exists(appleSubject)",
            "ExpressionAttributeValues": _encoded({":player": self.player_id, ":subject": self.subject})}}
        epoch = "attribute_not_exists(sessionEpoch)" if self.session_epoch is None else "sessionEpoch = :epoch"
        session_values = {":player": self.player_id, ":identity": self.identity_id,
                          ":subject": self.subject, ":now": now}
        if self.session_epoch is not None:
            session_values[":epoch"] = self.session_epoch
        session = {"ConditionCheck": {"TableName": self.table_name, "Key": _encoded(self.session_key),
            "ConditionExpression": "playerId = :player AND identityId = :identity AND subject = :subject "
                "AND expiresAt > :now AND attribute_not_exists(rotatedTo) AND " + epoch,
            "ExpressionAttributeValues": _encoded(session_values)}}
        subject = {"ConditionCheck": {"TableName": self.table_name, "Key": _encoded(self.subject_key),
            "ConditionExpression": "playerId = :player AND identityId = :identity",
            "ExpressionAttributeValues": _encoded({":player": self.player_id, ":identity": self.identity_id})}}
        withdrawal_condition, withdrawal_values = active_condition(self.session_epoch)
        lifecycle = _lifecycle_guards(self.table_name, self.player_id)
        lifecycle[-1] = {"ConditionCheck": {"TableName": self.table_name,
            "Key": _encoded(self.withdrawal_key), "ConditionExpression": withdrawal_condition,
            "ExpressionAttributeValues": _encoded(withdrawal_values)}}
        presence = []
        if self.presence_family is not None:
            from project_s_single_session import SingleSession
            key, condition, values, names = SingleSession.guard(self.player_id, self.presence_family)
            presence.append({"ConditionCheck": {"TableName": self.table_name, "Key": _encoded(key),
                "ConditionExpression": condition, "ExpressionAttributeValues": _encoded(values),
                "ExpressionAttributeNames": names}})
        return [mapping, session, subject, *presence,
            {"ConditionCheck": {"TableName": self.table_name, "Key": _encoded(self.retired_identity_key),
                "ConditionExpression": "attribute_not_exists(pk)"}}, *lifecycle]

    def transact_write_items(self, **kwargs):
        items = list(kwargs["TransactItems"])
        # The domain supplies the basic lifecycle guards. Replace its weaker
        # withdrawal check with the authenticated session epoch fence.
        weak = _lifecycle_guards(self.table_name, self.player_id)[-1]
        if items.count(weak) > 1:
            raise LiveGooglePurchaseError("SESSION_GUARD_CONFLICT")
        if weak in items:
            items.remove(weak)
        return super().transact_write_items(**{**kwargs, "TransactItems": items})

    def transact_get_items(self, **kwargs):
        requested = kwargs["TransactItems"]
        checks = [self.mapping_key, self.session_key, self.subject_key, self.retired_identity_key,
                  self.retired_player_key, self.withdrawal_key]
        if self.presence_family is not None:
            from project_s_single_session import presence_key
            checks.append(presence_key(self.player_id))
        extra = [{"Get": {"TableName": self.table_name, "Key": _encoded(key)}} for key in checks]
        response = self.raw.transact_get_items(**{**kwargs, "TransactItems": [*requested, *extra]})
        rows = response.get("Responses") or []
        if len(rows) != len(requested) + len(checks):
            raise LiveGooglePurchaseError("ACCOUNT_CHANGED")
        def unpack(row):
            value = row.get("Item")
            return _decoded(value) if isinstance(value, dict) and value else None
        records = list(map(unpack, rows[-len(checks):]))
        mapping, session, account, retired_identity, retired_player, withdrawal = records[:6]
        presence = records[6] if self.presence_family is not None else None
        if (not mapping or mapping.get("playerId") != self.player_id
                or mapping.get("googleSubject") != self.subject
                or any(field in mapping for field in ("googleLinked", "appleLinked", "appleSubject"))
                or not session or session.get("playerId") != self.player_id
                or session.get("identityId") != self.identity_id or session.get("subject") != self.subject
                or session.get("expiresAt", 0) <= int(time.time()) or "rotatedTo" in session
                or session.get("sessionEpoch") != self.session_epoch
                or not account or account.get("playerId") != self.player_id
                or account.get("identityId") != self.identity_id
                or retired_identity is not None or retired_player is not None
                or (self.presence_family is not None and (not presence or presence.get("status") != "ACTIVE"
                    or presence.get("family") != self.presence_family))
                or (withdrawal or {}).get("withdrawalStatus", "ACTIVE") != "ACTIVE"
                or (withdrawal or {}).get("sessionEpoch") != self.session_epoch):
            raise LiveGooglePurchaseError("ACCOUNT_CHANGED")
        return {**response, "Responses": rows[:len(requested)]}


class LiveGoogleTestPurchaseDynamo(LiveGuestPurchaseDynamo):
    """Fence an approved Google tester, session and player atomically.

    The authenticated handler must supply these values after verifying the
    signed Google identity and server session. The approval key holds only an
    opaque keyed digest of the verified email, never the email itself.
    """
    def __init__(self, raw, table_name, identity_id, player_id, subject_digest, session_token, approval_digest,
                 session_epoch=None):
        super().__init__(raw, table_name, identity_id, player_id)
        if (not isinstance(subject_digest, str) or not re.fullmatch(r"[0-9a-f]{64}", subject_digest)
                or not isinstance(approval_digest, str) or not re.fullmatch(r"[0-9a-f]{64}", approval_digest)
                or not isinstance(session_token, str) or not 32 <= len(session_token) <= 120 or not session_token.isascii()):
            raise LiveGooglePurchaseError("ACCOUNT_CHANGED")
        self.subject_digest, self.approval_digest = subject_digest, approval_digest
        self.session_epoch = session_epoch
        self.session_key = {"pk": "google-live-test-session#" + hashlib.sha256(session_token.encode()).hexdigest(), "sk": "auth"}
        self.subject_key = {"pk": "google-live-test-subject#" + subject_digest, "sk": "auth"}
        self.approval_key = {"pk": "google-live-test-approval#" + approval_digest, "sk": "auth"}

    def _guards(self):
        now = int(time.time())
        mapping = {"ConditionCheck": {"TableName": self.table_name, "Key": _encoded(self.mapping_key),
            "ConditionExpression": "playerId = :player AND googleLiveTestSubject = :subject "
                "AND attribute_not_exists(googleLiveTestLinked) AND attribute_not_exists(googleLinked) "
                "AND attribute_not_exists(googleSubject) AND attribute_not_exists(appleLinked) "
                "AND attribute_not_exists(appleSubject)",
            "ExpressionAttributeValues": _encoded({":player": self.player_id, ":subject": self.subject_digest})}}
        epoch_expression = "attribute_not_exists(sessionEpoch)" if self.session_epoch is None else "sessionEpoch = :epoch"
        session_values = {":player": self.player_id, ":identity": self.identity_id,
                          ":subject": self.subject_digest, ":now": now}
        if self.session_epoch is not None:
            session_values[":epoch"] = self.session_epoch
        session = {"ConditionCheck": {"TableName": self.table_name, "Key": _encoded(self.session_key),
            "ConditionExpression": "playerId = :player AND identityId = :identity AND subject = :subject "
                "AND expiresAt > :now AND attribute_not_exists(rotatedTo) AND " + epoch_expression,
            "ExpressionAttributeValues": _encoded(session_values)}}
        subject = {"ConditionCheck": {"TableName": self.table_name, "Key": _encoded(self.subject_key),
            "ConditionExpression": "playerId = :player AND identityId = :identity AND approvedEmailHash = :approval",
            "ExpressionAttributeValues": _encoded({":player": self.player_id, ":identity": self.identity_id,
                ":approval": self.approval_digest})}}
        approval = {"ConditionCheck": {"TableName": self.table_name, "Key": _encoded(self.approval_key),
            "ConditionExpression": "#status = :active", "ExpressionAttributeNames": {"#status": "status"},
            "ExpressionAttributeValues": _encoded({":active": "ACTIVE"})}}
        retired = {"ConditionCheck": {"TableName": self.table_name, "Key": _encoded(self.retired_identity_key),
            "ConditionExpression": "attribute_not_exists(pk)"}}
        lifecycle = _lifecycle_guards(self.table_name, self.player_id)
        condition, values = active_condition(self.session_epoch)
        lifecycle[-1] = {"ConditionCheck": {"TableName": self.table_name, "Key": _encoded(self.withdrawal_key),
            "ConditionExpression": condition, "ExpressionAttributeValues": _encoded(values)}}
        return [mapping, session, subject, approval, retired, *lifecycle]

    def transact_write_items(self, **kwargs):
        # Replace the domain's weaker, identical-key lifecycle guard with the
        # session-epoch-aware guard. Reject all other conflicting actions.
        weak = _lifecycle_guards(self.table_name, self.player_id)[-1]
        items = list(kwargs["TransactItems"])
        if items.count(weak) > 1:
            raise LiveGooglePurchaseError("SESSION_GUARD_CONFLICT")
        if weak in items:
            items.remove(weak)
        return super().transact_write_items(**{**kwargs, "TransactItems": items})

    def transact_get_items(self, **kwargs):
        requested = kwargs["TransactItems"]
        checks = [self.mapping_key, self.session_key, self.subject_key, self.approval_key,
                  self.retired_identity_key, self.retired_player_key, self.withdrawal_key]
        extra = [{"Get": {"TableName": self.table_name, "Key": _encoded(key)}} for key in checks]
        response = self.raw.transact_get_items(**{**kwargs, "TransactItems": [*requested, *extra]})
        rows = response.get("Responses") or []
        if len(rows) != len(requested) + len(checks):
            raise LiveGooglePurchaseError("ACCOUNT_CHANGED")
        def unpack(row):
            value = row.get("Item")
            return _decoded(value) if isinstance(value, dict) and value else None
        mapping, session, subject, approval, retired_identity, retired_player, withdrawal = map(unpack, rows[-len(checks):])
        if (not mapping or mapping.get("playerId") != self.player_id
                or mapping.get("googleLiveTestSubject") != self.subject_digest
                or any(field in mapping for field in ("googleLiveTestLinked", "googleLinked", "googleSubject",
                                                      "appleLinked", "appleSubject"))
                or not session or session.get("playerId") != self.player_id or session.get("identityId") != self.identity_id
                or session.get("subject") != self.subject_digest or session.get("expiresAt", 0) <= int(time.time())
                or session.get("sessionEpoch") != self.session_epoch
                or "rotatedTo" in session
                or not subject or subject.get("playerId") != self.player_id or subject.get("identityId") != self.identity_id
                or subject.get("approvedEmailHash") != self.approval_digest
                or not approval or approval.get("status") != "ACTIVE"
                or retired_identity is not None or retired_player is not None
                or (withdrawal or {}).get("withdrawalStatus", "ACTIVE") != "ACTIVE"
                or (withdrawal or {}).get("sessionEpoch") != self.session_epoch):
            raise LiveGooglePurchaseError("ACCOUNT_CHANGED")
        return {**response, "Responses": rows[:len(requested)]}


def live_google_purchase_status(table, dynamodb, *, player_id, purchase_token, include_test_void=False):
    """Read a receipt and wallet in the same authenticated transaction."""
    player_id, digest = _player_id(player_id), _digest(purchase_token)
    if type(include_test_void) is not bool:
        raise LiveGooglePurchaseError("TEST_VOID_SCOPE_INVALID")
    items = [
        {"Get": {"TableName": table.name, "Key": _encoded(_purchase_key(digest, "receipt"))}},
        {"Get": {"TableName": table.name, "Key": _encoded(_wallet_key(player_id))}},
        {"Get": {"TableName": table.name, "Key": _encoded(_purchase_key(digest, "void"))}},
    ]
    if include_test_void:
        items.append({"Get": {"TableName": table.name, "Key": _encoded(_test_void_key(digest))}})
    response = dynamodb.transact_get_items(TransactItems=items)
    rows = response.get("Responses") or []
    if len(rows) != len(items) or not rows[1].get("Item"):
        raise LiveGooglePurchaseError("PLAYER_STATE_INCOMPLETE")
    balance, version = _wallet_values(_decoded(rows[1]["Item"]))
    tombstone = _decoded(rows[2]["Item"]) if rows[2].get("Item") else None
    test_tombstone = _decoded(rows[3]["Item"]) if include_test_void and rows[3].get("Item") else None
    if tombstone is not None and tombstone.get("tokenHash") != digest:
        raise LiveGooglePurchaseError("VOID_RECORD_INVALID")
    if test_tombstone is not None and test_tombstone.get("tokenHash") != digest:
        raise LiveGooglePurchaseError("VOID_RECORD_INVALID")
    if not rows[0].get("Item"):
        if test_tombstone is not None and test_tombstone.get("status") != "PENDING_MATCH":
            raise LiveGooglePurchaseError("VOID_RECORD_INVALID")
        return {"granted": False, "revoked": True} if tombstone or test_tombstone else {"granted": False}
    receipt = _decoded(rows[0]["Item"])
    if (tombstone is not None or (test_tombstone is not None and
            (test_tombstone.get("status") != "RESOLVED" or receipt.get("status") != "REVOKED"))):
        raise LiveGooglePurchaseError("VOID_RECORD_INVALID")
    owner, gems = _receipt_values(receipt, digest)
    if owner != player_id:
        raise LiveGooglePurchaseError("TRANSACTION_ALREADY_BOUND")
    consume_status = receipt.get("consumeStatus")
    if consume_status not in {"PENDING", "CONSUMED", "CANCELLED"}:
        raise LiveGooglePurchaseError("RECEIPT_INVALID")
    return {"granted": True, "productId": receipt["productId"], "gems": gems,
            "revoked": receipt["status"] == "REVOKED", "gem": balance, "gemVersion": version,
            "consumePending": consume_status == "PENDING",
            "consumeState": "PENDING" if consume_status == "PENDING" else "SETTLED"}
