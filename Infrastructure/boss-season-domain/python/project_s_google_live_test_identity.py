"""Verified Google identity for an isolated live internal test.

The isolated HTTP route is gated separately; this primitive opens no API.
Trusted configuration must provide a bounded set of keyed approval digests and the
matching secret key; no client-supplied email is ever used as authority.
"""
import hashlib
import hmac
import json
import re

from project_s_apple_auth import decode, digest, verify_token
from project_s_boss.domain import BossError
from project_s_google_auth import ISSUERS
from project_s_google_live_limits import MAX_INTERNAL_TEST_PLAYERS


def approval_digest(email, key):
    if (not isinstance(email, str) or email != email.strip() or not 3 <= len(email) <= 254
            or not email.isascii() or email.count("@") != 1 or any(c.isspace() for c in email)
            or not isinstance(key, bytes) or len(key) < 32):
        raise BossError("GOOGLE_TEST_CONFIGURATION_INVALID", 503)
    return hmac.new(key, email.lower().encode("ascii"), hashlib.sha256).hexdigest()


def verify_live_test_identity(token, *, audience, keys, nonce, approval_key, approved_email_digests):
    if (not isinstance(audience, str) or not audience or not isinstance(nonce, str) or not nonce
            or not isinstance(approval_key, bytes) or len(approval_key) < 32
            or not isinstance(approved_email_digests, (set, frozenset))
            or not 1 <= len(approved_email_digests) <= MAX_INTERNAL_TEST_PLAYERS
            or any(not isinstance(value, str) or not re.fullmatch(r"[0-9a-f]{64}", value) for value in approved_email_digests)):
        raise BossError("GOOGLE_TEST_CONFIGURATION_INVALID", 503)
    # verify_token checks signature, issuer, audience, expiration, subject and
    # the server-generated challenge nonce before any claim is trusted.
    subject = verify_token(token, audience, keys, nonce, ISSUERS, "GOOGLE_PROOF_INVALID")
    try:
        claims = json.loads(decode(token.split(".")[1]))
        email = claims.get("email")
        # Approved accounts currently must be Gmail accounts. For non-Gmail email,
        # email_verified alone does not prove current ownership; do not widen
        # this test admission without an appropriate separate policy.
        if claims.get("email_verified") is not True:
            print(json.dumps({"event": "google_live_test_rejected", "stage": "identity", "reason": "email_not_verified"}))
            raise ValueError()
        if not isinstance(email, str) or not email.strip():
            print(json.dumps({"event": "google_live_test_rejected", "stage": "identity", "reason": "email_missing"}))
            raise ValueError()
        if not email.lower().endswith("@gmail.com"):
            print(json.dumps({"event": "google_live_test_rejected", "stage": "identity", "reason": "email_not_gmail"}))
            raise ValueError()
        approved = approval_digest(email, approval_key)
        if not any(hmac.compare_digest(approved, expected) for expected in approved_email_digests):
            print(json.dumps({"event": "google_live_test_rejected", "stage": "identity", "reason": "email_not_allowlisted"}))
            raise ValueError()
    except (ValueError, TypeError, AttributeError, KeyError, BossError):
        raise BossError("GOOGLE_TEST_NOT_APPROVED", 403) from None
    return {"subjectDigest": digest(subject), "approvalDigest": approved}
