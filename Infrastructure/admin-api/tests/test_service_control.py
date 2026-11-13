import pathlib
import sys
import unittest


SRC = pathlib.Path(__file__).resolve().parents[1] / "src"
sys.path.insert(0, str(SRC))

from service_control import ServiceControlService, _request_hash
from validation import ApiError, validate_service_control_request


REQUEST_ID = "c392e8b7-c03e-4374-a0db-c383230e0e5a"


class FakeTable:
    def __init__(self, name, items=None):
        self.name = name
        self.items = items or {}

    def get_item(self, Key, **_kwargs):
        value = self.items.get((Key["pk"], Key["sk"]))
        return {"Item": value} if value is not None else {}


class FakeClient:
    def __init__(self):
        self.transactions = []

    def transact_write_items(self, **kwargs):
        self.transactions.append(kwargs["TransactItems"])


def current():
    return {
        "pk": "SERVICE_CONTROL",
        "sk": "CURRENT",
        "version": 1,
        "mode": "OPEN",
        "message": {"ko": "", "en": ""},
        "retryAfterSeconds": 300,
        "minimumClientBuilds": {
            platform: {"minimumVersion": "1.0.0", "minimumBuild": 1, "storeUrl": ""}
            for platform in ("iOS", "Android", "macOS")
        },
        "settlementGraceEndsAt": None,
        "updatedAt": 1,
        "updatedBy": "bootstrap",
        "reason": "initial state",
    }


def payload():
    value = current()
    return {
        "requestId": REQUEST_ID,
        "expectedVersion": 1,
        "mode": "SOFT_MAINTENANCE",
        "message": {"ko": "점검 중입니다", "en": "Maintenance"},
        "retryAfterSeconds": 300,
        "minimumClientBuilds": value["minimumClientBuilds"],
        "settlementGraceEndsAt": 2_000,
        "reason": "Release deployment maintenance",
    }


class ServiceControlTests(unittest.TestCase):
    def test_new_platform_can_be_configured_and_old_admin_preserves_it(self):
        windows = {"minimumVersion": "2.0.0", "minimumBuild": 12, "storeUrl": ""}
        incoming = payload()
        incoming["minimumClientBuilds"]["Windows"] = windows
        self.assertEqual(validate_service_control_request(incoming, 1_000)["control"]
                         ["minimumClientBuilds"]["Windows"], windows)
        state = current()
        state["minimumClientBuilds"]["Windows"] = windows
        service = ServiceControlService(FakeTable("service", {("SERVICE_CONTROL", "CURRENT"): state}),
                                        FakeTable("audit"), FakeClient(), clock=lambda: 1_000)
        result = service.update(payload(), {"sub": "admin-sub", "username": "admin@example.com", "role": "admin"})
        self.assertEqual(result["serviceControl"]["minimumClientBuilds"]["Windows"], windows)

    def test_update_writes_control_audit_and_ledger_in_one_transaction(self):
        service_table = FakeTable("service", {("SERVICE_CONTROL", "CURRENT"): current()})
        audit_table = FakeTable("audit")
        client = FakeClient()
        service = ServiceControlService(service_table, audit_table, client, clock=lambda: 1_000)
        actor = {"sub": "admin-sub", "username": "admin@example.com", "role": "admin"}

        result = service.update(payload(), actor)

        self.assertEqual(result["serviceControl"]["version"], 2)
        self.assertFalse(result["replayed"])
        self.assertEqual(len(client.transactions), 1)
        self.assertEqual(len(client.transactions[0]), 3)
        self.assertEqual(client.transactions[0][0]["Update"]["TableName"], "service")
        self.assertEqual(client.transactions[0][1]["Put"]["TableName"], "audit")
        self.assertEqual(client.transactions[0][2]["Put"]["TableName"], "audit")

    def test_same_request_id_replays_saved_response_without_a_second_write(self):
        mutation = validate_service_control_request(payload(), 1_000)
        ledger = {
            "pk": f"OPERATION#admin-sub#{REQUEST_ID}",
            "sk": "RESULT",
            "requestHash": _request_hash(mutation),
            "response": {"serviceControl": {"version": 2, "mode": "SOFT_MAINTENANCE"}},
        }
        service_table = FakeTable("service", {("SERVICE_CONTROL", "CURRENT"): current()})
        audit_table = FakeTable("audit", {(ledger["pk"], "RESULT"): ledger})
        client = FakeClient()
        service = ServiceControlService(service_table, audit_table, client, clock=lambda: 1_000)

        result = service.update(
            payload(),
            {"sub": "admin-sub", "username": "admin@example.com", "role": "admin"},
        )

        self.assertTrue(result["replayed"])
        self.assertEqual(result["serviceControl"]["version"], 2)
        self.assertEqual(client.transactions, [])

    def test_same_request_id_with_different_payload_is_rejected(self):
        mutation = validate_service_control_request(payload(), 1_000)
        ledger = {
            "pk": f"OPERATION#admin-sub#{REQUEST_ID}",
            "sk": "RESULT",
            "requestHash": _request_hash(mutation),
            "response": {"serviceControl": {"version": 2}},
        }
        audit_table = FakeTable("audit", {(ledger["pk"], "RESULT"): ledger})
        service = ServiceControlService(
            FakeTable("service", {("SERVICE_CONTROL", "CURRENT"): current()}),
            audit_table,
            FakeClient(),
            clock=lambda: 1_000,
        )
        changed = payload()
        changed["reason"] = "A different deployment maintenance reason"

        with self.assertRaises(ApiError) as raised:
            service.update(
                changed,
                {"sub": "admin-sub", "username": "admin@example.com", "role": "admin"},
            )
        self.assertEqual(raised.exception.code, "REQUEST_ID_REUSE_MISMATCH")


if __name__ == "__main__":
    unittest.main()
