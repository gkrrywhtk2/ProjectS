"""Read-only role probe keeps credentials and Google response data private."""
import importlib.util
from pathlib import Path
import unittest
from unittest.mock import Mock

spec = importlib.util.spec_from_file_location("live_wif_probe", Path(__file__).resolve().parents[1] / "google-iap/live_wif_probe.py")
probe = importlib.util.module_from_spec(spec)
spec.loader.exec_module(probe)


class ProbeTests(unittest.TestCase):
    def setUp(self):
        self.sts = Mock()
        self.sts.get_caller_identity.return_value = {"Arn": f"arn:aws:sts::{probe.ACCOUNT}:assumed-role/{probe.ROLES['consume']}/test"}
        self.secret = Mock()
        self.secret.get_secret_value.return_value = {"SecretString": '{"type":"external_account","secret":"never-print"}'}
        self.aws = Mock()
        self.aws.client.side_effect = lambda name: {"sts": self.sts, "secretsmanager": self.secret}[name]
        self.response = Mock(status_code=200)
        self.play = Mock()
        self.play.get.return_value = self.response
        self.factory = Mock(return_value=self.play)

    def test_success_reads_only_play_status(self):
        result = probe.run_probe("consume", self.aws, self.factory)
        self.assertEqual(result, {"stage": "COMPLETE", "googleAuth": "OK", "voidListHttpStatus": 200})
        self.response.close.assert_called_once()
        self.play.get.assert_called_once()
        self.assertTrue(self.play.get.call_args.kwargs["stream"])
        self.assertNotIn("never-print", repr(result))

    def test_wrong_role_never_reads_secret(self):
        self.assertEqual(probe.run_probe("api", self.aws, self.factory), {"stage": "AWS_ROLE_MISMATCH"})
        self.secret.get_secret_value.assert_not_called()
        self.factory.assert_not_called()

    def test_auth_error_does_not_expose_exception(self):
        self.factory.side_effect = RuntimeError("never-print")
        result = probe.run_probe("consume", self.aws, self.factory)
        self.assertEqual(result, {"stage": "GOOGLE_AUTH_FAILED"})
        self.assertNotIn("never-print", repr(result))
        self.play.get.assert_not_called()

    def test_failed_api_reports_only_allowlisted_reason(self):
        self.response.status_code = 404
        self.response.raw.read.return_value = b'{"error":{"errors":[{"reason":"notFound","message":"never-print"}]}}'
        result = probe.run_probe("consume", self.aws, self.factory)
        self.assertEqual(result["errorReason"], "notFound")
        self.assertNotIn("never-print", repr(result))
        self.response.raw.read.return_value = b'{"error":{"errors":[{"reason":"never-print"}]}}'
        result = probe.run_probe("consume", self.aws, self.factory)
        self.assertEqual(result["errorReason"], "OTHER_OR_ABSENT")
        self.assertNotIn("never-print", repr(result))

    def test_error_status_and_message_are_safely_classified(self):
        self.response.status_code = 404
        self.response.raw.read.return_value = b'{"error":{"code":404,"status":"NOT_FOUND","message":"Requested entity was not found: never-print"}}'
        result = probe.run_probe("consume", self.aws, self.factory)
        self.assertEqual((result["errorCode"], result["errorStatus"], result["messageClass"]),
                         (404, "NOT_FOUND", "REQUESTED_ENTITY_NOT_FOUND"))
        self.assertNotIn("never-print", repr(result))
        self.response.raw.read.return_value = b'<html>never-print</html>'
        result = probe.run_probe("consume", self.aws, self.factory)
        self.assertEqual(result["errorFormat"], "HTML")
        self.assertNotIn("never-print", repr(result))


if __name__ == "__main__": unittest.main()
