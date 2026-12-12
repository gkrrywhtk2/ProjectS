#!/usr/bin/env bash
# Verifies that a brand-new Cognito guest starts from a server-only baseline.
# It intentionally leaves its isolated dev record in DynamoDB for auditability.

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
task_tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/project-s-server-default-test.XXXXXX")"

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

task_get() {
    local task_path="$1"
    local task_output_file="$2"
    local task_client_platform="${3:-}"
    local task_headers=(
        --header "X-Amz-Security-Token: ${task_session_token}"
        --header 'Accept: application/json'
        --header "X-ProjectS-Client-Platform: ${task_client_platform:-$task_initial_platform}"
        --header "X-ProjectS-Client-Version: ${task_client_version}"
        --header "X-ProjectS-Client-Build: ${task_client_build}"
        --header "X-ProjectS-Environment: ${task_client_environment}"
    )

    curl \
        --silent --show-error \
        --connect-timeout 10 --max-time 30 \
        --request GET \
        --aws-sigv4 "aws:amz:${task_region}:execute-api" \
        --user "${task_access_key}:${task_secret_key}" \
        "${task_headers[@]}" \
        --output "$task_output_file" \
        --write-out '%{http_code}' \
        "${task_api_url}${task_path}"
}

task_post_json() {
    local task_path="$1"
    local task_body="$2"
    local task_output_file="$3"

    curl \
        --silent --show-error \
        --connect-timeout 10 --max-time 30 \
        --request POST \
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
        "${task_api_url}${task_path}"
}

task_require aws
task_require curl
task_require jq
task_require uuidgen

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

printf 'Created an isolated Cognito guest identity for server-baseline verification.\n'

task_bootstrap_file="$task_tmp_dir/bootstrap.json"
task_status="$(task_get /bootstrap "$task_bootstrap_file" "$task_initial_platform")"
task_expect_status "$task_status" 200 'first guest bootstrap'
task_expect_json "$task_bootstrap_file" \
    ".created == true and .serviceControl.access == \"ALLOWED\" and .state.storageMode == \"SERVER_ONLY_V1\" and .state.newPlayerBaselineVersion == 2 and .state.profileMigrationVersion == \"legacy-user-profile-v1\" and (.state.profile.displayName | test(\"^Player#[A-Z][0-9]{3}$\")) and .economySnapshot.profileState.profile.displayName == .state.profile.displayName and .state.profile.equippedProfileIconId == \"\" and .state.firstLoginPlatform == \"${task_initial_platform}\" and .state.lastLoginPlatform == \"${task_initial_platform}\" and .state.lastClientVersion == \"${task_client_version}\" and .state.lastClientBuild == ${task_client_build} and .state.lastClientEnvironment == \"${task_client_environment}\" and .economySnapshot.profileState.playerId == .state.playerId and .economySnapshot.wallet.version == 1 and .economySnapshot.resources.version == 1 and .economySnapshot.heroes.version == 1 and .economySnapshot.skills.version == 1 and .economySnapshot.stages.version == 1 and .economySnapshot.box.version == 1 and .economySnapshot.runes.version == 1 and (.state.firstLoginAt | type == \"number\") and (.state.lastLoginAt | type == \"number\")" \
    'NewPlayerBaselineV2 state and first login platform'
task_player_id="$(jq -r '.state.playerId // empty' "$task_bootstrap_file")"
[[ -n "$task_player_id" ]] || task_fail 'The bootstrap response did not include a player ID.'
task_display_name="$(jq -r '.state.profile.displayName' "$task_bootstrap_file")"
# The first login may persist a server-resolved IP country, which advances the
# newly-created profile from version 1 to 2. No country leaves it at version 1.
task_country="$(jq -r '.state.profile.countryCode // ""' "$task_bootstrap_file")"
task_profile_version="$(jq -r '.state.version' "$task_bootstrap_file")"
if [[ -z "$task_country" ]]; then
    [[ "$task_profile_version" == 1 ]] || task_fail 'Unexpected profile version without a resolved country.'
else
    [[ "$task_country" =~ ^[A-Z]{2}$ && "$task_profile_version" == 2 ]] \
        || task_fail 'Unexpected country or version after the first country update.'
