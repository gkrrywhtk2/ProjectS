import json
import pathlib
import sys
import unittest
from unittest.mock import patch

SRC = pathlib.Path(__file__).resolve().parents[1] / "src"
sys.path.insert(0, str(SRC))

import handler

REQUEST = "00000000-0000-4000-8000-000000000001"


class FakeTables:
    def __init__(self):
        self.calls = []

    def list_tables(self):
        return {"tables": []}

    def get(self, table_id):
        return {"tableId": table_id}

    def preview(self, table_id, payload):
        self.calls.append(("preview", table_id))
        return {"valid": True}

    def publish(self, table_id, payload, actor):
        self.calls.append(("publish", table_id, actor["role"]))
        return {"version": 1}

    def rollback(self, table_id, payload, actor):
        self.calls.append(("rollback", table_id, actor["role"]))
        return {"version": 2}

    def copy_preview(self, source, table_id):
        self.calls.append(("copy-preview", table_id))
        return {"valid": True}

    def copy_from(self, source, table_id, payload, actor):
        self.calls.append(("copy", table_id, actor["role"]))
        return {"version": 3}


def call(method, path, group="admin", body=None):
    event = {
        "rawPath": path,
        "requestContext": {"http": {"method": method}, "authorizer": {"jwt": {"claims": {
            "sub": "s", "email": "a@example.com", "cognito:groups": group}}}},
    }
    if body is not None:
        event["body"] = json.dumps(body)
    response = handler.lambda_handler(event, None)
    return response["statusCode"], json.loads(response["body"])


class TableRouteTests(unittest.TestCase):
    def setUp(self):
        self.fake = FakeTables()
        app = handler.AppContext.__new__(handler.AppContext)
        app.tables = self.fake
        patcher = patch.object(handler, "_context", return_value=app)
        patcher.start()
        self.addCleanup(patcher.stop)

    def test_routes_dispatch_and_tag_the_environment(self):
        base = "/v1/environments/dev/tables"
        self.assertEqual(call("GET", base, "viewer"), (200, {"tables": [], "dataEnvironment": "dev"}))
        self.assertEqual(call("GET", base + "/energy", "viewer"), (200, {"tableId": "energy", "dataEnvironment": "dev"}))
        self.assertEqual(call("POST", base + "/energy/preview", "viewer", {"csv": "x"})[0], 200)
        self.assertEqual(call("PUT", base + "/energy", body={"x": 1})[0], 200)
        self.assertEqual(call("POST", base + "/energy/rollback", body={"x": 1})[0], 200)
        self.assertEqual(call("DELETE", base + "/energy")[0], 404)
        self.assertEqual(call("GET", base + "/Bad-Id")[0], 404)
        self.assertEqual(self.fake.calls, [("preview", "energy"), ("publish", "energy", "admin"), ("rollback", "energy", "admin")])

    @patch.dict("os.environ", {"LIVE_ADMIN_READ_ONLY": "true"})
    def test_live_read_only_mode_still_allows_preview_but_blocks_publish(self):
        base = "/v1/environments/live/tables/hero_upgrade"
        self.assertEqual(call("POST", base + "/preview", body={"csv": "x"})[0], 200)
        status, body = call("PUT", base, body={"x": 1})
        self.assertEqual((status, body["error"]), (403, "LIVE_ADMIN_READ_ONLY"))
        self.assertEqual(call("POST", base + "/rollback", body={"x": 1})[0], 403)
        self.assertEqual(self.fake.calls, [("preview", "hero_upgrade")])

    def test_copy_from_dev_exists_only_for_live(self):
        self.assertEqual(call("POST", "/v1/environments/dev/tables/energy/copy-preview", body={})[0], 404)
        self.assertEqual(call("POST", "/v1/environments/dev/tables/energy/copy-from-dev", body={})[0], 404)
        self.assertEqual(call("POST", "/v1/environments/live/tables/energy/copy-preview", "viewer", {})[0], 200)
        self.assertEqual(call("POST", "/v1/environments/live/tables/energy/copy-from-dev", body={"x": 1})[0], 200)

    @patch.dict("os.environ", {"LIVE_ADMIN_READ_ONLY": "true"})
    def test_read_only_live_blocks_copy_unless_the_copy_switch_is_on(self):
        base = "/v1/environments/live/tables/energy"
        self.assertEqual(call("POST", base + "/copy-preview", body={})[0], 200)
        status, body = call("POST", base + "/copy-from-dev", body={"x": 1})
        self.assertEqual((status, body["error"]), (403, "LIVE_ADMIN_READ_ONLY"))
        with patch.dict("os.environ", {"LIVE_TABLE_COPY_ENABLED": "true"}):
            self.assertEqual(call("POST", base + "/copy-from-dev", body={"x": 1})[0], 200)
            self.assertEqual(call("PUT", base, body={"x": 1})[0], 403)
            self.assertEqual(call("POST", base + "/rollback", body={"x": 1})[0], 403)


