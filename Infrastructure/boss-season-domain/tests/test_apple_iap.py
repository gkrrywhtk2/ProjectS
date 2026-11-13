import sys
import unittest
from pathlib import Path
from types import SimpleNamespace
from uuid import uuid4

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_iap import ApplePurchaseRejected, validate_signed_consumable, make_dev_sandbox_verifier


class ApplePurchaseValidationTests(unittest.TestCase):
    def setUp(self):
        self.token = str(uuid4())
        self.transaction = SimpleNamespace(environment="Sandbox", bundleId="com.example.dev",
            appAccountToken=self.token, productId="projects.gems.handful", type="Consumable",
            transactionId="123456", quantity=1, revocationDate=None)
        self.args = dict(expected_bundle_id="com.example.dev", expected_environment="Sandbox",
                         expected_account_token=self.token, catalog={"projects.gems.handful": 120})

    def validate(self):
        transaction = self.transaction
        class Verifier:
            def verify_and_decode_signed_transaction(self, signed):
                self.assertion = signed
                return transaction
        return validate_signed_consumable("signed-jws", Verifier(), **self.args)

    def test_verified_purchase_uses_server_catalog(self):
        result = self.validate()
        self.assertEqual((result.transaction_id, result.gems), ("123456", 120))

    def test_rejects_wrong_account_bundle_environment_or_product(self):
        for field, value in (("appAccountToken", str(uuid4())), ("appAccountToken", None),
                             ("bundleId", "other.app"), ("environment", "Production"),
                             ("productId", "other"), ("type", "Non-Consumable"),
                             ("transactionId", "bad/id"), ("quantity", 2),
                             ("quantity", True), ("revocationDate", 123)):
            with self.subTest(field=field, value=value):
                previous = getattr(self.transaction, field)
                setattr(self.transaction, field, value)
                with self.assertRaises(ApplePurchaseRejected):
                    self.validate()
                setattr(self.transaction, field, previous)

    def test_signature_failure_never_grants(self):
        class RejectingVerifier:
            def verify_and_decode_signed_transaction(self, signed):
                raise ValueError("invalid signature")
        with self.assertRaisesRegex(ValueError, "invalid signature"):
            validate_signed_consumable("bad-jws", RejectingVerifier(), **self.args)

    def test_official_verifier_rejects_unsigned_transaction(self):
        try:
            from appstoreserverlibrary.models.Environment import Environment
            from appstoreserverlibrary.signed_data_verifier import SignedDataVerifier, VerificationException
        except ImportError:
            self.skipTest("Apple server library is not installed")
        verifier = SignedDataVerifier([], True, Environment.SANDBOX, "com.example.dev")
        with self.assertRaises(VerificationException):
            validate_signed_consumable("eyJhbGciOiJub25lIn0.e30.", verifier, **self.args)

    def test_dev_verifier_requires_pinned_apple_root(self):
        try:
            from appstoreserverlibrary.signed_data_verifier import VerificationException
        except ImportError:
            self.skipTest("Apple server library is not installed")
        certificate = Path(__file__).resolve().parents[2] / "apple-iap" / "certificates" / "AppleRootCA-G3.cer"
        verifier = make_dev_sandbox_verifier(certificate)
        with self.assertRaises(VerificationException):
            verifier.verify_and_decode_signed_transaction("eyJhbGciOiJub25lIn0.e30.")

    def test_catalog_and_environment_are_validated(self):
        self.args["catalog"] = {"projects.gems.handful": -1}
        with self.assertRaises(ApplePurchaseRejected):
            self.validate()
        self.args["expected_environment"] = "Xcode"
        with self.assertRaises(ApplePurchaseRejected):
            self.validate()


if __name__ == "__main__":
    unittest.main()
