import pathlib
import sys
import unittest


SRC = pathlib.Path(__file__).resolve().parents[1] / "src"
sys.path.insert(0, str(SRC))

from mail import MailAdminService, validate_cancel_request, validate_mail_request, _mail_request_hash, DEFAULT_TITLE
from service_control import _request_hash
from mail_catalog import MAIL_ITEMS, public_catalog
from validation import ApiError
from project_s_localization import POLICY


PLAYER_ID = "c392e8b7-c03e-4374-a0db-c383230e0e5a"
REQUEST_ID = "e09ad4e2-3d3d-4ee0-b86b-5d35395347d0"
MAIL_ID = "1780000000-0123456789abcdef0123456789abcdef"
NOW = 1_780_000_000
ACTOR = {"sub": "admin-sub", "username": "admin@example.com", "role": "admin"}


def payload(scope="ALL", item_id="gold", quantity=100):
    return {
        "requestId": REQUEST_ID, "scope": scope,
        "playerId": PLAYER_ID if scope == "PLAYER" else None,
        "itemId": item_id, "quantity": quantity,
        "title": {"ko": "점검 보상", "en": "Maintenance reward", "ja": "メンテナンス報酬"},
        "body": {"ko": "이용해 주셔서 감사합니다.",
                 "en": "Thank you for playing.", "ja": "プレイありがとうございます。"},
        "expiresAt": NOW + 7 * 86400,
        "reason": "Maintenance compensation for affected players",
    }


class FakeTable:
    def __init__(self, name, rows=None):
        self.name = name
        self.rows = rows or {}

    def get_item(self, Key, **_kwargs):
        row = self.rows.get((Key["pk"], Key["sk"]))
        return {"Item": row} if row is not None else {}


class FakeDynamo:
    def __init__(self):
        self.transactions = []

    def transact_write_items(self, TransactItems):
        self.transactions.append(TransactItems)


