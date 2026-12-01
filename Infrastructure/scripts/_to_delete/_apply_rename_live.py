import sys
path = sys.argv[1]
s = open(path, encoding="utf-8").read()

function_block = '''          LIVE_GEM_COMMANDS = frozenset({"RenameProfileLive"})
          # Commands that spend or grant gems through the legacy wallet row or
          # a development-only path. In live the dedicated gem wallet is the
          # only authority, so these never run there.
          LIVE_BLOCKED_GEM_COMMANDS = frozenset({
              "RenameProfile", "RenameProfileAuthoritative", "PurchaseEnergyAuthoritative",
              "PurchaseHero", "PurchaseHeroTest", "PurchaseEnergyTest", "MigrateLegacyWalletV1"})


          def live_gem_command_error(error):
              if error.code == "INSUFFICIENT_GEMS":
                  return CommandError("INSUFFICIENT_CURRENCY", 409)
              return CommandError(error.code, error.status)


          def rename_profile_live(player_id, state, payload):
              import project_s_live_gem_ledger as live_gem
              if EXPECTED_CLIENT_ENVIRONMENT != "live":
                  raise CommandError("LIVE_COMMAND_UNAVAILABLE", 403)
              command = "RenameProfileLive"
              fields = {"command", "requestId", "displayName", "expectedProfileVersion"}
              if not isinstance(payload, dict) or set(payload) != fields or payload.get("command") != command:
                  raise CommandError("COMMAND_INVALID", 400)
              request_id = request_id_from(payload)
              display_name = profile_display_name_from_payload(payload)
              expected_profile = expected_aggregate_version(payload, "expectedProfileVersion")
              fingerprint = live_gem.request_fingerprint(
                  command=command, displayName=display_name, expectedProfileVersion=expected_profile)

              def response(result):
                  return {"requestId": request_id, "command": command, "replayed": result["replayed"],
                          "gemCost": -int(result["delta"]), "gem": result["gem"],
                          "gemVersion": result["gemVersion"], "displayName": display_name,
                          "profileVersion": expected_profile + 1}

              try:
                  replay = live_gem.replay_live_gem_change(TABLE, player_id, request_id, fingerprint)
                  if replay is not None:
                      return response(replay)
                  state = get_state(player_id)
                  profile = (state or {}).get("profile")
                  if (not state or state.get("storageMode") == AUTHORITATIVE_PREVIEW_STORAGE_MODE
                          or not isinstance(profile, dict)
                          or int(state.get("version", -1)) != expected_profile):
                      raise CommandError("STATE_REVISION_CONFLICT", 409)
                  if profile.get("displayName") == display_name:
                      raise CommandError("DISPLAY_NAME_UNCHANGED", 409)
                  cost = profile_rename_gem_cost()
                  now = int(time.time())
                  next_profile = {**profile, "displayName": display_name}
                  # The profile change commits with the charge or not at all.
                  effect = [{"Update": {
                      "TableName": TABLE.name, "Key": serialize_map(state_key(player_id)),
                      "UpdateExpression": "SET #p = :p, #v = :next, #u = :now",
                      "ConditionExpression": ("attribute_exists(pk) AND #v = :expected AND #p = :old "
                                              "AND (attribute_not_exists(#mode) OR #mode <> :preview)"),
                      "ExpressionAttributeNames": {"#p": "profile", "#v": "version", "#u": "updatedAt",
                                                   "#mode": "storageMode"},
                      "ExpressionAttributeValues": serialize_map({
                          ":p": next_profile, ":next": expected_profile + 1, ":now": now,
                          ":expected": expected_profile, ":old": profile,
                          ":preview": AUTHORITATIVE_PREVIEW_STORAGE_MODE})}}]
                  result = live_gem.apply_live_gem_change(
                      TABLE, DYNAMODB, player_id=player_id, request_id=request_id, reason="rename",
                      delta=-cost, fingerprint=fingerprint, now=now, effect_actions=effect,
                      lifecycle_guards=False)
              except live_gem.LiveGemLedgerError as error:
                  raise live_gem_command_error(error) from error
              return response(result)


'''
anchor = "          def commit_final_test_purchase_rejection("
assert s.count(anchor) == 1
s = s.replace(anchor, function_block + anchor)

route_anchor = '''                  if resource == "/commands" and method == "POST":
                      if state.get("storageMode") == AUTHORITATIVE_PREVIEW_STORAGE_MODE:
                          if isinstance(payload, dict) and payload.get("command") == "PurchaseEnergyAuthoritative":'''
assert s.count(route_anchor) == 1
route_new = '''                  if resource == "/commands" and method == "POST":
                      if isinstance(payload, dict) and payload.get("command") == "RenameProfileLive":
                          command_result = rename_profile_live(player_id, state, payload)
                          upsert_user_directory(player_id)
                          return finish(200, command_result, bool(command_result.get("replayed", False)))
                      if (EXPECTED_CLIENT_ENVIRONMENT == "live" and isinstance(payload, dict)
                              and payload.get("command") in LIVE_BLOCKED_GEM_COMMANDS):
                          raise CommandError("LIVE_COMMAND_UNAVAILABLE", 403)
                      if state.get("storageMode") == AUTHORITATIVE_PREVIEW_STORAGE_MODE:
                          if isinstance(payload, dict) and payload.get("command") == "PurchaseEnergyAuthoritative":'''
s = s.replace(route_anchor, route_new)
open(path, "w", encoding="utf-8").write(s)
print("patched")
