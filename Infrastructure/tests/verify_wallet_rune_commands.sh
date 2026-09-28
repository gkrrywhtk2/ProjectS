#!/usr/bin/env bash
# Verifies the deployed dev API through one newly-created Cognito guest identity.
# It intentionally leaves the remote test record in DynamoDB for auditability.

set -euo pipefail

task_profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_stack_name="${PROJECT_S_STACK_NAME:-project-s-dev-guest-crud}"
task_identity_pool_id="${PROJECT_S_IDENTITY_POOL_ID:-}"
task_api_url="${PROJECT_S_API_URL:-}"
task_initial_platform="${PROJECT_S_TEST_CLIENT_PLATFORM:-macOS}"
task_client_version="${PROJECT_S_TEST_CLIENT_VERSION:-1.0.0}"
task_client_build="${PROJECT_S_TEST_CLIENT_BUILD:-1}"
task_client_environment="${PROJECT_S_TEST_CLIENT_ENVIRONMENT:-dev}"
task_script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_project_root="$(cd "$task_script_dir/../.." && pwd)"
task_content_export_file="${PROJECT_S_CONTENT_EXPORT_PATH:-$task_project_root/Docs/BackendContent/content.v1.json}"
task_tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/project-s-wallet-rune-test.XXXXXX")"

task_cleanup() {
    rm -rf -- "$task_tmp_dir"
}
trap task_cleanup EXIT

task_fail() {
    printf 'FAIL: %s\n' "$1" >&2
    exit 1
}

task_require() {
    command -v "$1" >/dev/null 2>&1 || task_fail "Required command is unavailable: $1"
}

task_expect_status() {
    local task_actual="$1"
    local task_expected="$2"
    local task_label="$3"
    if [[ "$task_actual" != "$task_expected" ]]; then
        task_fail "$task_label returned HTTP $task_actual; expected $task_expected"
    fi
    printf 'PASS: %s\n' "$task_label"
}

task_expect_json() {
    local task_file="$1"
    local task_filter="$2"
    local task_label="$3"
    if ! jq -e "$task_filter" "$task_file" >/dev/null; then
        printf 'Response for %s: ' "$task_label" >&2
        jq -c . "$task_file" >&2 || true
        task_fail "$task_label returned an unexpected response"
    fi
    printf 'PASS: %s\n' "$task_label"
}

task_uuid() {
    uuidgen | tr '[:upper:]' '[:lower:]'
}

task_api_request() {
    local task_method="$1"
    local task_path="$2"
    local task_body="$3"
    local task_output_file="$4"
    local task_client_platform="${5:-}"
    local task_status

    if [[ "$task_method" == "GET" && -n "$task_client_platform" ]]; then
        task_status="$(curl \
            --silent --show-error \
            --connect-timeout 10 --max-time 30 \
            --request "$task_method" \
            --aws-sigv4 "aws:amz:${task_region}:execute-api" \
            --user "${task_access_key}:${task_secret_key}" \
            --header "X-Amz-Security-Token: ${task_session_token}" \
            --header 'Accept: application/json' \
            --header "X-ProjectS-Client-Platform: ${task_client_platform}" \
            --header "X-ProjectS-Client-Version: ${task_client_version}" \
            --header "X-ProjectS-Client-Build: ${task_client_build}" \
            --header "X-ProjectS-Environment: ${task_client_environment}" \
            --output "$task_output_file" \
            --write-out '%{http_code}' \
            "${task_api_url}${task_path}")"
    elif [[ "$task_method" == "GET" ]]; then
        task_status="$(curl \
            --silent --show-error \
            --connect-timeout 10 --max-time 30 \
            --request "$task_method" \
            --aws-sigv4 "aws:amz:${task_region}:execute-api" \
            --user "${task_access_key}:${task_secret_key}" \
            --header "X-Amz-Security-Token: ${task_session_token}" \
            --header 'Accept: application/json' \
            --header "X-ProjectS-Client-Platform: ${task_initial_platform}" \
            --header "X-ProjectS-Client-Version: ${task_client_version}" \
            --header "X-ProjectS-Client-Build: ${task_client_build}" \
            --header "X-ProjectS-Environment: ${task_client_environment}" \
            --output "$task_output_file" \
            --write-out '%{http_code}' \
            "${task_api_url}${task_path}")"
    else
        task_status="$(curl \
            --silent --show-error \
            --connect-timeout 10 --max-time 30 \
            --request "$task_method" \
            --aws-sigv4 "aws:amz:${task_region}:execute-api" \
            --user "${task_access_key}:${task_secret_key}" \
            --header "X-Amz-Security-Token: ${task_session_token}" \
            --header 'Accept: application/json' \
            --header 'Content-Type: application/json' \
            --header "X-ProjectS-Client-Platform: ${task_initial_platform}" \
            --header "X-ProjectS-Client-Version: ${task_client_version}" \
            --header "X-ProjectS-Client-Build: ${task_client_build}" \
            --header "X-ProjectS-Environment: ${task_client_environment}" \
            --data "$task_body" \
            --output "$task_output_file" \
            --write-out '%{http_code}' \
            "${task_api_url}${task_path}")"
    fi

    printf '%s' "$task_status"
}

task_require aws
task_require curl
task_require jq
task_require uuidgen
[[ -f "$task_content_export_file" ]] || task_fail "Backend content export is unavailable: $task_content_export_file"

if [[ -z "$task_identity_pool_id" ]]; then
    task_identity_pool_id="$(aws cloudformation describe-stacks \
        --stack-name "$task_stack_name" \
        --region "$task_region" \
        --profile "$task_profile" \
        --query "Stacks[0].Outputs[?OutputKey=='GuestIdentityPoolId'].OutputValue | [0]" \
        --output text)"
fi

if [[ -z "$task_api_url" ]]; then
    task_api_url="$(aws cloudformation describe-stacks \
        --stack-name "$task_stack_name" \
        --region "$task_region" \
        --profile "$task_profile" \
        --query "Stacks[0].Outputs[?OutputKey=='ApiEndpoint'].OutputValue | [0]" \
        --output text)"
fi

[[ -n "$task_identity_pool_id" && "$task_identity_pool_id" != "None" ]] \
    || task_fail 'GuestIdentityPoolId output is unavailable.'
[[ -n "$task_api_url" && "$task_api_url" != "None" ]] \
    || task_fail 'ApiEndpoint output is unavailable.'

