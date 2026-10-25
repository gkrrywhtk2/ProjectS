#!/usr/bin/env python3
"""Import unmodified FlagCDN PNGs as Unity sprites; no runtime HTTP dependency."""
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
from pathlib import Path
import subprocess
import tempfile
import uuid

ROOT = Path(__file__).resolve().parents[2]
DESTINATION = ROOT / "Assets/Resources/CountryFlags"


def download(url, destination):
    subprocess.run(["curl", "--fail", "--silent", "--show-error", "--location", "--retry", "2",
                    "--max-time", "30", url, "--output", str(destination)], check=True)


def import_flag(code):
    path = DESTINATION / (code.upper() + ".png")
    if not path.exists():
        download("https://flagcdn.com/w80/" + code + ".png", path)
    if not path.read_bytes().startswith(b"\x89PNG\r\n\x1a\n"):
        raise ValueError("Invalid PNG: " + str(path))
    guid = uuid.uuid5(uuid.NAMESPACE_URL, "project-s:country-flag:" + code).hex
    path.with_suffix(".png.meta").write_text(f"""fileFormatVersion: 2
guid: {guid}
TextureImporter:
  serializedVersion: 13
  internalIDToNameTable: []
  externalObjects: {{}}
  mipmaps:
    enableMipMap: 0
    sRGBTexture: 1
  isReadable: 0
  maxTextureSize: 128
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 1
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  spriteMode: 1
  spriteMeshType: 1
  spritePixelsToUnits: 100
  spritePivot: {{x: 0.5, y: 0.5}}
  alphaIsTransparency: 1
  textureType: 8
  textureShape: 1
  platformSettings:
  - serializedVersion: 4
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 128
    textureFormat: -1
    textureCompression: 0
    overridden: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    spriteID: {guid}
    internalID: 0
    nameFileIdTable: {{}}
  userData:
  assetBundleName:
  assetBundleVariant:
""")
    return code.upper(), hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    DESTINATION.mkdir(exist_ok=True)
    folder_guid = uuid.uuid5(uuid.NAMESPACE_URL, "project-s:country-flags").hex
    DESTINATION.with_suffix(".meta").write_text(
        f"fileFormatVersion: 2\nguid: {folder_guid}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n")
    with tempfile.TemporaryDirectory() as temporary:
        codes_path = Path(temporary) / "codes.json"
        download("https://flagcdn.com/en/codes.json", codes_path)
        codes = sorted(code for code in json.loads(codes_path.read_text())
                       if len(code) == 2 and code not in {"eu", "un"})
    with ThreadPoolExecutor(max_workers=6) as pool:
        hashes = dict(pool.map(import_flag, codes))
    manifest = {"source": "https://flagpedia.net/download/api", "width": 80,
                "format": "PNG", "modified": False, "sha256": hashes}
    (ROOT / "Infrastructure/country-lookup/flags.json").write_text(json.dumps(manifest, indent=2) + "\n")
    print(f"Imported {len(hashes)} country flags ({sum(p.stat().st_size for p in DESTINATION.glob('*.png'))} bytes).")


if __name__ == "__main__":
    main()
