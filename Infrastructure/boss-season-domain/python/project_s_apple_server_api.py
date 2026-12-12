"""Explicitly scoped App Store Server API client for the official iOS app.

This module does not activate billing or grant access to the AWS secret. The
caller must obtain the secret from trusted server configuration and must choose
the environment after verifying Apple's signed transaction or notification.
"""

import json
import re
from uuid import UUID

import requests
from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric import ec
from appstoreserverlibrary.api_client import AppStoreServerAPIClient
from appstoreserverlibrary.models.Environment import Environment

from project_s_apple_iap import LIVE_BUNDLE


_KEY_ID = re.compile(r"[A-Z0-9]{10}\Z")
_SECRET_KEYS = frozenset({"issuerId", "keyId", "bundleId", "privateKey"})


class AppleServerApiConfigurationError(ValueError):
    """The server-owned App Store API configuration is invalid."""


class _BoundedAppStoreServerAPIClient(AppStoreServerAPIClient):
    def _execute_request(self, method, url, params, headers, json, data):
        # Apple's library defaults to 30 seconds, longer than the current game
        # Lambda timeout. Leave room for DynamoDB commit and a controlled error.
        return requests.request(method, url, params=params, headers=headers, json=json, data=data,
                                timeout=(2.5, 8.0))


def make_app_store_client(secret_string, *, environment):
    """Validate the secret and create a client for exactly one Apple environment.

    Do not retry against the other environment on a 401 or 404: a TestFlight
    transaction is not a production payment, even for the same app bundle.
    """
    if environment not in ("Production", "Sandbox"):
        raise AppleServerApiConfigurationError("APPLE_API_ENVIRONMENT_INVALID")
    if not isinstance(secret_string, str) or not 1 <= len(secret_string) <= 16_384:
        raise AppleServerApiConfigurationError("APPLE_API_CONFIG_INVALID")
    try:
        config = json.loads(secret_string)
        if not isinstance(config, dict) or set(config) != _SECRET_KEYS:
            raise ValueError()
        if config["bundleId"] != LIVE_BUNDLE:
            raise ValueError()
        key_id = config["keyId"]
        if not isinstance(key_id, str) or not _KEY_ID.fullmatch(key_id):
            raise ValueError()
        issuer_id = str(UUID(config["issuerId"]))
        key_pem = config["privateKey"]
        if not isinstance(key_pem, str) or not 1 <= len(key_pem) <= 4096:
            raise ValueError()
        signing_key = key_pem.encode("ascii")
        parsed = serialization.load_pem_private_key(signing_key, password=None)
        if not isinstance(parsed, ec.EllipticCurvePrivateKey) or not isinstance(parsed.curve, ec.SECP256R1):
            raise ValueError()
    except (ValueError, TypeError, KeyError, UnicodeError, AttributeError):
        # Never include the secret or the underlying parser's input in logs.
        raise AppleServerApiConfigurationError("APPLE_API_CONFIG_INVALID") from None
    apple_environment = Environment.PRODUCTION if environment == "Production" else Environment.SANDBOX
    return _BoundedAppStoreServerAPIClient(signing_key, key_id, issuer_id, LIVE_BUNDLE, apple_environment)
