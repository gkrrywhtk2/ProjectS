"""Release must never carry test-only refund triggers or transaction history."""
import importlib.util
import unittest
from pathlib import Path

PATH = Path(__file__).resolve().parents[1] / "TestFlight/verify_refund_qa_plist.py"
SPEC = importlib.util.spec_from_file_location("refund_qa_plist_policy", PATH)
POLICY = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(POLICY)


class RefundQAPlistTests(unittest.TestCase):
    def test_qa_requires_all_three_settings_and_preserves_google_url(self):
        data = {"CFBundleURLTypes": [{"CFBundleURLSchemes": ["com.google.example"]},
                                      {"CFBundleURLSchemes": [POLICY.QA_SCHEME]}],
                POLICY.QA_MARKER: True, POLICY.HISTORY: True}
        POLICY.verify(data, POLICY.QA_PROFILE)
        for key in (POLICY.QA_MARKER, POLICY.HISTORY, "CFBundleURLTypes"):
            with self.subTest(missing=key):
                changed = dict(data)
                changed.pop(key)
                with self.assertRaises(ValueError):
                    POLICY.verify(changed, POLICY.QA_PROFILE)

    def test_every_non_qa_profile_rejects_each_test_setting_even_if_false(self):
        for profile in ("", "ios-live", "ios-dev", "ios-live-testflight"):
            POLICY.verify({"CFBundleURLTypes": [{"CFBundleURLSchemes": ["com.google.example"]}]}, profile)
            for leak in ({POLICY.QA_MARKER: False}, {POLICY.HISTORY: False},
                         {"CFBundleURLTypes": [{"CFBundleURLSchemes": [POLICY.QA_SCHEME]}]}):
                with self.subTest(profile=profile, leak=leak):
                    with self.assertRaises(ValueError):
                        POLICY.verify(leak, profile)

    def test_qa_rejects_duplicate_scheme_and_invalid_flags(self):
        base = {"CFBundleURLTypes": [{"CFBundleURLSchemes": [POLICY.QA_SCHEME]}],
                POLICY.QA_MARKER: True, POLICY.HISTORY: True}
        for change in ({POLICY.QA_MARKER: 1}, {POLICY.HISTORY: False},
                       {"CFBundleURLTypes": [{"CFBundleURLSchemes": [POLICY.QA_SCHEME, POLICY.QA_SCHEME]}]}):
            with self.subTest(change=change):
                with self.assertRaises(ValueError):
                    POLICY.verify({**base, **change}, POLICY.QA_PROFILE)


if __name__ == "__main__":
    unittest.main()