task_identity_id="$(aws cognito-identity get-id \
    --identity-pool-id "$task_identity_pool_id" \
    --region "$task_region" \
    --profile "$task_profile" \
    --query IdentityId \
    --output text)"
task_credentials_json="$(aws cognito-identity get-credentials-for-identity \
    --identity-id "$task_identity_id" \
    --region "$task_region" \
    --profile "$task_profile" \
    --output json)"
task_access_key="$(jq -r '.Credentials.AccessKeyId // empty' <<< "$task_credentials_json")"
task_secret_key="$(jq -r '.Credentials.SecretKey // empty' <<< "$task_credentials_json")"
task_session_token="$(jq -r '.Credentials.SessionToken // empty' <<< "$task_credentials_json")"
[[ -n "$task_access_key" && -n "$task_secret_key" && -n "$task_session_token" ]] \
    || task_fail 'Cognito did not return complete guest credentials.'

printf 'Created an isolated Cognito guest identity for this verification.\n'

task_bootstrap_file="$task_tmp_dir/bootstrap.json"
task_status="$(task_api_request GET /bootstrap '' "$task_bootstrap_file" "$task_initial_platform")"
task_expect_status "$task_status" 200 'guest bootstrap'
task_expect_json "$task_bootstrap_file" \
    ".state.version == 1 and (.state.profileMigrationVersion == null) and .state.firstLoginPlatform == \"${task_initial_platform}\" and .state.lastLoginPlatform == \"${task_initial_platform}\" and (.state.firstLoginAt | type == \"number\") and (.state.lastLoginAt | type == \"number\")" \
    'fresh guest has an uninitialized server profile and login platform'
task_player_id="$(jq -r '.state.playerId // empty' "$task_bootstrap_file")"
[[ -n "$task_player_id" ]] || task_fail 'The guest bootstrap response did not contain a player ID.'

task_ios_bootstrap_file="$task_tmp_dir/bootstrap-ios.json"
task_status="$(task_api_request GET /bootstrap '' "$task_ios_bootstrap_file" iOS)"
task_expect_status "$task_status" 200 'iOS login platform update'
task_expect_json "$task_ios_bootstrap_file" \
    ".state.firstLoginPlatform == \"${task_initial_platform}\" and .state.lastLoginPlatform == \"iOS\"" \
    'first platform is retained and last platform records iOS'

task_android_bootstrap_file="$task_tmp_dir/bootstrap-android.json"
task_status="$(task_api_request GET /bootstrap '' "$task_android_bootstrap_file" Android)"
task_expect_status "$task_status" 200 'Android login platform update'
task_expect_json "$task_android_bootstrap_file" \
    ".state.firstLoginPlatform == \"${task_initial_platform}\" and .state.lastLoginPlatform == \"Android\"" \
    'first platform is retained and last platform records Android'

task_profile_request_id="$(task_uuid)"
task_profile_body="$(jq -cn --arg requestId "$task_profile_request_id" '{
    requestId: $requestId,
    expectedVersion: 1,
    profile: {displayName: "Isolation Tester", equippedProfileIconId: ""}
}')"
task_profile_file="$task_tmp_dir/profile-migration.json"
task_status="$(task_api_request POST /profile/migrations/legacy-v1 "$task_profile_body" "$task_profile_file")"
task_expect_status "$task_status" 200 'profile migration'
task_expect_json "$task_profile_file" \
    '.state.version == 2 and .state.profile.displayName == "Isolation Tester" and .state.profileMigrationVersion == "legacy-user-profile-v1"' \
    'profile migration state'

task_wallet_request_id="$(task_uuid)"
task_wallet_body="$(jq -cn --arg requestId "$task_wallet_request_id" '{
    requestId: $requestId,
    command: "MigrateLegacyWalletV1",
    expectedProfileVersion: 0,
    expectedWalletVersion: 0,
    expectedRuneVersion: 0,
    payload: {gold: 2000, gem: 5000}
}')"
task_wallet_file="$task_tmp_dir/wallet-migration.json"
task_status="$(task_api_request POST /commands "$task_wallet_body" "$task_wallet_file")"
task_expect_status "$task_status" 200 'wallet migration'
task_expect_json "$task_wallet_file" \
    '.replayed == false and .includesWallet == true and .wallet.version == 1 and .wallet.gold == 2000 and .wallet.gem == 5000' \
    'wallet migration result'

task_wallet_replay_file="$task_tmp_dir/wallet-migration-replay.json"
task_wallet_retry_body="$(jq -c '. + {clientAttempt: 2}' <<< "$task_wallet_body")"
task_status="$(task_api_request POST /commands "$task_wallet_retry_body" "$task_wallet_replay_file")"
task_expect_status "$task_status" 200 'wallet migration requestId replay'
task_expect_json "$task_wallet_replay_file" \
    '.replayed == true and .wallet.version == 1 and .wallet.gold == 2000 and .wallet.gem == 5000' \
    'wallet migration replay did not duplicate currency'

task_economy_before_hero_file="$task_tmp_dir/economy-before-hero.json"
task_status="$(task_api_request GET /economy '' "$task_economy_before_hero_file")"
task_expect_status "$task_status" 200 'economy content bootstrap'
task_hero_content_version="$(jq -r '.heroContentVersion // .contentVersion // empty' "$task_economy_before_hero_file")"
task_skill_content_version="$(jq -r '.skillContentVersion // empty' "$task_economy_before_hero_file")"
task_stage_content_version="$(jq -r '.stageContentVersion // empty' "$task_economy_before_hero_file")"
task_box_content_version="$(jq -r '.boxContentVersion // empty' "$task_economy_before_hero_file")"
task_box_version="$(jq -r '.box.version // empty' "$task_economy_before_hero_file")"
[[ -n "$task_hero_content_version" ]] || task_fail 'The server did not return a hero contentVersion.'
[[ -n "$task_skill_content_version" ]] || task_fail 'The server did not return a skill contentVersion.'
[[ -n "$task_stage_content_version" ]] || task_fail 'The server did not return a stage contentVersion.'
[[ -n "$task_box_content_version" ]] || task_fail 'The server did not return a box contentVersion.'
[[ "$task_box_version" == "1" ]] || task_fail 'The isolated legacy verification player did not receive BOX_STATE version 1.'

