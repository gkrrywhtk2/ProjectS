#!/usr/bin/env python3
"""Read-only HTTP smoke checks for an already deployed admin portal and API.

Only GET and CORS OPTIONS requests are made. This does not authenticate, invoke
Lambda, write player data, or deploy AWS resources.
"""

import argparse
import hashlib
from html.parser import HTMLParser
import json
from pathlib import Path
import sys
from urllib.error import HTTPError, URLError
from urllib.parse import urljoin, urlsplit
from urllib.request import Request, urlopen


class PageAssets(HTMLParser):
    def __init__(self):
        super().__init__()
        self.paths = []

    def handle_starttag(self, tag, attributes):
        values = dict(attributes)
        if tag == "script" and values.get("src"):
            self.paths.append(values["src"])
        if tag == "link" and values.get("rel") == "stylesheet" and values.get("href"):
            self.paths.append(values["href"])


def fetch(url, method="GET", headers=None):
    request = Request(url, method=method, headers=headers or {})
    try:
        with urlopen(request, timeout=30) as response:
            return response.status, response.headers, response.read()
    except HTTPError as error:
        return error.code, error.headers, error.read()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def origin(url):
    parsed = urlsplit(url)
    return f"{parsed.scheme}://{parsed.netloc}"


def check_deployment(portal_url, api_url=None, build_dir=None, expected_portal_mode=None):
    portal = portal_url.rstrip("/")
    portal_origin = origin(portal)
    require(urlsplit(portal).scheme == "https", "Portal URL must use HTTPS.")
    require(urlsplit(portal).path in ("", "/"), "Portal URL must be its origin without a path.")
    checks = []
    status, headers, login_html = fetch(portal + "/login")
    require(status == 200 and "text/html" in headers.get("Content-Type", ""), "Login HTML is unavailable.")
    require("no-store" in headers.get("Cache-Control", ""), "Login HTML must use no-store caching.")
    checks.append("login HTML: 200, no-store")

    status, headers, raw_config = fetch(portal + "/runtime-config.json")
    require(status == 200 and "application/json" in headers.get("Content-Type", ""), "Runtime config is unavailable.")
    require("no-store" in headers.get("Cache-Control", ""), "Runtime config must use no-store caching.")
    config = json.loads(raw_config)
    for field in ("apiBaseUrl", "cognitoDomain", "clientId", "userPoolId", "region", "redirectUri", "logoutUri"):
        require(isinstance(config.get(field), str) and config[field], f"Runtime config is missing {field}.")
    configured_api = config["apiBaseUrl"].rstrip("/")
    require(urlsplit(configured_api).scheme == "https", "Configured API must use HTTPS.")
    if api_url:
        require(configured_api == api_url.rstrip("/"), "Runtime config points to a different API.")
    require(config["redirectUri"] == portal + "/auth/callback", "OAuth callback does not match this portal.")
    require(config["logoutUri"] == portal + "/login", "OAuth logout URI does not match this portal.")
    mode = config.get("portalMode", "shared")
    require(mode in ("shared", "dev-only"), "Unknown portalMode.")
    if expected_portal_mode:
        require(mode == expected_portal_mode, "Deployed portalMode does not match the expected mode.")
    checks.append(f"runtime config: API/callback/logout match, {mode}, no-store")

    status, headers, deep_html = fetch(portal + "/dev/users/00000000-0000-4000-8000-000000000000")
    require(status == 200 and "text/html" in headers.get("Content-Type", ""), "SPA deep link is unavailable.")
    require(deep_html == login_html, "SPA deep link does not serve the same application HTML.")
    checks.append("SPA deep link: application HTML")

    assets = PageAssets()
    assets.feed(login_html.decode("utf-8"))
    require(any(path.endswith(".js") for path in assets.paths), "Application HTML has no JavaScript asset.")
    if build_dir:
        local_assets = PageAssets()
        local_assets.feed((build_dir / "index.html").read_text(encoding="utf-8"))
        require(set(assets.paths) == set(local_assets.paths), "Deployed asset names differ from the local build.")
    for asset in assets.paths:
        asset_url = urljoin(portal + "/", asset)
        require(origin(asset_url) == portal_origin, "Unexpected cross-origin application asset.")
        status, headers, data = fetch(asset_url)
        require(status == 200 and data, f"Application asset is unavailable: {asset}")
        content_type = headers.get("Content-Type", "")
        require("text/html" not in content_type, f"Application asset served the SPA fallback: {asset}")
        if asset.endswith(".js"):
            require("javascript" in content_type, f"JavaScript asset has the wrong content type: {asset}")
        if asset.endswith(".css"):
            require("text/css" in content_type, f"CSS asset has the wrong content type: {asset}")
        require("immutable" in headers.get("Cache-Control", ""), f"Hashed asset is missing immutable caching: {asset}")
        if build_dir:
            relative = urlsplit(asset_url).path.lstrip("/")
            local_path = (build_dir / relative).resolve()
            require(build_dir.resolve() in local_path.parents, "Asset path escapes the build directory.")
            require(hashlib.sha256(data).digest() == hashlib.sha256(local_path.read_bytes()).digest(),
                    f"Deployed asset differs from local build bytes: {asset}")
    checks.append(f"{len(assets.paths)} JS/CSS assets: 200, immutable" + (", match local SHA-256" if build_dir else ""))

    # No token or player identifier is required. A 401 proves that the deployed
    # gateway rejects unauthenticated reads; it does not prove Lambda wiring.
    status, _, _ = fetch(configured_api + "/v1/users?limit=1", headers={"Origin": portal_origin})
    require(status == 401, f"Unauthenticated API read must return 401, got {status}.")
    checks.append("API without JWT: 401")
    route = configured_api + "/v1/users/00000000-0000-4000-8000-000000000000/data/wallet"
    status, headers, _ = fetch(route, method="OPTIONS", headers={
        "Origin": portal_origin,
        "Access-Control-Request-Method": "PUT",
        "Access-Control-Request-Headers": "authorization,content-type",
    })
    require(status == 204, f"Player data CORS preflight must return 204, got {status}.")
    require(headers.get("Access-Control-Allow-Origin") == portal_origin, "CORS does not allow this exact portal origin.")
    methods = {item.strip().upper() for item in headers.get("Access-Control-Allow-Methods", "").split(",")}
    allowed_headers = {item.strip().lower() for item in headers.get("Access-Control-Allow-Headers", "").split(",")}
    require("PUT" in methods, "CORS does not allow PUT.")
    require({"authorization", "content-type"} <= allowed_headers, "CORS is missing required request headers.")
    checks.append("player data CORS: exact origin, PUT, Authorization/Content-Type")
    return {"portalUrl": portal, "apiUrl": configured_api, "checks": checks,
            "limitation": "No authenticated read or write was performed; Lambda route behavior requires a separate authorized check."}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--portal-url", required=True)
    parser.add_argument("--api-url", help="Expected API URL; defaults to the deployed runtime config.")
    parser.add_argument("--build-dir", type=Path, help="Also compare deployed JS/CSS names and bytes with this local build.")
    parser.add_argument("--expected-portal-mode", choices=("shared", "dev-only"))
    arguments = parser.parse_args()
    try:
        result = check_deployment(arguments.portal_url, arguments.api_url, arguments.build_dir,
                                  arguments.expected_portal_mode)
    except (ValueError, OSError, URLError) as error:
        print(f"Admin deployment check failed: {error}", file=sys.stderr)
        return 1
    print(json.dumps(result, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
