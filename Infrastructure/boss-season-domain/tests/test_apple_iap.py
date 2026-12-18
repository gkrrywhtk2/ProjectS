import sys
import unittest
from copy import deepcopy
from pathlib import Path
from types import SimpleNamespace
from uuid import uuid4

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_iap import (ApplePurchaseRejected, validate_signed_consumable,
                                 validate_signed_no_ads, validate_signed_uid_no_ads, make_dev_sandbox_verifier,
                                 make_production_verifier, verify_current_live_transaction, AppleVerificationUnavailable)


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

    def test_no_ads_requires_signed_nonconsumable_for_same_account(self):
        self.transaction.type = "Non-Consumable"
        self.transaction.productId = "projects.noads.permanent"
        transaction = self.transaction
        class Verifier:
            def verify_and_decode_signed_transaction(self, signed):
                return transaction
        args = {key: value for key, value in self.args.items() if key != "catalog"}
        grant = validate_signed_no_ads("signed-jws", Verifier(), **args)
        self.assertEqual((grant.product_id, grant.account_token), ("projects.noads.permanent", self.token))
        for field, value in (("appAccountToken", str(uuid4())), ("type", "Consumable"),
                             ("productId", "projects.gems.handful"), ("revocationDate", 123),
                             ("environment", "Production"), ("quantity", 2)):
            with self.subTest(field=field):
                previous = getattr(transaction, field)
                setattr(transaction, field, value)
                with self.assertRaises(ApplePurchaseRejected):
                    validate_signed_no_ads("signed-jws", Verifier(), **args)
                setattr(transaction, field, previous)

    def test_repeatable_uid_no_ads_requires_the_expected_product_and_account(self):
        self.transaction.productId = "projects.noads.uid"
        transaction = self.transaction
        class Verifier:
            def verify_and_decode_signed_transaction(self, signed): return transaction
        args = {key: value for key, value in self.args.items() if key != "catalog"}
        grant = validate_signed_uid_no_ads("signed-jws", Verifier(), **args)
        self.assertEqual((grant.product_id, grant.account_token), ("projects.noads.uid", self.token))
        transaction.appAccountToken = str(uuid4())
        with self.assertRaisesRegex(ApplePurchaseRejected, "ACCOUNT_MISMATCH"):
            validate_signed_uid_no_ads("signed-jws", Verifier(), **args)
        transaction.appAccountToken = self.token
        transaction.type = "Non-Consumable"
        with self.assertRaisesRegex(ApplePurchaseRejected, "PRODUCT_NOT_SUPPORTED"):
            validate_signed_uid_no_ads("signed-jws", Verifier(), **args)

    def test_production_uses_app_store_lookup_and_rejects_an_old_unrevoked_proof(self):
        initial = deepcopy(self.transaction)
        initial.environment, initial.bundleId = "Production", "com.komopirates.shootshoothero"
        current = deepcopy(initial)
        class Verifier:
            def verify_and_decode_signed_transaction(self, signed):
                return initial if signed == "client" else current
        class Apple:
            def get_transaction_info(self, transaction_id):
                assert transaction_id == "123456"
                return SimpleNamespace(signedTransactionInfo="server")
        def verify():
            return verify_current_live_transaction("client", Verifier(), Apple(), player_id=self.token,
                catalog={"projects.gems.handful": 120})
        self.assertEqual(verify().gems, 120)
        current.revocationDate = 123
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_REVOKED"):
            verify()
        current.revocationDate = None
        current.transactionId = "654321"
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_CHANGED"):
            verify()
        current.transactionId = initial.transactionId
        current.environment = "Sandbox"
        with self.assertRaisesRegex(ApplePurchaseRejected, "APP_OR_ENVIRONMENT_MISMATCH"):
            verify()

    def test_production_lookup_failure_never_grants(self):
        transaction = deepcopy(self.transaction)
        transaction.environment, transaction.bundleId = "Production", "com.komopirates.shootshoothero"
        class Verifier:
            def verify_and_decode_signed_transaction(self, signed): return transaction
        class Offline:
            def get_transaction_info(self, transaction_id): raise TimeoutError()
        with self.assertRaises(AppleVerificationUnavailable):
            verify_current_live_transaction("client", Verifier(), Offline(), player_id=self.token,
                catalog={"projects.gems.handful": 120})

    def test_production_verifier_rejects_unsigned_proofs(self):
        try:
            from appstoreserverlibrary.signed_data_verifier import VerificationException
        except ImportError:
            self.skipTest("Apple server library is not installed")
        certificate = Path(__file__).resolve().parents[2] / "apple-iap" / "certificates" / "AppleRootCA-G3.cer"
        verifier = make_production_verifier(certificate)
        with self.assertRaises(VerificationException):
            verifier.verify_and_decode_signed_transaction("eyJhbGciOiJub25lIn0.e30.")


if __name__ == "__main__":
    unittest.main()
