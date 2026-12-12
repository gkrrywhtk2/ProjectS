"""Choose an Apple transaction environment only after signature verification."""

from appstoreserverlibrary.signed_data_verifier import VerificationException, VerificationStatus

from project_s_apple_iap import ApplePurchaseRejected


def verified_transaction_environment(signed_transaction, *, production_verifier, sandbox_verifier=None):
    """Verify Production first, and allow approved Sandbox only on an environment mismatch.

    Apple's verifier checks the signing chain and bundle before reporting an
    environment mismatch.  A malformed signature or a network/OCSP failure
    must never be treated as proof of a Sandbox transaction.  The returned
    verifier remains responsible for validating product, player and amount.
    """
    if not isinstance(signed_transaction, str) or not 1 <= len(signed_transaction) <= 32_768:
        raise ApplePurchaseRejected("INVALID_SIGNED_TRANSACTION")
    try:
        transaction = production_verifier.verify_and_decode_signed_transaction(signed_transaction)
        environment = getattr(transaction, "environment", None)
        environment = getattr(environment, "value", environment)
        if environment != "Production":
            raise ApplePurchaseRejected("APP_OR_ENVIRONMENT_MISMATCH")
        return "Production", production_verifier
    except VerificationException as error:
        if error.status != VerificationStatus.INVALID_ENVIRONMENT or sandbox_verifier is None:
            raise
    transaction = sandbox_verifier.verify_and_decode_signed_transaction(signed_transaction)
    environment = getattr(transaction, "environment", None)
    environment = getattr(environment, "value", environment)
    if environment != "Sandbox":
        raise ApplePurchaseRejected("APP_OR_ENVIRONMENT_MISMATCH")
    return "Sandbox", sandbox_verifier
