import json
import sys
import unittest
from pathlib import Path
from unittest.mock import patch
from uuid import uuid4

from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric import ec, rsa

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_iap import LIVE_BUNDLE
from project_s_apple_server_api import AppleServerApiConfigurationError, make_app_store_client


def pem(key):
    return key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8,
                             serialization.NoEncryption()).decode("ascii")


class AppleServerApiClientTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.private_key = pem(ec.generate_private_key(ec.SECP256R1()))

    def setUp(self):
        self.config = {"issuerId": str(uuid4()), "keyId": "ABCDEF1234", "bundleId": LIVE_BUNDLE,
                       "privateKey": self.private_key}

    def make(self, environment="Production"):
        return make_app_store_client(json.dumps(self.config), environment=environment)

    def test_each_environment_has_an_explicit_apple_endpoint(self):
        production = self.make()
        sandbox = self.make("Sandbox")
        self.assertEqual(production._base_url, "https://api.storekit.apple.com")
        self.assertEqual(sandbox._base_url, "https://api.storekit-sandbox.apple.com")
        for bad in ("Xcode", "live", "", None):
            with self.subTest(environment=bad), self.assertRaises(AppleServerApiConfigurationError):
                self.make(bad)

    def test_invalid_or_broadened_config_is_rejected_without_leaking_secrets(self):
        invalid = (("issuerId", "invalid"), ("issuerId", []), ("keyId", "not-a-key"),
                   ("bundleId", "other.app"), ("privateKey", "private-marker"),
                   ("extra", "unexpected"))
        for field, value in invalid:
            with self.subTest(field=field, value_type=type(value).__name__):
                original = dict(self.config)
                self.config[field] = value
                with self.assertRaises(AppleServerApiConfigurationError) as error:
                    self.make()
                self.assertNotIn("private-marker", str(error.exception))
                self.config = original
        del self.config["issuerId"]
        with self.assertRaises(AppleServerApiConfigurationError):
            self.make()

    def test_only_ec_p256_signing_key_is_accepted(self):
        for key in (ec.generate_private_key(ec.SECP384R1()),
                    rsa.generate_private_key(public_exponent=65537, key_size=2048)):
            with self.subTest(key_type=type(key).__name__):
                self.config["privateKey"] = pem(key)
                with self.assertRaises(AppleServerApiConfigurationError):
                    self.make()

    def test_timeout_leaves_time_for_lambda_failure_handling(self):
        client = self.make("Sandbox")
        with patch("project_s_apple_server_api.requests.request") as request:
            client._execute_request("GET", "https://example.invalid", {}, {"auth": "redacted"}, None, None)
        self.assertEqual(request.call_args.kwargs["timeout"], (2.5, 8.0))

    def test_malformed_json_is_rejected(self):
        for value in (None, "", "not-json", "[]"):
            with self.subTest(value=value), self.assertRaises(AppleServerApiConfigurationError):
                make_app_store_client(value, environment="Sandbox")


if __name__ == "__main__":
    unittest.main()