fi
[[ "$(jq -r '.economySnapshot.profileState.version' "$task_bootstrap_file")" == "$task_profile_version" ]] \
    || task_fail 'Bootstrap state and profile snapshot versions differ.'

task_economy_file="$task_tmp_dir/economy.json"
task_status="$(task_get /economy "$task_economy_file")"
task_expect_status "$task_status" 200 'server baseline economy read'
task_expect_json "$task_economy_file" \
    '.profileState.newPlayerBaselineVersion == 2 and (.profileState.profile.displayName | test("^Player#[A-Z][0-9]{3}$")) and .wallet.version == 1 and .wallet.migrationVersion == "legacy-wallet-v1" and .wallet.gold == 0 and .wallet.gem == 0 and .resources.version == 1 and .resources.migrationVersion == "server-resource-state-v1" and .resources.normalKey == 0 and .resources.epicKey == 0 and .resources.dungeonKey == 1 and .resources.energy == 30 and .resources.maxEnergy == 30 and .resources.energyRecoverySeconds == 300 and (.resources.nextEnergyRecoveryAt == 0) and (.resources.serverNow | type == "number") and .heroes.version == 1 and .heroes.migrationVersion == "legacy-hero-progress-v1" and .heroes.selectedHeroId == "hero_shuri" and (.heroes.heroes | type == "array" and length > 0 and ([.[] | select(.heroId == "hero_shuri" and .isOwned == true and .level == 1)] | length == 1) and ([.[] | select(.heroId != "hero_shuri" and .isOwned == true)] | length == 0)) and .skills.version == 1 and .skills.migrationVersion == "legacy-skills-v1" and (.skills.skills | type == "array" and length > 0 and all(.[]; .level == 1)) and .stages.version == 1 and .stages.migrationVersion == "legacy-stage-progress-v1" and .stages.stages == [] and .box.version == 1 and .box.migrationVersion == "server-box-state-v1" and .box.contentVersion == .boxContentVersion and .box.level == 1 and .box.selectedSkinId == "4000" and ([.box.skins[] | select(.skinId == "4000" and .isUnlocked == true)] | length == 1) and ([.box.skins[] | select(.skinId != "4000" and .isUnlocked == true)] | length == 0) and .runes.version == 1 and .runes.migrationVersion == "legacy-runes-v1" and .runes.migrationStatus == "COMPLETE" and .runes.totalCount == 0 and .runeInstances == []' \
    'complete NewPlayerBaselineV2 aggregates'
[[ "$(jq -r '.profileState.version' "$task_economy_file")" == "$task_profile_version" ]] \
    || task_fail 'Economy profile version differs from bootstrap.'
[[ "$(jq -r '.profileState.playerId // empty' "$task_economy_file")" == "$task_player_id" ]] \
    || task_fail 'The economy snapshot belongs to a different player.'
[[ "$(jq -r '.profileState.profile.displayName' "$task_economy_file")" == "$task_display_name" ]] \
    || task_fail 'The economy snapshot changed the assigned profile name.'

task_ios_bootstrap_file="$task_tmp_dir/bootstrap-ios.json"
task_status="$(task_get /bootstrap "$task_ios_bootstrap_file" iOS)"
task_expect_status "$task_status" 200 'iOS login platform update'
task_expect_json "$task_ios_bootstrap_file" \
    ".created == false and .state.newPlayerBaselineVersion == 2 and .state.firstLoginPlatform == \"${task_initial_platform}\" and .state.lastLoginPlatform == \"iOS\"" \
    'first platform retained and last platform changed to iOS'
[[ "$(jq -r '.state.playerId // empty' "$task_ios_bootstrap_file")" == "$task_player_id" ]] \
    || task_fail 'The iOS bootstrap changed player ID.'
[[ "$(jq -r '.state.profile.displayName' "$task_ios_bootstrap_file")" == "$task_display_name" ]] \
    || task_fail 'The iOS bootstrap changed the assigned profile name.'