task_hero_migration_request_id="$(task_uuid)"
task_hero_migration_body="$(jq -cn --arg requestId "$task_hero_migration_request_id" --arg contentVersion "$task_hero_content_version" '{
    requestId: $requestId,
    command: "MigrateLegacyHeroProgressV1",
    contentVersion: $contentVersion,
    expectedProfileVersion: 0,
    expectedWalletVersion: 0,
    expectedHeroVersion: 0,
    expectedRuneVersion: 0,
    payload: {
        selectedHeroId: "",
        heroProgress: [
            {heroId: "hero_cozic", isOwned: false, level: 1, exp: 0},
            {heroId: "hero_dunk", isOwned: false, level: 1, exp: 0},
            {heroId: "hero_enerzen", isOwned: false, level: 1, exp: 0},
            {heroId: "hero_firero", isOwned: false, level: 1, exp: 0},
            {heroId: "hero_hook", isOwned: false, level: 1, exp: 0},
            {heroId: "hero_opti", isOwned: false, level: 1, exp: 0},
            {heroId: "hero_shuri", isOwned: true, level: 1, exp: 100},
            {heroId: "hero_soni", isOwned: false, level: 1, exp: 0}
        ]
    }
}')"
task_hero_migration_file="$task_tmp_dir/hero-migration.json"
task_status="$(task_api_request POST /commands "$task_hero_migration_body" "$task_hero_migration_file")"
task_expect_status "$task_status" 200 'hero progress migration'
task_expect_json "$task_hero_migration_file" \
    '.includesHeroes == true and .heroes.version == 1 and .heroes.migrationVersion == "legacy-hero-progress-v1" and .heroes.contentVersion == .heroContentVersion and ([.heroes.heroes[] | select(.heroId == "hero_shuri" and .isOwned == true and .exp == 100)] | length == 1)' \
    'hero progress migration is server-owned and content-versioned'

task_hero_migration_replay_file="$task_tmp_dir/hero-migration-replay.json"
task_status="$(task_api_request POST /commands "$task_hero_migration_body" "$task_hero_migration_replay_file")"
task_expect_status "$task_status" 200 'hero migration requestId replay'
task_expect_json "$task_hero_migration_replay_file" \
    '.replayed == true and .heroes.version == 1' \
    'hero migration replay did not overwrite progress'

task_purchase_hero_request_id="$(task_uuid)"
task_purchase_hero_body="$(jq -cn --arg requestId "$task_purchase_hero_request_id" --arg contentVersion "$task_hero_content_version" '{
    requestId: $requestId,
    command: "PurchaseHero",
    contentVersion: $contentVersion,
    expectedProfileVersion: 0,
    expectedWalletVersion: 1,
    expectedHeroVersion: 1,
    expectedRuneVersion: 0,
    payload: {heroId: "hero_soni"}
}')"
task_purchase_hero_file="$task_tmp_dir/purchase-hero.json"
task_status="$(task_api_request POST /commands "$task_purchase_hero_body" "$task_purchase_hero_file")"
task_expect_status "$task_status" 200 'atomic hero purchase'
task_expect_json "$task_purchase_hero_file" \
    '.wallet.version == 2 and .wallet.gem == 4000 and .heroes.version == 2 and ([.heroes.heroes[] | select(.heroId == "hero_soni" and .isOwned == true)] | length == 1)' \
    'hero purchase debits server wallet once and grants ownership'

task_purchase_hero_replay_file="$task_tmp_dir/purchase-hero-replay.json"
task_status="$(task_api_request POST /commands "$task_purchase_hero_body" "$task_purchase_hero_replay_file")"
task_expect_status "$task_status" 200 'hero purchase requestId replay'
task_expect_json "$task_purchase_hero_replay_file" \
    '.replayed == true and .wallet.version == 2 and .wallet.gem == 4000 and .heroes.version == 2' \
    'hero purchase replay did not debit gems twice'

task_upgrade_hero_request_id="$(task_uuid)"
task_upgrade_hero_body="$(jq -cn --arg requestId "$task_upgrade_hero_request_id" --arg contentVersion "$task_hero_content_version" '{
    requestId: $requestId,
    command: "UpgradeHero",
    contentVersion: $contentVersion,
    expectedProfileVersion: 0,
    expectedWalletVersion: 2,
    expectedHeroVersion: 2,
    expectedRuneVersion: 0,
    payload: {heroId: "hero_shuri"}
}')"
task_upgrade_hero_file="$task_tmp_dir/upgrade-hero.json"
task_status="$(task_api_request POST /commands "$task_upgrade_hero_body" "$task_upgrade_hero_file")"
task_expect_status "$task_status" 200 'atomic hero upgrade'
task_expect_json "$task_upgrade_hero_file" \
    '.wallet.version == 3 and .wallet.gold == 1900 and .heroes.version == 3 and ([.heroes.heroes[] | select(.heroId == "hero_shuri" and .level == 2 and .exp == 0)] | length == 1)' \
    'hero upgrade debits catalog gold and consumes required EXP'

task_select_shuri_body="$(jq -cn --arg requestId "$(task_uuid)" --arg contentVersion "$task_hero_content_version" '{
    requestId: $requestId,
    command: "SelectHero",
    contentVersion: $contentVersion,
    expectedProfileVersion: 0,
    expectedWalletVersion: 0,
    expectedHeroVersion: 3,
    expectedRuneVersion: 0,
    payload: {heroId: "hero_shuri"}
}')"
task_select_soni_body="$(jq -cn --arg requestId "$(task_uuid)" --arg contentVersion "$task_hero_content_version" '{
    requestId: $requestId,
    command: "SelectHero",
    contentVersion: $contentVersion,
    expectedProfileVersion: 0,
    expectedWalletVersion: 0,
    expectedHeroVersion: 3,
    expectedRuneVersion: 0,
    payload: {heroId: "hero_soni"}
}')"
task_select_shuri_file="$task_tmp_dir/select-shuri.json"
task_select_soni_file="$task_tmp_dir/select-soni.json"
task_api_request POST /commands "$task_select_shuri_body" "$task_select_shuri_file" > "$task_tmp_dir/select-shuri.status" &
task_select_shuri_pid=$!
task_api_request POST /commands "$task_select_soni_body" "$task_select_soni_file" > "$task_tmp_dir/select-soni.status" &
task_select_soni_pid=$!
wait "$task_select_shuri_pid"
wait "$task_select_soni_pid"
task_select_shuri_status="$(<"$task_tmp_dir/select-shuri.status")"
task_select_soni_status="$(<"$task_tmp_dir/select-soni.status")"
if [[ "$task_select_shuri_status" == 200 && "$task_select_soni_status" == 409 ]]; then
    task_expect_json "$task_select_soni_file" '.error == "STATE_REVISION_CONFLICT"' 'concurrent hero select loser reports revision conflict'
