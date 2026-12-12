#!/usr/bin/env python3
"""Build the isolated Python 3.12/Linux ARM64 Apple IAP verification layer."""
from hashlib import sha256
from pathlib import Path
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

root = Path(__file__).resolve().parents[1]
source = root / "apple-iap"
certificate = source / "certificates/AppleRootCA-G3.cer"
if sha256(certificate.read_bytes()).hexdigest() != "63343abfb89a6a03ebb57e9b3f5fa7be7c4f5c756f3017b3a8c488c3653e9179":
    raise SystemExit("Apple root certificate fingerprint mismatch")
destination = source / "dist/apple-iap-layer.zip"
destination.parent.mkdir(parents=True, exist_ok=True)
with TemporaryDirectory() as directory:
    python = Path(directory) / "python"
    subprocess.run([sys.executable, "-m", "pip", "install", "--disable-pip-version-check",
                    "--only-binary=:all:", "--platform", "manylinux2014_aarch64",
                    "--python-version", "3.12", "--implementation", "cp", "--ignore-requires-python",
                    "--target", str(python),
                    "-r", str(source / "requirements.txt")], check=True)
    # The pinned Apple SDK allows 30 seconds for each OCSP request, while the
    # API Gateway integration must answer within the game Lambda's 28-second
    # timeout. Bound only the network timeout; keep Apple's chain, revocation,
    # signature and environment verification unchanged. Fail closed if the
    # pinned SDK changes its implementation, so this is reviewed on upgrades.
    verifier = python / "appstoreserverlibrary/signed_data_verifier.py"
    verifier_source = verifier.read_text(encoding="utf-8")
    expected = "                    timeout=30,\n"
    if verifier_source.count(expected) != 1:
        raise SystemExit("Apple SDK OCSP timeout needs review for this pinned version")
    verifier.write_text(verifier_source.replace(expected, "                    timeout=(2.0, 4.0),\n"), encoding="utf-8")
    shutil.copyfile(certificate, python / "project_s_apple_root_ca_g3.cer")
    shutil.copyfile(root / "boss-season-domain/python/project_s_apple_iap.py", python / "project_s_apple_iap.py")
    with ZipFile(destination, "w", compression=ZIP_DEFLATED) as archive:
        for item in sorted(python.rglob("*")):
            if (not item.is_file() or "__pycache__" in item.parts
                    or item.relative_to(python).parts[0] == "bin"
                    or item.suffix in (".pyc", ".pyo")
                    or (item.name == "RECORD" and item.parent.name.endswith(".dist-info"))):
                continue
            info = ZipInfo("python/" + item.relative_to(python).as_posix(), (2026, 1, 1, 0, 0, 0))
            info.compress_type = ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            archive.writestr(info, item.read_bytes())
print(f"Built {destination} sha256={sha256(destination.read_bytes()).hexdigest()}")