task_android_bootstrap_file="$task_tmp_dir/bootstrap-android.json"
task_status="$(task_get /bootstrap "$task_android_bootstrap_file" Android)"
task_expect_status "$task_status" 200 'Android login platform update'
task_expect_json "$task_android_bootstrap_file" \
    ".created == false and .state.newPlayerBaselineVersion == 2 and .state.firstLoginPlatform == \"${task_initial_platform}\" and .state.lastLoginPlatform == \"Android\"" \
    'first platform retained and last platform changed to Android'
[[ "$(jq -r '.state.profile.displayName' "$task_android_bootstrap_file")" == "$task_display_name" ]] \
    || task_fail 'The Android bootstrap changed the assigned profile name.'

task_profile_request_id="$(task_uuid)"
task_profile_payload="$(jq -cn --arg requestId "$task_profile_request_id" --argjson profileVersion "$task_profile_version" '{
    requestId: $requestId,
    expectedVersion: $profileVersion,
    profile: {displayName: "legacy-must-not-import", equippedProfileIconId: "legacy-icon"}
}')"
task_profile_migration_file="$task_tmp_dir/profile-migration.json"
task_status="$(task_post_json /profile/migrations/legacy-v1 "$task_profile_payload" "$task_profile_migration_file")"
task_expect_status "$task_status" 409 'legacy profile migration blocked for server-only account'
task_expect_json "$task_profile_migration_file" \
    '.error == "SERVER_ONLY_FULL_SNAPSHOT_REQUIRED"' \
    'legacy profile payload was rejected by the server-only boundary'

task_wallet_request_id="$(task_uuid)"
task_wallet_payload="$(jq -cn --arg requestId "$task_wallet_request_id" --argjson profileVersion "$task_profile_version" '{
    requestId: $requestId,
    command: "MigrateLegacyWalletV1",
    expectedProfileVersion: $profileVersion,
    expectedWalletVersion: 0,
    expectedRuneVersion: 0,
    payload: {gold: 999999, gem: 999999}
}')"
task_wallet_migration_file="$task_tmp_dir/wallet-migration.json"
task_status="$(task_post_json /commands "$task_wallet_payload" "$task_wallet_migration_file")"
task_expect_status "$task_status" 409 'legacy wallet migration blocked for server-only account'
task_expect_json "$task_wallet_migration_file" \
    '.error == "SERVER_ONLY_FULL_SNAPSHOT_REQUIRED"' \
    'legacy wallet payload was rejected by the server-only boundary'

task_final_economy_file="$task_tmp_dir/economy-final.json"
task_status="$(task_get /economy "$task_final_economy_file")"
task_expect_status "$task_status" 200 'final server baseline economy read'
task_expect_json "$task_final_economy_file" \
    '.profileState.newPlayerBaselineVersion == 2 and (.profileState.profile.displayName | test("^Player#[A-Z][0-9]{3}$")) and .wallet.version == 1 and .wallet.gold == 0 and .wallet.gem == 0 and .resources.version == 1 and .resources.migrationVersion == "server-resource-state-v1" and .resources.normalKey == 0 and .resources.epicKey == 0 and .resources.dungeonKey == 1 and .resources.energy == 30 and .resources.maxEnergy == 30 and .resources.energyRecoverySeconds == 300 and .heroes.version == 1 and .heroes.selectedHeroId == "hero_shuri" and ([.heroes.heroes[] | select(.heroId == "hero_shuri" and .isOwned == true and .level == 1)] | length == 1) and .skills.version == 1 and all(.skills.skills[]; .level == 1) and .stages.version == 1 and .box.version == 1 and .box.level == 1 and .box.selectedSkinId == "4000" and ([.box.skins[] | select(.skinId == "4000" and .isUnlocked == true)] | length == 1) and .runes.version == 1 and .runeInstances == []' \
    'NewPlayerBaselineV2 remains unchanged after legacy migration attempts'
[[ "$(jq -r '.profileState.version' "$task_final_economy_file")" == "$task_profile_version" ]] \
    || task_fail 'Final profile version changed unexpectedly.'
[[ "$(jq -r '.profileState.profile.displayName' "$task_final_economy_file")" == "$task_display_name" ]] \
    || task_fail 'The final economy snapshot changed the assigned profile name.'

printf 'PASS: new guest uses the server-only baseline; no legacy payload was imported.\n'