elif [[ "$task_select_shuri_status" == 409 && "$task_select_soni_status" == 200 ]]; then
    task_expect_json "$task_select_shuri_file" '.error == "STATE_REVISION_CONFLICT"' 'concurrent hero select loser reports revision conflict'
else
    task_fail "Expected exactly one concurrent hero select success and one revision conflict; got $task_select_shuri_status/$task_select_soni_status"
fi
printf 'PASS: concurrent stale hero commands allow exactly one winner\n'

task_begin_request_id="$(task_uuid)"
task_begin_body="$(jq -cn --arg requestId "$task_begin_request_id" '{
    requestId: $requestId,
    command: "BeginLegacyRunesMigrationV1",
    expectedProfileVersion: 0,
    expectedWalletVersion: 0,
    expectedHeroVersion: 0,
    expectedRuneVersion: 0,
    payload: {
        expectedRuneCount: 3,
        sourceFingerprint: "isolated-wallet-rune-hero-verification-v1"
    }
}')"
task_begin_file="$task_tmp_dir/rune-begin.json"
task_status="$(task_api_request POST /commands "$task_begin_body" "$task_begin_file")"
task_expect_status "$task_status" 200 'rune migration begin'
task_expect_json "$task_begin_file" \
    '.runes.version == 1 and .runes.migrationStatus == "UPLOADING" and .runes.expectedCount == 3' \
    'rune migration begin result'
task_migration_id="$(jq -r '.runes.migrationId' "$task_begin_file")"
[[ -n "$task_migration_id" && "$task_migration_id" != "null" ]] || task_fail 'Rune migration ID was not returned.'

task_upload_request_id="$(task_uuid)"
task_upload_body="$(jq -cn --arg requestId "$task_upload_request_id" --arg migrationId "$task_migration_id" '{
    requestId: $requestId,
    command: "UploadLegacyRunesBatchV1",
    expectedProfileVersion: 0,
    expectedWalletVersion: 0,
    expectedRuneVersion: 1,
    payload: {
        migrationId: $migrationId,
        runeInstances: [
            {ownedRuneId: "isolation-rune-a", runeDefinitionId: "100101", location: "INVENTORY"},
            {ownedRuneId: "isolation-rune-b", runeDefinitionId: "100102", location: "INVENTORY"},
            {ownedRuneId: "isolation-rune-c", runeDefinitionId: "100103", location: "INVENTORY"}
        ]
    }
}')"
task_upload_file="$task_tmp_dir/rune-upload.json"
task_status="$(task_api_request POST /commands "$task_upload_body" "$task_upload_file")"
task_expect_status "$task_status" 200 'rune migration upload'
task_expect_json "$task_upload_file" \
    '.runes.version == 2 and .runes.uploadedCount == 3 and .runes.totalCount == 3 and .includesRuneInstancePatch == true and (.runeInstanceUpserts | length == 3) and (.runeInstanceRemovals | length == 0)' \
    'rune migration upload returns an authoritative instance patch'

task_upload_replay_file="$task_tmp_dir/rune-upload-replay.json"
task_status="$(task_api_request POST /commands "$task_upload_body" "$task_upload_replay_file")"
task_expect_status "$task_status" 200 'rune upload requestId replay'
task_expect_json "$task_upload_replay_file" \
    '.replayed == true and .runes.version == 2 and .runes.totalCount == 3' \
    'rune upload replay did not duplicate instances'

task_finalize_request_id="$(task_uuid)"
task_finalize_body="$(jq -cn --arg requestId "$task_finalize_request_id" --arg migrationId "$task_migration_id" '{
    requestId: $requestId,
    command: "FinalizeLegacyRunesMigrationV1",
    expectedProfileVersion: 0,
    expectedWalletVersion: 0,
    expectedRuneVersion: 2,
    payload: {migrationId: $migrationId}
}')"
task_finalize_file="$task_tmp_dir/rune-finalize.json"
task_status="$(task_api_request POST /commands "$task_finalize_body" "$task_finalize_file")"
task_expect_status "$task_status" 200 'rune migration finalize'
task_expect_json "$task_finalize_file" \
    '.runes.version == 3 and .runes.migrationVersion == "legacy-runes-v1" and .runes.migrationStatus == "COMPLETE"' \
    'rune migration finalized'

task_rename_request_id="$(task_uuid)"
task_rename_body="$(jq -cn --arg requestId "$task_rename_request_id" '{
    requestId: $requestId,
    command: "RenameProfile",
    expectedProfileVersion: 2,
    expectedWalletVersion: 3,
    expectedRuneVersion: 0,
    payload: {displayName: "Renamed Tester"}
}')"
task_rename_file="$task_tmp_dir/rename.json"
task_status="$(task_api_request POST /commands "$task_rename_body" "$task_rename_file")"
task_expect_status "$task_status" 200 'atomic profile rename'
task_expect_json "$task_rename_file" \
    '.includesProfileState == true and .includesWallet == true and .profileState.version == 3 and .profileState.profile.displayName == "Renamed Tester" and .wallet.version == 4 and .wallet.gem == 3700' \
    'rename charged exactly 300 gems'

task_equip_a_request_id="$(task_uuid)"
task_equip_a_body="$(jq -cn --arg requestId "$task_equip_a_request_id" '{
    requestId: $requestId,
    command: "EquipRune",
    expectedProfileVersion: 0,
    expectedWalletVersion: 0,
    expectedRuneVersion: 3,
    payload: {ownedRuneId: "isolation-rune-a", heroId: "hero_shuri", slotIndex: 0}
}')"
task_equip_a_file="$task_tmp_dir/equip-a.json"
task_status="$(task_api_request POST /commands "$task_equip_a_body" "$task_equip_a_file")"
task_expect_status "$task_status" 200 'equip rune'
task_expect_json "$task_equip_a_file" \
    '.runes.version == 4 and .includesRuneInstancePatch == true and ([.runeInstanceUpserts[] | select(.ownedRuneId == "isolation-rune-a" and .location == "EQUIPPED" and .equippedHeroId == "hero_shuri" and .equippedSlotIndex == 0)] | length == 1)' \
    'equip advances rune version and returns its instance patch'

