#!/usr/bin/env python3
"""Send one of every current mail reward to one existing dev player.

Usage:
  python3 Infrastructure/scripts/send_dev_mail_catalog.py PLAYER_ID
  python3 Infrastructure/scripts/send_dev_mail_catalog.py PLAYER_ID --send

The first command previews the current server catalog. --send saves stable
request IDs in Library/MailTestBatches so a failed run can be retried safely.
"""

import argparse
import json
import re
import subprocess
import tempfile
import time
import uuid
from pathlib import Path


EXPECTED_ACCOUNT = "820697997074"
FUNCTION_NAME = "project-s-dev-admin-api"
ACTOR_SUB = "00000000-0000-4000-8000-00000000da7b"
MANIFEST_DIRECTORY = Path(__file__).resolve().parents[2] / "Library/MailTestBatches"


def aws(profile, region, *arguments):
    result = subprocess.run(
        ["aws", "--profile", profile, "--region", region, *arguments],
        check=True, capture_output=True, text=True, timeout=60,
    )
    return result.stdout


def invoke(profile, region, method, path, body=None):
    event = {
        "rawPath": path,
        "requestContext": {"http": {"method": method}, "authorizer": {"jwt": {
            "claims": {"sub": ACTOR_SUB, "email": "dev-mail-catalog@example.invalid",
                       "cognito:groups": "[admin]"}
        }}},
        "body": json.dumps(body, ensure_ascii=False) if body is not None else None,
    }
    with tempfile.TemporaryDirectory(prefix="project-s-mail-catalog-") as directory:
        event_file = Path(directory) / "event.json"
        response_file = Path(directory) / "response.json"
        event_file.write_text(json.dumps(event, ensure_ascii=False), encoding="utf-8")
        metadata = json.loads(aws(
            profile, region, "lambda", "invoke", "--function-name", FUNCTION_NAME,
            "--cli-binary-format", "raw-in-base64-out",
            "--payload", f"fileb://{event_file}", str(response_file),
        ))
        response = json.loads(response_file.read_text(encoding="utf-8"))
    if metadata.get("FunctionError") or not 200 <= response.get("statusCode", 0) < 300:
        raise RuntimeError(f"{method} {path}: {response.get('statusCode')} {response.get('body')}")
    return json.loads(response["body"])


def make_request(player_id, item_id, expires_at):
    return {
        "requestId": str(uuid.uuid4()),
        "scope": "PLAYER",
        "playerId": player_id,
        "itemId": item_id,
        "quantity": 1,
        "title": {
            "ko": f"아이템 테스트: {item_id}",
            "en": f"Item test: {item_id}",
            "ja": f"アイテムテスト: {item_id}",
        },
        "body": {
            "ko": f"개발 환경에서 {item_id} 보상 수령을 확인하는 우편입니다.",
            "en": f"Development mail to verify claiming {item_id}.",
            "ja": f"開発環境で{item_id}の受取を確認するためのメールです。",
        },
        "expiresAt": expires_at,
        "reason": f"Development mailbox catalog verification for player {player_id}",
    }


def load_or_create_manifest(path, player_id, item_ids):
    if path.exists():
        manifest = json.loads(path.read_text(encoding="utf-8"))
        requests = manifest.get("requests", [])
        if (manifest.get("playerId") != player_id
                or len(requests) != len(item_ids)
                or {item["itemId"] for item in requests} != set(item_ids)
                or any(item.get("scope") != "PLAYER" or item.get("playerId") != player_id
                       or item.get("quantity") != 1 for item in requests)):
            raise RuntimeError("Saved batch no longer matches the catalog. Choose another --batch name.")
        if any(item["expiresAt"] <= time.time() + 60 for item in requests):
            raise RuntimeError("Saved batch expired. Choose another --batch name.")
        return requests

    expires_at = int(time.time()) + 7 * 86400
    requests = [make_request(player_id, item_id, expires_at) for item_id in item_ids]
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(
            mode="w", encoding="utf-8", prefix="mail-batch-", suffix=".json",
            dir=path.parent, delete=False) as output:
        json.dump({"playerId": player_id, "requests": requests}, output,
                  ensure_ascii=False, indent=2)
        temporary_path = Path(output.name)
    temporary_path.replace(path)
    return requests


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player_id", help="Development Player ID shown as UID in the game profile")
    parser.add_argument("--send", action="store_true", help="Send one mail per supported item")
    parser.add_argument("--batch", default="catalog-once", help="Retry label; use a new name for another batch")
    parser.add_argument("--profile", default="easy-calendar-dev")
    parser.add_argument("--region", default="ap-northeast-2")
    args = parser.parse_args()
    try:
        player_id = str(uuid.UUID(args.player_id))
    except ValueError as error:
        parser.error(f"Player ID must be a UUID: {error}")
    if not re.fullmatch(r"[a-zA-Z0-9_-]{1,32}", args.batch):
        parser.error("--batch must contain 1–32 letters, digits, underscores, or hyphens")

    account = aws(args.profile, args.region, "sts", "get-caller-identity",
                  "--query", "Account", "--output", "text").strip()
    if account != EXPECTED_ACCOUNT:
        raise RuntimeError(f"Refusing to use AWS account {account}; expected dev account {EXPECTED_ACCOUNT}.")
    catalog = invoke(args.profile, args.region, "GET", "/v1/mails/catalog")
    item_ids = [item["itemId"] for item in catalog["items"]]
    if not item_ids or len(item_ids) > 100 or len(item_ids) != len(set(item_ids)):
        raise RuntimeError("The dev mail catalog is empty, duplicated, or exceeds the 100-mail list limit.")
    item_ids.sort(key=lambda item_id: (item_id != "energe", item_id))
    print(f"Dev player: {player_id}; supported mail items: {len(item_ids)}")
    print(" ".join(item_ids))
    if not args.send:
        print("Preview only. Add --send to create the targeted test mail.")
        return

    manifest_path = MANIFEST_DIRECTORY / f"{player_id}-{args.batch}.json"
    requests = load_or_create_manifest(manifest_path, player_id, item_ids)
    print(f"Retry manifest: {manifest_path}")
    for index, request in enumerate(requests, start=1):
        result = invoke(args.profile, args.region, "POST", "/v1/mails", request)
        mail = result["mail"]
        if mail["playerId"] != player_id or mail["itemId"] != request["itemId"]:
            raise RuntimeError(f"Unexpected send result for {request['itemId']}: {mail}")
        print(f"[{index}/{len(requests)}] {request['itemId']}: {mail['mailId']}"
              f"{' (replayed)' if result.get('replayed') else ''}", flush=True)
    print("Done. Reopen the mailbox, then use Claim all. Spend at least one energy first if energy is full.")


if __name__ == "__main__":
    main()
