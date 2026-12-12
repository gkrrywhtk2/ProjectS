#!/usr/bin/env python3
"""Fail closed on mismatched overlapping live Lambda layers or non-ARM64 native code."""
import argparse
from contextlib import ExitStack
from pathlib import Path
import struct
from zipfile import ZipFile


def entries(archive, *, python_only=True):
    names = [info.filename for info in archive.infolist() if not info.is_dir()]
    if (len(names) != len(set(names)) or any(n.startswith("/") or "\\" in n or ".." in Path(n).parts
            or (python_only and not n.startswith("python/")) for n in names)):
        raise ValueError("Layer has duplicate or unsafe archive paths")
    return set(names)


def verify(domain_path, google_path, domain_source=None, other_layers=()):
    with ZipFile(domain_path) as domain, ZipFile(google_path) as google:
        domain_names, google_names = entries(domain), entries(google)
        if domain_source is not None:
            for source in domain_source.rglob("*.py"):
                name = "python/" + source.relative_to(domain_source).as_posix()
                if name not in domain_names or domain.read(name) != source.read_bytes():
                    raise ValueError("Deployed domain layer is stale or missing source: " + name)
        required = {"python/" + name for name in (
            "project_s_google_iap.py", "project_s_google_live_limits.py", "project_s_google_live_iap.py", "project_s_google_no_ads.py", "project_s_google_live_session.py",
            "project_s_google_live_consume.py", "project_s_google_live_consume_worker.py",
            "project_s_google_live_void_worker.py", "project_s_google_dev_mixed_voids.py",
            "project_s_google_dev_parity_consume_worker.py")}
        if not required.issubset(google_names):
            raise ValueError("Google layer is missing required modules")
        overlaps = domain_names & google_names
        different = sorted(name for name in overlaps if domain.read(name) != google.read(name))
        if different:
            raise ValueError("Conflicting layer files: " + ", ".join(different[:20]))
        with ExitStack() as stack:
            checked_layers = [(domain, domain_names), (google, google_names)]
            for other_path in other_layers:
                other = stack.enter_context(ZipFile(other_path))
                other_names = entries(other, python_only=False)
                for primary, primary_names in checked_layers:
                    conflicts = sorted(name for name in other_names & primary_names
                                       if other.read(name) != primary.read(name))
                    if conflicts:
                        raise ValueError("Conflicting layer files: " + ", ".join(conflicts[:20]))
                checked_layers.append((other, other_names))
            for layer, names in checked_layers:
                for name in sorted(n for n in names if n.endswith(".so")):
                    code = layer.read(name)
                    if (len(code) < 20 or code[:6] != b"\x7fELF\x02\x01"
                            or struct.unpack_from("<H", code, 18)[0] != 183
                            or not ("cpython-312-aarch64" in name or ".abi3.so" in name)):
                        raise ValueError("Non-Linux ARM64/Python 3.12 compatible native module: " + name)
        native = sorted(name for name in google_names if name.endswith(".so"))
        if not native:
            raise ValueError("Expected ARM64 native dependencies are missing")
    return len(overlaps), native


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("domain_layer", type=Path)
    parser.add_argument("google_layer", type=Path)
    parser.add_argument("--domain-source", type=Path)
    parser.add_argument("--other-layer", type=Path, action="append", default=[])
    args = parser.parse_args()
    count, natives = verify(args.domain_layer, args.google_layer, args.domain_source, args.other_layer)
    print(f"Verified {count} byte-identical overlapping files and {len(natives)} Linux ARM64 native modules.")
    for native in natives:
        print(native)