task_unequip_a_request_id="$(task_uuid)"
task_unequip_a_body="$(jq -cn --arg requestId "$task_unequip_a_request_id" '{
    requestId: $requestId,
    command: "UnequipRune",
    expectedProfileVersion: 0,
    expectedWalletVersion: 0,
    expectedRuneVersion: 4,
    payload: {ownedRuneId: "isolation-rune-a", heroId: "hero_shuri", slotIndex: 0}
}')"
task_unequip_a_file="$task_tmp_dir/unequip-a.json"
task_status="$(task_api_request POST /commands "$task_unequip_a_body" "$task_unequip_a_file")"
task_expect_status "$task_status" 200 'unequip rune'
task_expect_json "$task_unequip_a_file" \
    '.runes.version == 5 and .includesRuneInstancePatch == true and ([.runeInstanceUpserts[] | select(.ownedRuneId == "isolation-rune-a" and .location == "INVENTORY" and .equippedHeroId == "" and .equippedSlotIndex == -1)] | length == 1)' \
    'unequip advances rune version and returns its instance patch'

task_concurrent_b_body="$(jq -cn --arg requestId "$(task_uuid)" '{
    requestId: $requestId,
    command: "EquipRune",
    expectedProfileVersion: 0,
    expectedWalletVersion: 0,
    expectedRuneVersion: 5,
    payload: {ownedRuneId: "isolation-rune-b", heroId: "hero_shuri", slotIndex: 0}
}')"
task_concurrent_c_body="$(jq -cn --arg requestId "$(task_uuid)" '{
    requestId: $requestId,
    command: "EquipRune",
    expectedProfileVersion: 0,
    expectedWalletVersion: 0,
    expectedRuneVersion: 5,
    payload: {ownedRuneId: "isolation-rune-c", heroId: "hero_shuri", slotIndex: 1}
}')"
task_concurrent_b_file="$task_tmp_dir/concurrent-b.json"
task_concurrent_c_file="$task_tmp_dir/concurrent-c.json"
task_api_request POST /commands "$task_concurrent_b_body" "$task_concurrent_b_file" > "$task_tmp_dir/concurrent-b.status" &
task_concurrent_b_pid=$!
task_api_request POST /commands "$task_concurrent_c_body" "$task_concurrent_c_file" > "$task_tmp_dir/concurrent-c.status" &
task_concurrent_c_pid=$!
wait "$task_concurrent_b_pid"
wait "$task_concurrent_c_pid"
task_concurrent_b_status="$(<"$task_tmp_dir/concurrent-b.status")"
task_concurrent_c_status="$(<"$task_tmp_dir/concurrent-c.status")"

if [[ "$task_concurrent_b_status" == 200 && "$task_concurrent_c_status" == 409 ]]; then
    task_expect_json "$task_concurrent_c_file" '.error == "STATE_REVISION_CONFLICT"' 'concurrent loser reports revision conflict'
elif [[ "$task_concurrent_b_status" == 409 && "$task_concurrent_c_status" == 200 ]]; then
    task_expect_json "$task_concurrent_b_file" '.error == "STATE_REVISION_CONFLICT"' 'concurrent loser reports revision conflict'
else
    printf 'Concurrent responses: B=' >&2
    jq -c . "$task_concurrent_b_file" >&2 || true
    printf ' C=' >&2
    jq -c . "$task_concurrent_c_file" >&2 || true
    task_fail "Expected exactly one concurrent equip success and one revision conflict; got $task_concurrent_b_status/$task_concurrent_c_status"
fi
printf 'PASS: concurrent stale-version commands allow exactly one winner\n'

task_sell_request_id="$(task_uuid)"
task_sell_body="$(jq -cn --arg requestId "$task_sell_request_id" '{
    requestId: $requestId,
    command: "SellRune",
    expectedProfileVersion: 0,
    expectedWalletVersion: 4,
    expectedRuneVersion: 6,
    payload: {ownedRuneId: "isolation-rune-a"}
}')"
task_sell_file="$task_tmp_dir/sell.json"
task_status="$(task_api_request POST /commands "$task_sell_body" "$task_sell_file")"
task_expect_status "$task_status" 200 'sell inventory rune'
task_expect_json "$task_sell_file" \
    '.wallet.version == 5 and .wallet.gold == 2000 and .runes.version == 7 and .runes.totalCount == 2 and .includesRuneInstancePatch == true and .runeInstanceUpserts == [] and .runeInstanceRemovals == ["isolation-rune-a"]' \
    'sell deletes one rune, grants catalog gold, and returns its removal patch'

task_sell_replay_file="$task_tmp_dir/sell-replay.json"
task_status="$(task_api_request POST /commands "$task_sell_body" "$task_sell_replay_file")"
task_expect_status "$task_status" 200 'sell requestId replay'
task_expect_json "$task_sell_replay_file" \
    '.replayed == true and .wallet.version == 5 and .wallet.gold == 2000 and .runes.version == 7' \
    'sell replay did not grant gold twice'

task_stale_body="$(jq -cn --arg requestId "$(task_uuid)" '{
    requestId: $requestId,
    command: "UnequipRune",
    expectedProfileVersion: 0,
    expectedWalletVersion: 0,
    expectedRuneVersion: 5,
    payload: {ownedRuneId: "isolation-rune-b", heroId: "hero_shuri", slotIndex: 0}
}')"
task_stale_file="$task_tmp_dir/stale-version.json"
task_status="$(task_api_request POST /commands "$task_stale_body" "$task_stale_file")"
task_expect_status "$task_status" 409 'stale expectedVersion command'
task_expect_json "$task_stale_file" '.error == "STATE_REVISION_CONFLICT"' 'stale expectedVersion error code'

task_skill_progress_json="$(jq -c '[.skills[] | {
    skillId: .skillId,
    isOwned: .ownedOnFirstLaunch,
    level: 0,
    exp: 0
}]' "$task_content_export_file")"
task_skill_migration_request_id="$(task_uuid)"
task_skill_migration_body="$(jq -cn \
    --arg requestId "$task_skill_migration_request_id" \
    --arg contentVersion "$task_skill_content_version" \
    --argjson skills "$task_skill_progress_json" \
    '{
        requestId: $requestId,
        command: "MigrateLegacySkillsV1",
        contentVersion: $contentVersion,
        expectedProfileVersion: 0,
        expectedWalletVersion: 0,
        expectedHeroVersion: 0,
        expectedSkillVersion: 0,
        expectedStageVersion: 0,
        expectedRuneVersion: 0,
        payload: {skillProgress: $skills}
    }')"
