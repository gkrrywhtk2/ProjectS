#!/usr/bin/env python3
"""Prepare UID no-ads layers from verified deployed layer archives.

Only the purchase modules listed here are replaced. In particular, this must
not roll unrelated workspace changes into a LIVE billing deployment.
"""
import argparse
import hashlib
import json
import re
from pathlib import Path

from package_apple_live_candidate import read_layer, write_layer
from verify_live_iap_layers import verify


ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "boss-season-domain/python"
TEMPLATE = ROOT / "cloudformation/project-s-dev-guest-crud.yml"
MODULES = (
    "project_s_apple_iap.py",
    "project_s_apple_live_no_ads.py",
    "project_s_apple_no_ads_refund.py",
    "project_s_apple_sandbox_no_ads_refund.py",
    "project_s_apple_notification_worker.py",
    "project_s_apple_unmatched_refund.py",
    "project_s_google_no_ads.py",
)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def package(*, domain_baseline, google_baseline, apple_baseline, country_baseline,
            expected_hashes, output):
    baselines = {"domain": domain_baseline, "google": google_baseline,
                 "apple": apple_baseline, "country": country_baseline}
    if output.exists() and any(output.iterdir()):
        raise ValueError("Candidate output must be an empty directory")
    for name, path in baselines.items():
        expected = expected_hashes.get(name)
        if not isinstance(expected, str) or not re.fullmatch(r"[0-9a-f]{64}", expected):
            raise ValueError("Missing expected baseline hash: " + name)
        if digest(path.read_bytes()) != expected:
            raise ValueError("Deployed baseline hash changed: " + name)

    # Validate overlap and native dependencies before writing any candidates.
    verify(domain_baseline, google_baseline, other_layers=(apple_baseline, country_baseline))
    domain, google, apple = (read_layer(path) for path in (domain_baseline, google_baseline, apple_baseline))
    replacements = {}
    for module in MODULES:
        name = "python/" + module
        if name not in domain:
            raise ValueError("Deployed domain layer lacks " + name)
        replacements[name] = (SOURCE / module).read_bytes()
    apple_iap = "python/project_s_apple_iap.py"
    google_iap = "python/project_s_google_no_ads.py"
    if apple_iap not in apple or google_iap not in google:
        raise ValueError("Store-specific layers lack required purchase modules")

    original_hashes = {name: digest(domain[name]) for name in replacements}
    domain.update(replacements)
    apple[apple_iap] = replacements[apple_iap]
    google[google_iap] = replacements[google_iap]
    output.mkdir(parents=True, exist_ok=True)
    candidates = {"domain": output / "domain.zip", "google": output / "google-iap-layer.zip",
                  "apple": output / "apple-iap-layer.zip"}
    for name, content in (("domain", domain), ("google", google), ("apple", apple)):
        write_layer(candidates[name], content)
    overlap_count, native_modules = verify(candidates["domain"], candidates["google"],
                                            other_layers=(candidates["apple"], country_baseline))

    # The existing deploy preflight can compare every candidate domain module.
    source_root = output / "domain-source"
    source_root.mkdir()
    for name, data in domain.items():
        if name.startswith("python/") and name.endswith(".py"):
            path = source_root / name.removeprefix("python/")
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
    manifest = {
        "baselineSha256": expected_hashes,
        "candidateSha256": {name: digest(path.read_bytes()) for name, path in candidates.items()},
        "gameTemplateSha256": digest(TEMPLATE.read_bytes()),
        "overlaidSources": {name: {"deployed": original_hashes[name], "candidate": digest(data)}
                            for name, data in sorted(replacements.items())},
        "verifiedDomainGoogleOverlaps": overlap_count,
        "verifiedNativeModules": native_modules,
    }
    (output / "manifest.json").write_text(json.dumps(manifest, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    return manifest


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for layer in ("domain", "google", "apple", "country"):
        parser.add_argument("--" + layer + "-baseline", type=Path, required=True)
        parser.add_argument("--" + layer + "-sha256", required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    result = package(domain_baseline=args.domain_baseline, google_baseline=args.google_baseline,
                     apple_baseline=args.apple_baseline, country_baseline=args.country_baseline,
                     expected_hashes={name: getattr(args, name + "_sha256")
                                      for name in ("domain", "google", "apple", "country")},
                     output=args.output)
    print(json.dumps(result, indent=2, sort_keys=True))
