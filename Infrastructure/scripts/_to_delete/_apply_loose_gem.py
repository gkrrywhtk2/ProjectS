import sys
path = sys.argv[1]
s = open(path, encoding="utf-8").read()

def replace_once(old, new):
    global s
    assert s.count(old) == 1, (s.count(old), old[:80])
    s = s.replace(old, new)

# E1: overlay becomes a purchase-ledger projection; gem stays client-owned.
replace_once('''              gem, version = gem_wallet.get("gem"), gem_wallet.get("version")
              for value, lower, upper in ((gem, -MAX_RESOURCE_COUNT, MAX_RESOURCE_COUNT),
                                          (version, 1, 2_147_483_647)):
                  if (isinstance(value, bool) or not isinstance(value, (int, Decimal))
                          or (isinstance(value, Decimal) and not value.is_finite())
                          or value != int(value) or value < lower or value > upper):
                      raise CommandError("LIVE_GEM_WALLET_INVALID", 500)
              # Keep ordinary wallet version/gold separate. Never mutate the
              # saved snapshot when overlaying the authoritative gem balance.
              return {**wallet, "gem": int(gem), "gemVersion": int(version)}''',
'''              gem, version = gem_wallet.get("gem"), gem_wallet.get("version")
              for value, lower, upper in ((gem, -MAX_RESOURCE_COUNT, MAX_RESOURCE_COUNT),
                                          (version, 1, 2_147_483_647)):
                  if (isinstance(value, bool) or not isinstance(value, (int, Decimal))
                          or (isinstance(value, Decimal) and not value.is_finite())
                          or value != int(value) or value < lower or value > upper):
                      raise CommandError("LIVE_GEM_WALLET_INVALID", 500)
              # Gems are client-owned like gold. This row is only the server's
              # purchase/refund ledger (net purchased gems). The client adds
              # the part of it that its saved balance does not include yet.
              legacy = TABLE.get_item(Key=wallet_key(player_id), ConsistentRead=True).get("Item") or {}
              applied = int(legacy.get("purchasedGemApplied", 0))
              return {**wallet, "purchasedGem": int(gem), "purchasedGemVersion": int(version),
                      "purchasedGemApplied": applied}''')

# E2: places that read the old overlay fields.
replace_once('''                              if (gem != snapshot["wallet"].get("gem") or gem_version != snapshot["wallet"].get("gemVersion")):''',
'''                              if (gem != snapshot["wallet"].get("purchasedGem")
                                      or gem_version != snapshot["wallet"].get("purchasedGemVersion")):''')
replace_once('''result["liveGemVersion"] = result["economySnapshot"]["wallet"]["gemVersion"]''',
             '''result["liveGemVersion"] = result["economySnapshot"]["wallet"]["purchasedGemVersion"]''')

# E3: save-all in live keeps the client gem value and syncs the ledger ack.
replace_once('''              if _live_gem_mode:
                  # The old wallet row is retained for ordinary gold storage.
                  # Never persist a client-provided gem balance in it or the
                  # saved snapshot; the separate live gem wallet is untouched.
                  snapshot["wallet"]["gem"] = 0
''', '''              purchased_ack = None
              if _live_gem_mode:
                  # Gems are client-owned like gold. The client reports which
                  # purchase-ledger total its saved gem balance already includes.
                  purchased_ack = payload.get("purchasedGemApplied")
                  if isinstance(purchased_ack, bool) or not isinstance(purchased_ack, int):
                      raise CommandError("PURCHASED_GEM_ACK_REQUIRED", 422)
''')
replace_once('''              current_runes = get_rune_state(player_id)
              now = int(time.time())

              refund_adjustment = 0''', '''              current_runes = get_rune_state(player_id)
              now = int(time.time())
              ledger_item = None
              if _live_gem_mode:
                  ledger_item = TABLE.get_item(Key=live_gem_wallet_key(player_id), ConsistentRead=True).get("Item")
                  if not isinstance(ledger_item, dict) or current_wallet is None:
                      raise CommandError("LIVE_GEM_WALLET_INVALID", 500)
                  applied_now = int(current_wallet.get("purchasedGemApplied", 0))
                  # Only "no change" or "everything in the ledger" is valid;
                  # a client can neither skip nor invent a partial delivery.
                  if purchased_ack not in (applied_now, int(ledger_item["gem"])):
                      raise CommandError("PURCHASED_GEM_CONFLICT", 409, {
                          "purchasedGem": int(ledger_item["gem"]), "purchasedGemApplied": applied_now})

              refund_adjustment = 0''')
replace_once('''                  {"gold": snapshot["wallet"]["gold"], "gem": snapshot["wallet"]["gem"]},
                  LEGACY_WALLET_MIGRATION_VERSION,''', '''                  {"gold": snapshot["wallet"]["gold"], "gem": snapshot["wallet"]["gem"],
                   **({"purchasedGemApplied": purchased_ack} if _live_gem_mode else {})},
                  LEGACY_WALLET_MIGRATION_VERSION,''')
replace_once('''              transaction_items.extend(refund_rebase_guards)
              if trigger == "StageEnded":''', '''              transaction_items.extend(refund_rebase_guards)
              if _live_gem_mode:
                  # A purchase or refund that commits meanwhile cancels this save;
                  # the client retries and reconciles from the new ledger total.
                  transaction_items.append({"ConditionCheck": {
                      "TableName": TABLE.name, "Key": serialize_map(live_gem_wallet_key(player_id)),
                      "ConditionExpression": "attribute_exists(pk) AND #g = :g AND #v = :v",
                      "ExpressionAttributeNames": {"#g": "gem", "#v": "version"},
                      "ExpressionAttributeValues": serialize_map({
                          ":g": int(ledger_item["gem"]), ":v": int(ledger_item["version"])})}})
              if trigger == "StageEnded":''')

# E4: every live request may save; the old Google-test-only switch is gone.
replace_once('''                          _live_gem_mode=bool(multi_test and google_account))''',
             '''                          _live_gem_mode=EXPECTED_CLIENT_ENVIRONMENT == "live")''')
open(path, "w", encoding="utf-8").write(s)
print("patched")
