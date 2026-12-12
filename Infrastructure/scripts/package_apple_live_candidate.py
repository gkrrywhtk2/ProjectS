#!/usr/bin/env python3
"""Overlay reviewed Apple IAP files on the currently deployed Lambda layers.

This deliberately preserves every unrelated deployed byte. It is useful when
the Unity workspace contains independent, uncommitted work that must not be
rolled into a billing release. A separate manifest records all source hashes.
"""
import argparse
import hashlib
import json
from pathlib import Path
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED


ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "boss-season-domain/python"
MODULES = (
    "project_s_apple_iap.py", "project_s_apple_live_consumable.py", "project_s_apple_live_no_ads.py",
    "project_s_apple_no_ads_refund.py", "project_s_apple_sandbox_no_ads_refund.py",
    "project_s_apple_notification_drain.py", "project_s_apple_notification_history.py",
    "project_s_apple_notification_inbox.py", "project_s_apple_notification_receiver.py",
    "project_s_apple_notification_runner.py", "project_s_apple_notification_worker.py",
    "project_s_apple_purchase_routing.py", "project_s_apple_refund_ledger.py",
    "project_s_apple_refund_plan.py", "project_s_apple_server_api.py", "project_s_apple_unmatched_refund.py",
    "project_s_cross_store_no_ads.py",
)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def read_layer(path):
    with ZipFile(path) as archive:
        names = [info.filename for info in archive.infolist() if not info.is_dir()]
        if len(names) != len(set(names)) or any(name.startswith("/") or "\\" in name or ".." in Path(name).parts for name in names):
            raise ValueError("Baseline layer contains unsafe or duplicate paths")
        return {name: archive.read(name) for name in names}


def write_layer(path, files):
    with ZipFile(path, "w", compression=ZIP_DEFLATED) as archive:
        for name, data in sorted(files.items()):
            info = ZipInfo(name, (2026, 1, 1, 0, 0, 0))
            info.compress_type = ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            archive.writestr(info, data)


def package(domain_baseline, apple_baseline, output):
    if output.exists() and any(output.iterdir()):
        raise ValueError("Candidate output must be an empty directory")
    output.mkdir(parents=True, exist_ok=True)
    domain = read_layer(domain_baseline)
    apple = read_layer(apple_baseline)
    source_files = {"python/" + name: (SOURCE / name).read_bytes() for name in MODULES}
    existing = "python/project_s_apple_iap.py"
    verifier = "python/appstoreserverlibrary/signed_data_verifier.py"
    if existing not in domain or existing not in apple or domain[existing] != apple[existing] or verifier not in apple:
        raise ValueError("Apple IAP baseline layers are missing or inconsistent")
    expected = b"                    timeout=30,\n"
    if apple[verifier].count(expected) != 1:
        raise ValueError("Pinned Apple SDK OCSP timeout requires review")
    apple[verifier] = apple[verifier].replace(expected, b"                    timeout=(2.0, 4.0),\n")
    domain.update(source_files)
    apple[existing] = source_files[existing]
    domain_path, apple_path = output / "domain.zip", output / "apple-iap-layer.zip"
    write_layer(domain_path, domain)
    write_layer(apple_path, apple)
    source_root = output / "domain-source"
    source_root.mkdir(exist_ok=True)
    # Extract only Python files for the existing deployment layer-overlap check.
    for name, data in domain.items():
        if name.startswith("python/") and name.endswith(".py"):
            path = source_root / name.removeprefix("python/")
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
    manifest = {"domainBaselineSha256": digest(domain_baseline.read_bytes()),
                "appleBaselineSha256": digest(apple_baseline.read_bytes()),
                "domainSha256": digest(domain_path.read_bytes()), "appleSha256": digest(apple_path.read_bytes()),
                "overlaidSources": {name: digest(data) for name, data in sorted(source_files.items())},
                "appleSdkOcspTimeout": "connect 2 seconds, read 4 seconds"}
    (output / "manifest.json").write_text(json.dumps(manifest, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    return manifest


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--domain-baseline", type=Path, required=True)
    parser.add_argument("--apple-baseline", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    print(json.dumps(package(args.domain_baseline, args.apple_baseline, args.output), indent=2, sort_keys=True))