task_skill_migration_file="$task_tmp_dir/skill-migration.json"
task_status="$(task_api_request POST /commands "$task_skill_migration_body" "$task_skill_migration_file")"
task_expect_status "$task_status" 200 'skill progress migration'
task_expect_json "$task_skill_migration_file" \
    '.includesSkills == true and .skills.version == 1 and .skills.migrationVersion == "legacy-skills-v1" and .skills.contentVersion == .skillContentVersion and ([.skills.skills[] | select(.skillId == 0 and .isOwned == true)] | length == 1)' \
    'skill progress migration is server-owned and content-versioned'

task_skill_migration_replay_file="$task_tmp_dir/skill-migration-replay.json"
task_status="$(task_api_request POST /commands "$task_skill_migration_body" "$task_skill_migration_replay_file")"
task_expect_status "$task_status" 200 'skill migration requestId replay'
task_expect_json "$task_skill_migration_replay_file" \
    '.replayed == true and .skills.version == 1' \
    'skill migration replay did not overwrite progress'

task_stage_progress_json='[
    {
        "stageNumber": 1,
        "stageLevel": 1,
        "cleared": false,
        "rewardBoxes": [
            {"boxIndex": 1, "unlocked": false, "claimed": false},
            {"boxIndex": 2, "unlocked": false, "claimed": false},
            {"boxIndex": 3, "unlocked": false, "claimed": false}
        ]
    }
]'
task_stage_migration_request_id="$(task_uuid)"
task_stage_migration_body="$(jq -cn \
    --arg requestId "$task_stage_migration_request_id" \
    --arg contentVersion "$task_stage_content_version" \
    --argjson stages "$task_stage_progress_json" \
    '{
        requestId: $requestId,
        command: "MigrateLegacyStageProgressV1",
        contentVersion: $contentVersion,
        expectedProfileVersion: 0,
        expectedWalletVersion: 0,
        expectedHeroVersion: 0,
        expectedSkillVersion: 1,
        expectedStageVersion: 0,
        expectedRuneVersion: 0,
        payload: {stageProgress: $stages}
    }')"
task_stage_migration_file="$task_tmp_dir/stage-migration.json"
task_status="$(task_api_request POST /commands "$task_stage_migration_body" "$task_stage_migration_file")"
task_expect_status "$task_status" 200 'stage progress migration'
task_expect_json "$task_stage_migration_file" \
    '.includesStages == true and .stages.version == 1 and .stages.migrationVersion == "legacy-stage-progress-v1" and .stages.contentVersion == .stageContentVersion and (.stages.stages | length == 1)' \
    'stage progress migration is server-owned and content-versioned'

task_stage_migration_replay_file="$task_tmp_dir/stage-migration-replay.json"
task_status="$(task_api_request POST /commands "$task_stage_migration_body" "$task_stage_migration_replay_file")"
task_expect_status "$task_status" 200 'stage migration requestId replay'
task_expect_json "$task_stage_migration_replay_file" \
    '.replayed == true and .stages.version == 1' \
    'stage migration replay did not overwrite progress'

task_start_stage_request_id="$(task_uuid)"
task_start_stage_body="$(jq -cn \
    --arg requestId "$task_start_stage_request_id" \
    --arg contentVersion "$task_stage_content_version" \
    '{
        requestId: $requestId,
        command: "StartStageRun",
        contentVersion: $contentVersion,
        expectedProfileVersion: 0,
        expectedWalletVersion: 0,
        expectedHeroVersion: 0,
        expectedSkillVersion: 0,
        expectedStageVersion: 1,
        expectedRuneVersion: 0,
        payload: {stageNumber: 1, stageLevel: 1}
    }')"
task_start_stage_file="$task_tmp_dir/stage-start.json"
task_status="$(task_api_request POST /commands "$task_start_stage_body" "$task_start_stage_file")"
task_expect_status "$task_status" 200 'server stage run start'
task_expect_json "$task_start_stage_file" \
    '.includesStages == true and .stages.version == 2 and .includesActiveStageRun == true and .activeStageRun.stageNumber == 1 and .activeStageRun.stageLevel == 1 and (.activeStageRun.runId | type == "string")' \
    'server stage run has an opaque token and advances stage revision'
task_stage_run_id="$(jq -r '.activeStageRun.runId // empty' "$task_start_stage_file")"
[[ -n "$task_stage_run_id" && -n "$task_player_id" ]] || task_fail 'The server start response did not contain a run ID.'

task_early_complete_body="$(jq -cn \
    --arg requestId "$(task_uuid)" \
    --arg contentVersion "$task_stage_content_version" \
    --arg runId "$task_stage_run_id" \
    '{
        requestId: $requestId,
        command: "CompleteStage",
        contentVersion: $contentVersion,
        expectedProfileVersion: 0,
        expectedWalletVersion: 5,
        expectedHeroVersion: 0,
        expectedSkillVersion: 1,
        expectedStageVersion: 2,
        expectedBoxVersion: 1,
        expectedResourceVersion: 1,
        expectedRuneVersion: 0,
        payload: {runId: $runId, healthPermille: 1000}
    }')"
task_early_complete_file="$task_tmp_dir/stage-complete-too-short.json"
task_status="$(task_api_request POST /commands "$task_early_complete_body" "$task_early_complete_file")"
task_expect_status "$task_status" 409 'premature stage completion'
task_expect_json "$task_early_complete_file" '.error == "STAGE_RUN_TOO_SHORT"' \
    'server enforces the minimum completion time'

# This test uses only the newly-created isolated guest record. Advancing its
# server run time avoids waiting 400 seconds while still exercising the real
# CompleteStage transaction and its anti-replay behavior.
task_table_name="$(aws cloudformation describe-stacks \
    --stack-name "$task_stack_name" \
    --region "$task_region" \
    --profile "$task_profile" \
    --query "Stacks[0].Outputs[?OutputKey=='PlayerStateTableName'].OutputValue | [0]" \
    --output text)"
[[ -n "$task_table_name" && "$task_table_name" != "None" ]] \
    || task_fail 'PlayerStateTableName output is unavailable.'
task_force_complete_at="$(( $(date +%s) - 1 ))"
task_stage_run_key="$(jq -cn --arg playerId "$task_player_id" '{
    pk: {S: ("player#" + $playerId)},
    sk: {S: "stage-run"}
}')"
task_stage_run_values="$(jq -cn \
    --arg runId "$task_stage_run_id" \
    --argjson minimumCompleteAt "$task_force_complete_at" \
    '{
        ":runId": {S: $runId},
        ":active": {S: "ACTIVE"},
        ":minCompleteAt": {N: ($minimumCompleteAt | tostring)}
    }')"
