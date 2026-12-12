import sys
import unittest
from pathlib import Path
from types import SimpleNamespace

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from appstoreserverlibrary.signed_data_verifier import VerificationException, VerificationStatus
from project_s_apple_iap import ApplePurchaseRejected
from project_s_apple_purchase_routing import verified_transaction_environment


class Verifier:
    def __init__(self, environment=None, failure=None):
        self.environment, self.failure, self.calls = environment, failure, 0

    def verify_and_decode_signed_transaction(self, proof):
        self.calls += 1
        if self.failure:
            raise VerificationException(self.failure)
        return SimpleNamespace(environment=self.environment)


class ApplePurchaseRoutingTests(unittest.TestCase):
    def test_production_never_uses_sandbox_verifier(self):
        prod, sandbox = Verifier("Production"), Verifier("Sandbox")
        self.assertEqual(verified_transaction_environment("proof", production_verifier=prod,
                         sandbox_verifier=sandbox), ("Production", prod))
        self.assertEqual(sandbox.calls, 0)

    def test_only_an_approved_sandbox_with_a_valid_proof_is_routed_to_sandbox(self):
        prod = Verifier(failure=VerificationStatus.INVALID_ENVIRONMENT)
        sandbox = Verifier("Sandbox")
        self.assertEqual(verified_transaction_environment("proof", production_verifier=prod,
                         sandbox_verifier=sandbox), ("Sandbox", sandbox))
        with self.assertRaises(VerificationException):
            verified_transaction_environment("proof", production_verifier=prod)

    def test_invalid_signature_or_network_failure_never_falls_back(self):
        for failure in (VerificationStatus.VERIFICATION_FAILURE, VerificationStatus.INVALID_CERTIFICATE,
                        VerificationStatus.INVALID_APP_IDENTIFIER, VerificationStatus.RETRYABLE_VERIFICATION_FAILURE):
            with self.subTest(failure=failure):
                prod, sandbox = Verifier(failure=failure), Verifier("Sandbox")
                with self.assertRaises(VerificationException):
                    verified_transaction_environment("proof", production_verifier=prod, sandbox_verifier=sandbox)
                self.assertEqual(sandbox.calls, 0)

    def test_mismatched_or_malformed_transactions_fail_closed(self):
        with self.assertRaises(ApplePurchaseRejected):
            verified_transaction_environment("", production_verifier=Verifier("Production"))
        with self.assertRaises(ApplePurchaseRejected):
            verified_transaction_environment("proof", production_verifier=Verifier("Sandbox"))
        with self.assertRaises(ApplePurchaseRejected):
            verified_transaction_environment("proof", production_verifier=Verifier(failure=VerificationStatus.INVALID_ENVIRONMENT),
                                             sandbox_verifier=Verifier("Production"))


if __name__ == "__main__":
    unittest.main()