class ServiceToggleRouteTests(unittest.TestCase):
    def setUp(self):
        self.updates = []
        outer = self

        class FakeService:
            def update(self, payload, actor):
                outer.updates.append((payload.get("mode"), actor["role"]))
                return {"serviceControl": {"mode": payload.get("mode")}, "replayed": False}

        app = handler.AppContext.__new__(handler.AppContext)
        app.service = FakeService()
        patcher = patch.object(handler, "_context", return_value=app)
        patcher.start()
        self.addCleanup(patcher.stop)

    PATH = "/v1/environments/live/service-control"

    @patch.dict("os.environ", {"LIVE_ADMIN_READ_ONLY": "true"})
    def test_live_toggle_is_blocked_unless_switch_is_on(self):
        status, body = call("PUT", self.PATH, body={"mode": "HARD_MAINTENANCE"})
        self.assertEqual((status, body["error"]), (403, "LIVE_ADMIN_READ_ONLY"))
        self.assertEqual(self.updates, [])

    @patch.dict("os.environ", {"LIVE_ADMIN_READ_ONLY": "true", "LIVE_SERVICE_TOGGLE_ENABLED": "true"})
    def test_live_toggle_allows_only_admin_and_open_or_hard_maintenance(self):
        self.assertEqual(call("PUT", self.PATH, body={"mode": "HARD_MAINTENANCE"})[0], 200)
        self.assertEqual(call("PUT", self.PATH, body={"mode": "OPEN"})[0], 200)
        self.assertEqual(call("PUT", self.PATH, body={"mode": "READ_ONLY"})[0], 403)
        self.assertEqual(call("PUT", self.PATH, "operator", {"mode": "OPEN"})[0], 403)
        self.assertEqual(call("POST", "/v1/environments/live/tables/energy/rollback", body={"x": 1})[0], 403)
        self.assertEqual(self.updates, [("HARD_MAINTENANCE", "admin"), ("OPEN", "admin")])


class LiveMailRouteTests(unittest.TestCase):
    def setUp(self):
        outer = self
        self.sent = []

        class FakeMail:
            def send(self, payload, actor):
                outer.sent.append(("send", actor["role"]))
                return {"replayed": False, "mail": {}}

            def cancel(self, mail_id, payload, actor):
                outer.sent.append(("cancel", mail_id))
                return {"mail": {}}

        app = handler.AppContext.__new__(handler.AppContext)
        app.mail = FakeMail()
        patcher = patch.object(handler, "_context", return_value=app)
        patcher.start()
        self.addCleanup(patcher.stop)

    SEND = "/v1/environments/live/mails"
    CANCEL = "/v1/environments/live/mails/1700000000-" + "a" * 32 + "/cancel"

    @patch.dict("os.environ", {"LIVE_ADMIN_READ_ONLY": "true"})
    def test_live_mail_is_blocked_unless_switch_is_on(self):
        status, body = call("POST", self.SEND, body={"x": 1})
        self.assertEqual((status, body["error"]), (403, "LIVE_ADMIN_READ_ONLY"))
        self.assertEqual(self.sent, [])

    @patch.dict("os.environ", {"LIVE_ADMIN_READ_ONLY": "true", "LIVE_MAIL_ENABLED": "true"})
    def test_live_mail_send_and_cancel_open_but_other_writes_stay_blocked(self):
        self.assertEqual(call("POST", self.SEND, body={"x": 1})[0], 201)
        self.assertEqual(call("POST", self.CANCEL, body={"x": 1})[0], 200)
        self.assertEqual(call("PUT", "/v1/environments/live/service-control", body={"mode": "OPEN"})[0], 403)
        self.assertEqual(call("POST", "/v1/environments/live/tables/energy/rollback", body={"x": 1})[0], 403)
        self.assertEqual([item[0] for item in self.sent], ["send", "cancel"])


if __name__ == "__main__":
    unittest.main()