aws dynamodb update-item \
    --table-name "$task_table_name" \
    --key "$task_stage_run_key" \
    --update-expression 'SET minCompleteAt = :minCompleteAt' \
    --condition-expression 'runId = :runId AND #status = :active' \
    --expression-attribute-names '{"#status":"status"}' \
    --expression-attribute-values "$task_stage_run_values" \
    --region "$task_region" \
    --profile "$task_profile" \
    --output json >/dev/null
printf 'PASS: isolated stage-run clock advanced for real completion transaction\n'

task_complete_request_id="$(task_uuid)"
task_complete_body="$(jq -cn \
    --arg requestId "$task_complete_request_id" \
    --arg contentVersion "$task_stage_content_version" \
    --arg runId "$task_stage_run_id" \
    '{
        requestId: $requestId,
        command: "CompleteStage",
        contentVersion: $contentVersion,
        expectedProfileVersion: 0,
        expectedWalletVersion: 5,
        expectedHeroVersion: 0,
        expectedSkillVersion: 1,
        expectedStageVersion: 2,
        expectedBoxVersion: 1,
        expectedResourceVersion: 1,
        expectedRuneVersion: 0,
        payload: {runId: $runId, healthPermille: 1000}
    }')"
task_complete_file="$task_tmp_dir/stage-complete.json"
task_status="$(task_api_request POST /commands "$task_complete_body" "$task_complete_file")"
task_expect_status "$task_status" 200 'server stage completion'
task_expect_json "$task_complete_file" \
    '.includesWallet == true and .wallet.version == 6 and .wallet.gold == 2500 and .includesResources == true and .resources.version == 1 and .includesSkills == true and .skills.version == 1 and .includesStages == true and .stages.version == 3 and .includesBox == true and .box.version == 2 and .includesActiveStageRun == true and .activeStageRun == null and ([.stages.stages[] | select(.stageNumber == 1 and .stageLevel == 1 and .cleared == true and .rewardBoxes[0].unlocked == true and .rewardBoxes[1].unlocked == true and .rewardBoxes[2].unlocked == true)] | length == 1) and (.grantedRewards | length == 1) and .grantedRewards[0].itemId == "gold" and .grantedRewards[0].count == 500' \
    'stage completion atomically records clear, unlocks boxes, and grants server rewards'

task_complete_replay_file="$task_tmp_dir/stage-complete-replay.json"
task_status="$(task_api_request POST /commands "$task_complete_body" "$task_complete_replay_file")"
task_expect_status "$task_status" 200 'stage completion requestId replay'
task_expect_json "$task_complete_replay_file" \
    '.replayed == true and .wallet.version == 6 and .wallet.gold == 2500 and .resources.version == 1 and .skills.version == 1 and .stages.version == 3 and .box.version == 2' \
    'stage completion replay did not grant rewards twice'

task_claim_request_id="$(task_uuid)"
task_claim_body="$(jq -cn \
    --arg requestId "$task_claim_request_id" \
    --arg contentVersion "$task_stage_content_version" \
    '{
        requestId: $requestId,
        command: "ClaimStageReward",
        contentVersion: $contentVersion,
        expectedProfileVersion: 0,
        expectedWalletVersion: 6,
        expectedHeroVersion: 0,
        expectedSkillVersion: 1,
        expectedStageVersion: 3,
        expectedResourceVersion: 1,
        expectedRuneVersion: 0,
        payload: {stageNumber: 1, stageLevel: 1, boxIndex: 3}
    }')"
task_claim_file="$task_tmp_dir/stage-claim.json"
task_status="$(task_api_request POST /commands "$task_claim_body" "$task_claim_file")"
task_expect_status "$task_status" 200 'server stage reward claim'
task_expect_json "$task_claim_file" \
    '.includesWallet == true and .wallet.version == 7 and .wallet.gold == 3500 and .includesResources == true and .resources.version == 1 and .includesSkills == true and .skills.version == 2 and ([.skills.skills[] | select(.skillId == 0 and .exp == 50)] | length == 1) and .includesStages == true and .stages.version == 4 and ([.stages.stages[] | select(.stageNumber == 1 and .stageLevel == 1 and .rewardBoxes[2].claimed == true)] | length == 1) and ([.grantedRewards[] | select(.itemId == "gold" and .count == 1000)] | length == 1) and ([.grantedRewards[] | select(.itemId == "skill_0_piece" and .count == 50)] | length == 1)' \
    'reward-box claim atomically grants wallet and skill progress'

task_claim_replay_file="$task_tmp_dir/stage-claim-replay.json"
task_status="$(task_api_request POST /commands "$task_claim_body" "$task_claim_replay_file")"
task_expect_status "$task_status" 200 'stage reward claim requestId replay'
task_expect_json "$task_claim_replay_file" \
    '.replayed == true and .wallet.version == 7 and .wallet.gold == 3500 and .resources.version == 1 and .skills.version == 2 and .stages.version == 4' \
    'reward-box claim replay did not duplicate grants'

task_claim_box_one_body="$(jq -cn \
    --arg requestId "$(task_uuid)" \
    --arg contentVersion "$task_stage_content_version" \
    '{
        requestId: $requestId,
        command: "ClaimStageReward",
        contentVersion: $contentVersion,
        expectedProfileVersion: 0,
        expectedWalletVersion: 7,
        expectedHeroVersion: 0,
        expectedSkillVersion: 2,
        expectedStageVersion: 4,
        expectedResourceVersion: 1,
        expectedRuneVersion: 0,
        payload: {stageNumber: 1, stageLevel: 1, boxIndex: 1}
    }')"
task_claim_box_two_body="$(jq -cn \
    --arg requestId "$(task_uuid)" \
    --arg contentVersion "$task_stage_content_version" \
    '{
        requestId: $requestId,
        command: "ClaimStageReward",
        contentVersion: $contentVersion,
        expectedProfileVersion: 0,
        expectedWalletVersion: 7,
        expectedHeroVersion: 0,
        expectedSkillVersion: 2,
        expectedStageVersion: 4,
        expectedResourceVersion: 1,
        expectedRuneVersion: 0,
        payload: {stageNumber: 1, stageLevel: 1, boxIndex: 2}
    }')"
