#!/usr/bin/env python3
"""Verify the approved dev IAP grant catalog against Unity merchandising data."""
import argparse
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Infrastructure/apple-iap/dev-products.json"
OUTPUT = ROOT / "Infrastructure/boss-season-domain/python/project_s_dev_iap_catalog.py"
PRODUCTS = ROOT / "Assets/Data/Shop/CurrencyProducts"


def generated():
    source = json.loads(SOURCE.read_text(encoding="utf-8"))
    if source.get("schemaVersion") != 1 or source.get("environment") != "dev" or not isinstance(source.get("products"), dict):
        raise ValueError("Invalid approved dev IAP catalog.")
    eligible = {}
    for path in PRODUCTS.glob("*.asset"):
        text = path.read_text(encoding="utf-8")
        def field(name):
            match = re.search(r"^  " + re.escape(name) + r":[ \t]*(.*?)[ \t]*$", text, flags=re.MULTILINE)
            if not match:
                raise ValueError(f"{path.name} is missing {name}")
            return match.group(1)
        if field("isEnabled") != "1" or field("payment") != "0" or field("rewardCurrency") != "0":
            continue
        product_id = field("appleProductId") or field("storeProductId")
        quantity = int(field("baseAmount")) + int(field("bonusAmount"))
        if not product_id or product_id in eligible or not 1 <= quantity <= 1_000_000:
            raise ValueError("Invalid or duplicate Unity Apple product: " + product_id)
        eligible[product_id] = quantity
    for product_id, quantity in source["products"].items():
        if not isinstance(product_id, str) or type(quantity) is not int or eligible.get(product_id) != quantity:
            raise ValueError("Approved IAP grant differs from the Unity product: " + str(product_id))
    return ('"""Generated from the reviewed dev IAP catalog; never grant from client input."""\n\n'
            'DEV_APPLE_IAP_PRODUCTS = ' + repr(dict(sorted(source["products"].items()))) + '\n')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    text = generated()
    if args.check:
        if not OUTPUT.exists() or OUTPUT.read_text(encoding="utf-8") != text:
            raise SystemExit("Dev IAP grant catalog is stale: run Infrastructure/scripts/sync_dev_iap_catalog.py")
    else:
        OUTPUT.write_text(text, encoding="utf-8")
    print("Approved dev Apple grants match the Unity product data.")


if __name__ == "__main__":
    main()
