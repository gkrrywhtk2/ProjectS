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
                    "--python-version", "3.12", "--implementation", "cp", "--target", str(python),
                    "-r", str(source / "requirements.txt")], check=True)
    shutil.copyfile(certificate, python / "project_s_apple_root_ca_g3.cer")
    shutil.copyfile(root / "boss-season-domain/python/project_s_apple_iap.py", python / "project_s_apple_iap.py")
    with ZipFile(destination, "w", compression=ZIP_DEFLATED) as archive:
        for item in sorted(python.rglob("*")):
            if (not item.is_file() or "__pycache__" in item.parts
                    or item.relative_to(python).parts[0] == "bin"
                    or item.suffix in (".pyc", ".pyo")):
                continue
            info = ZipInfo("python/" + item.relative_to(python).as_posix(), (2026, 1, 1, 0, 0, 0))
            info.compress_type = ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            archive.writestr(info, item.read_bytes())
print(f"Built {destination} sha256={sha256(destination.read_bytes()).hexdigest()}")