task_claim_box_one_file="$task_tmp_dir/stage-claim-box-one.json"
task_claim_box_two_file="$task_tmp_dir/stage-claim-box-two.json"
task_api_request POST /commands "$task_claim_box_one_body" "$task_claim_box_one_file" > "$task_tmp_dir/stage-claim-box-one.status" &
task_claim_box_one_pid=$!
task_api_request POST /commands "$task_claim_box_two_body" "$task_claim_box_two_file" > "$task_tmp_dir/stage-claim-box-two.status" &
task_claim_box_two_pid=$!
wait "$task_claim_box_one_pid"
wait "$task_claim_box_two_pid"
task_claim_box_one_status="$(<"$task_tmp_dir/stage-claim-box-one.status")"
task_claim_box_two_status="$(<"$task_tmp_dir/stage-claim-box-two.status")"
if [[ "$task_claim_box_one_status" == 200 && "$task_claim_box_two_status" == 409 ]]; then
    task_expect_json "$task_claim_box_two_file" '.error == "STATE_REVISION_CONFLICT"' 'concurrent stage-claim loser reports revision conflict'
elif [[ "$task_claim_box_one_status" == 409 && "$task_claim_box_two_status" == 200 ]]; then
    task_expect_json "$task_claim_box_one_file" '.error == "STATE_REVISION_CONFLICT"' 'concurrent stage-claim loser reports revision conflict'
else
    printf 'Concurrent stage-claim responses: one=' >&2
    jq -c . "$task_claim_box_one_file" >&2 || true
    printf ' two=' >&2
    jq -c . "$task_claim_box_two_file" >&2 || true
    task_fail "Expected exactly one concurrent stage reward claim success and one revision conflict; got $task_claim_box_one_status/$task_claim_box_two_status"
fi
printf 'PASS: concurrent stale stage reward claims allow exactly one winner\n'

task_abandon_start_request_id="$(task_uuid)"
task_abandon_start_body="$(jq -cn \
    --arg requestId "$task_abandon_start_request_id" \
    --arg contentVersion "$task_stage_content_version" \
    '{
        requestId: $requestId,
        command: "StartStageRun",
        contentVersion: $contentVersion,
        expectedProfileVersion: 0,
        expectedWalletVersion: 0,
        expectedHeroVersion: 0,
        expectedSkillVersion: 0,
        expectedStageVersion: 5,
        expectedRuneVersion: 0,
        payload: {stageNumber: 1, stageLevel: 1}
    }')"
task_abandon_start_file="$task_tmp_dir/stage-start-for-abandon.json"
task_status="$(task_api_request POST /commands "$task_abandon_start_body" "$task_abandon_start_file")"
task_expect_status "$task_status" 200 'server stage run start for abandon'
task_expect_json "$task_abandon_start_file" \
    '.stages.version == 6 and .includesActiveStageRun == true and (.activeStageRun.runId | type == "string")' \
    'abandon test run is server-issued'
task_abandon_run_id="$(jq -r '.activeStageRun.runId // empty' "$task_abandon_start_file")"
[[ -n "$task_abandon_run_id" ]] || task_fail 'The abandon test start response did not contain a run ID.'

task_abandon_request_id="$(task_uuid)"
task_abandon_body="$(jq -cn \
    --arg requestId "$task_abandon_request_id" \
    --arg contentVersion "$task_stage_content_version" \
    --arg runId "$task_abandon_run_id" \
    '{
        requestId: $requestId,
        command: "AbandonStageRun",
        contentVersion: $contentVersion,
        expectedProfileVersion: 0,
        expectedWalletVersion: 0,
        expectedHeroVersion: 0,
        expectedSkillVersion: 0,
        expectedStageVersion: 6,
        expectedRuneVersion: 0,
        payload: {runId: $runId}
    }')"
task_abandon_file="$task_tmp_dir/stage-abandon.json"
task_status="$(task_api_request POST /commands "$task_abandon_body" "$task_abandon_file")"
task_expect_status "$task_status" 200 'server stage run abandon'
task_expect_json "$task_abandon_file" \
    '.includesActiveStageRun == true and .activeStageRun == null and .stages == null and .wallet == null' \
    'abandon deletes only the active run and returns its authoritative clear patch'

task_abandon_replay_file="$task_tmp_dir/stage-abandon-replay.json"
task_status="$(task_api_request POST /commands "$task_abandon_body" "$task_abandon_replay_file")"
task_expect_status "$task_status" 200 'stage abandon requestId replay'
task_expect_json "$task_abandon_replay_file" \
    '.replayed == true and .includesActiveStageRun == true and .activeStageRun == null' \
    'abandon replay does not create a second settlement'

task_snapshot_file="$task_tmp_dir/final-economy.json"
task_status="$(task_api_request GET /economy '' "$task_snapshot_file")"
task_expect_status "$task_status" 200 'final economy snapshot'
task_expect_json "$task_snapshot_file" \
    '.profileState.version == 3 and .profileState.profile.displayName == "Renamed Tester" and .wallet.version == 8 and .wallet.gold == 4500 and .wallet.gem == 3700 and .resources.version == 1 and .resources.migrationVersion == "server-resource-state-v1" and .resources.normalKey == 0 and .resources.epicKey == 0 and .resources.dungeonKey == 0 and .resources.energy == 0 and .heroes.version == 4 and (.heroes.selectedHeroId == "hero_shuri" or .heroes.selectedHeroId == "hero_soni") and .skills.version == 2 and .skills.contentVersion == .skillContentVersion and ([.skills.skills[] | select(.skillId == 0 and .exp == 50)] | length == 1) and .stages.version == 6 and .stages.contentVersion == .stageContentVersion and .box.version == 2 and .box.contentVersion == .boxContentVersion and .activeStageRun == null and (.stages.stages | length == 1) and .stages.stages[0].cleared == true and .stages.stages[0].rewardBoxes[2].claimed == true and ([.stages.stages[0].rewardBoxes[0].claimed, .stages.stages[0].rewardBoxes[1].claimed] | map(select(. == true)) | length) == 1 and .runes.version == 7 and .runes.totalCount == 2 and ([.runeInstances[] | select(.location == "EQUIPPED")] | length == 1) and ([.runeInstances[] | select(.location == "INVENTORY")] | length == 1)' \
    'final server-owned wallet, hero, rune, skill, and stage projection'

printf 'SUCCESS: isolated guest API verification completed. The generated remote test record remains in dev for audit.\n'
