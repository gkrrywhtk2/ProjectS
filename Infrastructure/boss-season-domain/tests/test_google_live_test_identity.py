"""Test verified Google claims without trusting client-provided email."""
import base64
import json
import time
import unittest

import rsa

from project_s_boss.domain import BossError
from project_s_google_live_test_identity import approval_digest, verify_live_test_identity


def b64(value):
    return base64.urlsafe_b64encode(value).rstrip(b"=").decode("ascii")


class LiveTestIdentityTests(unittest.TestCase):
    def setUp(self):
        public, self.private = rsa.newkeys(1024)
        number = lambda value: b64(value.to_bytes((value.bit_length() + 7) // 8, "big"))
        self.keys = [{"kid": "test", "kty": "RSA", "n": number(public.n), "e": number(public.e)}]
        self.secret = b"k" * 32
        self.allowed = frozenset(approval_digest(e, self.secret) for e in ("one@gmail.com", "two@gmail.com"))

    def token(self, **changes):
        claims = {"iss": "https://accounts.google.com", "aud": "client-id", "exp": int(time.time()) + 60,
                  "sub": "stable-google-sub", "nonce": "server-nonce", "email": "one@gmail.com", "email_verified": True}
        claims.update(changes)
        body = b64(b'{"alg":"RS256","kid":"test"}') + "." + b64(json.dumps(claims).encode())
        return body + "." + b64(rsa.sign(body.encode(), self.private, "SHA-256"))

    def verify(self, token):
        return verify_live_test_identity(token, audience="client-id", keys=self.keys, nonce="server-nonce",
            approval_key=self.secret, approved_email_digests=self.allowed)

    def test_approved_verified_email_returns_only_digests(self):
        result = self.verify(self.token(email="ONE@gmail.com"))
        self.assertEqual(result["approvalDigest"], approval_digest("one@gmail.com", self.secret))
        self.assertEqual(len(result["subjectDigest"]), 64)
        self.assertNotIn("gmail.com", repr(result))

    def test_unverified_or_unapproved_email_is_rejected(self):
        for changes in ({"email_verified": False}, {"email_verified": "true"}, {"email": "other@gmail.com"},
                        {"email": None}):
            with self.subTest(changes=changes), self.assertRaises(BossError) as error:
                self.verify(self.token(**changes))
            self.assertEqual(error.exception.code, "GOOGLE_TEST_NOT_APPROVED")

    def test_signature_nonce_audience_and_expiry_are_required(self):
        for changes in ({"nonce": "other"}, {"aud": "other"}, {"exp": 1}, {"iss": "https://gmail.com"}):
            with self.subTest(changes=changes), self.assertRaises(BossError) as error:
                self.verify(self.token(**changes))
            self.assertEqual(error.exception.code, "GOOGLE_PROOF_INVALID")
        token = self.token()
        with self.assertRaises(BossError): self.verify(token[:-4] + "abcd")

    def test_server_approval_set_supports_one_to_fifty_accounts(self):
        for count in (1, 3, 50):
            approved = {approval_digest("one@gmail.com", self.secret)}
            approved.update(approval_digest(f"tester{i}@gmail.com", self.secret) for i in range(count - 1))
            with self.subTest(count=count):
                result = verify_live_test_identity(self.token(), audience="client-id", keys=self.keys,
                    nonce="server-nonce", approval_key=self.secret, approved_email_digests=frozenset(approved))
                self.assertEqual(result["approvalDigest"], approval_digest("one@gmail.com", self.secret))
        for count in (0, 51):
            approved = frozenset(approval_digest(f"tester{i}@gmail.com", self.secret) for i in range(count))
            with self.subTest(count=count), self.assertRaises(BossError) as error:
                verify_live_test_identity(self.token(), audience="client-id", keys=self.keys, nonce="server-nonce",
                    approval_key=self.secret, approved_email_digests=approved)
            self.assertEqual(error.exception.code, "GOOGLE_TEST_CONFIGURATION_INVALID")

    def test_non_gmail_verified_address_is_not_trusted_for_this_test(self):
        approvals = frozenset((approval_digest("one@gmail.com", self.secret),
                               approval_digest("other@example.org", self.secret)))
        with self.assertRaises(BossError) as error:
            verify_live_test_identity(self.token(email="other@example.org"), audience="client-id", keys=self.keys,
                nonce="server-nonce", approval_key=self.secret, approved_email_digests=approvals)
        self.assertEqual(error.exception.code, "GOOGLE_TEST_NOT_APPROVED")


if __name__ == "__main__": unittest.main()