class MailAdminTests(unittest.TestCase):
    def test_portuguese_regions_are_stored_separately_and_keep_legacy_wire_fields(self):
        request = payload()
        request["title"].update({"pt-PT": "Recebeste uma recompensa", "pt-BR": "Você recebeu uma recompensa"})
        request["body"].update({"pt-PT": "Obrigado por jogares.", "pt-BR": "Obrigado por jogar."})
        result = self.service.send(request, ACTOR)
        title = result["mail"]["title"]
        self.assertNotEqual(title["pt-PT"], title["pt-BR"])
        stored = self.client.transactions[0][0]["Put"]["Item"]["title"]["M"]
        self.assertEqual(stored["pt-PT"], {"S": title["pt-PT"]})
        self.assertEqual(stored["pt-BR"], {"S": title["pt-BR"]})
        wire = POLICY.wire(title)
        self.assertEqual({k: wire[k] for k in ("ko", "en", "ja")}, payload()["title"])
        self.assertEqual(POLICY.resolve(title, "pt-PT"), "Recebeste uma recompensa")
        self.assertEqual(POLICY.resolve(title, "pt-BR"), "Você recebeu uma recompensa")
        self.assertEqual({e["locale"] for e in wire["entries"]}, {"ko", "en", "ja", "pt-PT", "pt-BR"})

    def test_language_rollout_preserves_legacy_mail_replay_hash_and_tracks_new_translations(self):
        request = payload()
        normalized = validate_mail_request(request, NOW)
        before_rollout = dict(normalized)
        for field in ("title", "body"):
            before_rollout[field] = {code: normalized[field][code] for code in ("ko", "en", "ja")}
        self.assertEqual(_mail_request_hash(request, normalized), _request_hash(before_rollout))
        request["title"]["pt-BR"] = "Recompensa especial"
        first = _mail_request_hash(request, validate_mail_request(request, NOW))
        request["title"]["pt-BR"] = "Recompensa diferente"
        self.assertNotEqual(first, _mail_request_hash(request, validate_mail_request(request, NOW)))

    def setUp(self):
        self.players = FakeTable("players", {
            (f"player#{PLAYER_ID}", "state"): {"createdAt": NOW - 1000},
        })
        self.audit = FakeTable("audit")
        self.client = FakeDynamo()
        self.service = MailAdminService(self.players, self.audit, self.client, clock=lambda: NOW)

    def test_broadcast_is_one_mail_row_with_audit_and_ledger(self):
        result = self.service.send(payload(), ACTOR)
        self.assertEqual(result["mail"]["scope"], "ALL")
        transaction = self.client.transactions[0]
        self.assertEqual(len(transaction), 4)
        mail_row = transaction[0]["Put"]["Item"]
        self.assertEqual(mail_row["pk"], {"S": "mail#all"})
        self.assertEqual(mail_row["quantity"], {"N": "100"})
        self.assertEqual(mail_row["title"]["M"]["ja"], {"S": "メンテナンス報酬"})
        index_row = transaction[1]["Put"]["Item"]
        self.assertEqual(index_row["pk"], {"S": "mail#admin"})
        self.assertNotIn("expiresAt", index_row)
        self.assertEqual(index_row["mailExpiresAt"], {"N": str(NOW + 7 * 86400)})
        self.assertEqual(transaction[2]["Put"]["Item"]["eventType"], {"S": "MAIL_SENT"})

    def test_targeted_mail_checks_existing_player_in_transaction(self):
        self.service.send(payload("PLAYER"), ACTOR)
        transaction = self.client.transactions[0]
        self.assertEqual(len(transaction), 6)
        checks = {action["ConditionCheck"]["Key"]["pk"]["S"]: action["ConditionCheck"]
                  for action in transaction if "ConditionCheck" in action}
        self.assertEqual(checks[f"account-withdrawal#{PLAYER_ID}"], {
            "TableName": "players", "Key": {"pk": {"S": f"account-withdrawal#{PLAYER_ID}"}, "sk": {"S": "state"}},
            "ConditionExpression": "attribute_not_exists(pk)",
        })
        self.assertEqual(checks[f"player#{PLAYER_ID}"]["ConditionExpression"], "attribute_exists(pk)")
        delivery = next(action["Put"] for action in transaction if "Put" in action
                        and action["Put"]["Item"]["pk"] == {"S": f"player#{PLAYER_ID}"})
        self.assertEqual(delivery["ConditionExpression"], "attribute_not_exists(pk)")
        self.players.rows.clear()
        with self.assertRaises(ApiError) as missing:
            self.service.send(payload("PLAYER"), ACTOR)
        self.assertEqual(missing.exception.code, "PLAYER_NOT_FOUND")

    def test_optional_notes_and_single_language_mail_preserve_full_game_contract(self):
        request = payload()
        for field in ("title", "body", "reason"):
            request.pop(field)
        normalized = validate_mail_request(request, NOW)
        self.assertEqual(normalized["reason"], "")
        self.assertEqual(normalized["title"], DEFAULT_TITLE)
        for value in ("한 번 입력", {"en": "One message"}, {"ko": "제목", "en": ""}):
            normalized = validate_mail_request({**request, "title": value, "reason": "복구"}, NOW)
            self.assertEqual(len(set(normalized["title"].values())), 1)
            self.assertEqual(normalized["reason"], "복구")
        for code in ("fr", "de", "ru", "es-419", "th", "vi"):
            with self.subTest(language=code):
                normalized = validate_mail_request({**request, "title": {code: "Title"}}, NOW)
                self.assertEqual(normalized["title"][code], "Title")
        self.assertEqual(validate_cancel_request(MAIL_ID, {"requestId": REQUEST_ID})["reason"], "")

    def test_permissions_catalog_and_validation(self):
        with self.assertRaises(ApiError) as forbidden:
            self.service.send(payload(), {**ACTOR, "role": "operator"})
        self.assertEqual(forbidden.exception.status_code, 403)
        self.assertEqual(self.client.transactions, [])
        self.assertEqual({row["itemId"] for row in public_catalog()}, set(MAIL_ITEMS))
        self.assertEqual(next(row for row in public_catalog() if row["itemId"] == "energe")["maxQuantity"], 30)
        for invalid in (
            {**payload(), "scope": []},
            {**payload(), "title": {"zz/INVALID": "Title"}},
            payload(item_id="not_registered"),
            payload(item_id="energe", quantity=31),
            {**payload(), "playerId": PLAYER_ID},
        ):
            with self.subTest(invalid=invalid), self.assertRaises(ApiError):
                validate_mail_request(invalid, NOW)

    def test_code_based_mail_keeps_only_legacy_copy_for_old_clients(self):
        request = payload()
        del request["title"], request["body"]
        request.update(titleCode="MAIL_DEFAULT_TITLE", bodyCode="MAIL_DEFAULT_BODY")
        result = self.service.send(request, ACTOR)["mail"]
        self.assertEqual(result["titleCode"], "MAIL_DEFAULT_TITLE")
        self.assertEqual(result["bodyCode"], "MAIL_DEFAULT_BODY")
        self.assertEqual(set(result["title"]), {"ko", "en", "ja"})
        with self.assertRaises(ApiError):
            validate_mail_request({**request, "bodyCode": "UNKNOWN"}, NOW)
        with self.assertRaises(ApiError):
            validate_mail_request({**request, "title": "A custom message"}, NOW)

    def test_new_client_message_codes_need_no_server_inventory(self):
        request = payload()
        del request["title"], request["body"]
        request.update(titleCode="MAIL_GIFT_THANKS", bodyCode="MAIL_GIFT_THANKS")
        result = self.service.send(request, ACTOR)["mail"]
        self.assertEqual((result["titleCode"], result["bodyCode"]),
                         ("MAIL_GIFT_THANKS", "MAIL_GIFT_THANKS"))
        self.audit.rows[(f"OPERATION#{ACTOR['sub']}#{REQUEST_ID}", "RESULT")] = {
            "requestHash": _mail_request_hash(request, validate_mail_request(request, NOW)),
            "response": {"mail": result, "replayed": False}}
        self.assertTrue(self.service.send(request, ACTOR)["replayed"])
        future = {**request, "titleCode": "MAIL_FUTURE_CAMPAIGN", "bodyCode": "MAIL_FUTURE_CAMPAIGN"}
        self.assertEqual(validate_mail_request(future, NOW)["titleCode"], "MAIL_FUTURE_CAMPAIGN")
        for invalid in ("MAIL_", "MAIL_lowercase", "MAIL_" + "X" * 60, "../MAIL_GIFT_THANKS"):
            with self.subTest(code=invalid), self.assertRaises(ApiError):
                validate_mail_request({**request, "titleCode": invalid}, NOW)

    def test_retry_of_a_previously_expanded_mail_uses_the_saved_hash_without_a_catalog(self):
        request = payload()
        request["title"]["pt-BR"] = "Recompensa especial"
        normalized = validate_mail_request(request, NOW)
        old = dict(normalized)
        old["title"] = {**normalized["title"], "pt-PT": normalized["title"]["ko"]}
        old["body"] = {**normalized["body"], "pt-PT": normalized["body"]["ko"],
                       "pt-BR": normalized["body"]["ko"]}
        saved = {"mail": {"title": old["title"], "body": old["body"]}, "replayed": False}
        self.audit.rows[(f"OPERATION#{ACTOR['sub']}#{REQUEST_ID}", "RESULT")] = {
            "requestHash": _request_hash(old), "response": saved}
        self.assertTrue(self.service.send(request, ACTOR)["replayed"])
        request["title"]["pt-BR"] = "Altered"
        with self.assertRaises(ApiError) as error:
            self.service.send(request, ACTOR)
        self.assertEqual(error.exception.code, "REQUEST_ID_REUSED")

    def test_replay_does_not_hide_a_removed_custom_translation(self):
        request = payload()
        request["title"]["fr"] = "Une traduction précise"
        request["body"]["pt-BR"] = "Obrigado"
        normalized = validate_mail_request(request, NOW)
        old = dict(normalized)
        old["title"] = {**normalized["title"], "pt-PT": normalized["title"]["ko"]}
        old["body"] = {**normalized["body"], "pt-PT": normalized["body"]["ko"]}
        self.audit.rows[(f"OPERATION#{ACTOR['sub']}#{REQUEST_ID}", "RESULT")] = {
            "requestHash": _request_hash(old), "response": {"mail": {"title": old["title"], "body": old["body"]}}}
        del request["title"]["fr"]
        with self.assertRaises(ApiError) as error:
            self.service.send(request, ACTOR)
        self.assertEqual(error.exception.code, "REQUEST_ID_REUSED")

    def seed_mail(self, scope):
        player_id = PLAYER_ID if scope == "PLAYER" else ""
        mail = {
            "pk": f"player#{player_id}" if player_id else "mail#all",
            "sk": f"mail#{MAIL_ID}", "mailId": MAIL_ID,
            "scope": scope, "playerId": player_id,
            "itemId": "gold", "quantity": 7,
            "title": payload()["title"], "body": payload()["body"],
            "sentAt": NOW - 100, "expiresAt": NOW + 86400,
        }
        index = {**mail, "pk": "mail#admin", "mailExpiresAt": mail["expiresAt"]}
        del index["expiresAt"]
        self.players.rows[(mail["pk"], mail["sk"])] = mail
        self.players.rows[(index["pk"], index["sk"])] = index
        return mail, index

    def test_targeted_unclaimed_mail_cancels_atomically(self):
        self.seed_mail("PLAYER")
        result = self.service.cancel(MAIL_ID, {"requestId": REQUEST_ID,
                                               "reason": "Incorrect reward quantity"}, ACTOR)
        self.assertEqual(result["cancelledAt"], NOW)
        transaction = self.client.transactions[0]
        self.assertEqual(len(transaction), 6)
        checks = {action["ConditionCheck"]["Key"]["pk"]["S"]: action["ConditionCheck"]
                  for action in transaction if "ConditionCheck" in action}
        self.assertEqual(checks[f"account-withdrawal#{PLAYER_ID}"], {
            "TableName": "players", "Key": {"pk": {"S": f"account-withdrawal#{PLAYER_ID}"}, "sk": {"S": "state"}},
            "ConditionExpression": "attribute_not_exists(pk)",
        })
        self.assertEqual(checks[f"player#{PLAYER_ID}"]["Key"]["sk"], {"S": f"mail-claim#{MAIL_ID}"})
        self.assertEqual(checks[f"player#{PLAYER_ID}"]["ConditionExpression"], "attribute_not_exists(pk)")
        puts = [action["Put"] for action in transaction if "Put" in action]
        delivery = next(put for put in puts if put["Item"]["pk"] == {"S": f"player#{PLAYER_ID}"})
        index = next(put for put in puts if put["Item"]["pk"] == {"S": "mail#admin"})
        event = next(put for put in puts if put["Item"].get("eventType") == {"S": "MAIL_CANCELLED"})
        ledger = next(put for put in puts if put["Item"]["sk"] == {"S": "RESULT"})
        self.assertEqual(delivery["Item"]["cancelledAt"], {"N": str(NOW)})
        self.assertIn("attribute_not_exists(cancelledAt)",
                      delivery["ConditionExpression"])
        self.assertNotIn("expiresAt", index["Item"])
        self.assertEqual(event["TableName"], "audit")
        self.assertEqual(ledger["TableName"], "audit")
        self.assertEqual(ledger["ConditionExpression"], "attribute_not_exists(pk)")

    def test_automatic_season_reward_cannot_be_cancelled(self):
        _, index = self.seed_mail("PLAYER")
        index["sourceType"] = "BOSS_SEASON"
        with self.assertRaises(ApiError) as automatic:
            self.service.cancel(MAIL_ID, {"requestId": REQUEST_ID,
                                         "reason": "Automatic season reward cancellation"}, ACTOR)
        self.assertEqual(automatic.exception.code, "BOSS_SEASON_MAIL_CANNOT_CANCEL")
        self.assertEqual(self.client.transactions, [])

    def test_claimed_targeted_mail_cannot_cancel_but_global_can(self):
        self.seed_mail("PLAYER")
        self.players.rows[(f"player#{PLAYER_ID}", f"mail-claim#{MAIL_ID}")] = {
            "claimedAt": NOW - 10}
        with self.assertRaises(ApiError) as claimed:
            self.service.cancel(MAIL_ID, {"requestId": REQUEST_ID,
                                           "reason": "Incorrect reward quantity"}, ACTOR)
        self.assertEqual(claimed.exception.code, "MAIL_ALREADY_CLAIMED")
        self.assertEqual(self.client.transactions, [])

        self.players.rows.clear()
        self.seed_mail("ALL")
        result = self.service.cancel(MAIL_ID, {"requestId": REQUEST_ID,
                                               "reason": "Incorrect reward quantity"}, ACTOR)
        self.assertEqual(result["mailId"], MAIL_ID)
        self.assertEqual(len(self.client.transactions[0]), 4)

    def test_cancel_validates_role_id_and_reason(self):
        self.seed_mail("ALL")
        with self.assertRaises(ApiError) as forbidden:
            self.service.cancel(MAIL_ID, {"requestId": REQUEST_ID,
                                           "reason": "Incorrect reward quantity"},
                                {**ACTOR, "role": "operator"})
        self.assertEqual(forbidden.exception.status_code, 403)
        for mail_id, body in (
            ("bad-id", {"requestId": REQUEST_ID, "reason": "Incorrect reward quantity"}),
            (MAIL_ID, {"requestId": REQUEST_ID, "reason": "x" * 501}),
            (MAIL_ID, {"requestId": "bad", "reason": "Incorrect reward quantity"}),
        ):
            with self.subTest(mail_id=mail_id, body=body), self.assertRaises(ApiError):
                validate_cancel_request(mail_id, body)


if __name__ == "__main__":
    unittest.main()
