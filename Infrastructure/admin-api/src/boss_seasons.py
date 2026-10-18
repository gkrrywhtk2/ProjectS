"""HTTP adapter for the shared boss-season domain."""
from project_s_boss.domain import public
from validation import json_body, parse_limit, validate_player_id


def route(seasons, method, path, query, event, actor):
    root = "/v1/boss-seasons"
    if path == root and method == "GET":
        return seasons.list(parse_limit(query), query.get("cursor"))
    suffix = path[len(root):].strip("/").split("/")
    if suffix == ["current"] and method == "GET":
        return seasons.current()
    if suffix == ["catalog"] and method == "GET":
        return seasons.catalog(parse_limit(query, default=50, maximum=50), query.get("cursor"))
    if suffix == ["automation"] and method == "PATCH":
        return seasons.mutate(None, "automation", json_body(event), actor)
    season_id = suffix[0]
    if len(suffix) == 1 and method == "GET":
        return {"season": public(seasons.season(season_id)), "serverNow": seasons.now()}
    if len(suffix) == 2:
        if method == "PATCH" and suffix[1] in {"schedule", "configuration"}:
            return seasons.mutate(season_id, suffix[1], json_body(event), actor)
        if method == "GET" and suffix[1] == "settlement":
            return {"settlement": seasons.settlement(season_id), "serverNow": seasons.now()}
        if method == "GET" and suffix[1] == "awards":
            return seasons.awards(season_id, parse_limit(query), query.get("cursor"))
    if len(suffix) == 3:
        if method == "POST" and suffix[1:] == ["settlement", "retry"]:
            return seasons.mutate(season_id, "retry", json_body(event), actor)
        if method == "GET" and suffix[1] == "awards":
            return {"award": seasons.award(season_id, validate_player_id(suffix[2]))}
    return None
