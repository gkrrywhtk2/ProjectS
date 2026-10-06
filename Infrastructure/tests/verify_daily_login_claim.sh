#!/usr/bin/env bash
# Claims day 1 with a new dev guest, then verifies the credited wallet and replay protection.
# The isolated test player remains in DynamoDB for auditability.

set -euo pipefail

task_profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_stack="${PROJECT_S_STACK_NAME:-project-s-dev-guest-crud}"
task_pool="${PROJECT_S_IDENTITY_POOL_ID:-}"
task_api="${PROJECT_S_API_URL:-}"
task_tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/project-s-daily-login.XXXXXX")"
trap 'rm -rf -- "$task_tmp_dir"' EXIT

for task_command in aws curl jq uuidgen; do
    command -v "$task_command" >/dev/null 2>&1 || {
        printf 'Missing command: %s\n' "$task_command" >&2
        exit 1
    }
done

if [[ -z "$task_pool" ]]; then
    task_pool="$(aws cloudformation describe-stacks --profile "$task_profile" \
        --region "$task_region" --stack-name "$task_stack" \
        --query "Stacks[0].Outputs[?OutputKey=='GuestIdentityPoolId'].OutputValue | [0]" \
        --output text)"
fi
if [[ -z "$task_api" ]]; then
    task_api="$(aws cloudformation describe-stacks --profile "$task_profile" \
        --region "$task_region" --stack-name "$task_stack" \
        --query "Stacks[0].Outputs[?OutputKey=='ApiEndpoint'].OutputValue | [0]" \
        --output text)"
fi
[[ -n "$task_pool" && "$task_pool" != "None" ]] || exit 1
[[ "$task_api" == */dev ]] || {
    printf 'Refusing to claim against a non-dev API: %s\n' "$task_api" >&2
    exit 1
}
task_api="${task_api%/}"

task_identity="$(aws cognito-identity get-id --profile "$task_profile" \
    --region "$task_region" --identity-pool-id "$task_pool" \
    --query IdentityId --output text)"
task_credentials="$(aws cognito-identity get-credentials-for-identity \
    --profile "$task_profile" --region "$task_region" \
    --identity-id "$task_identity" --output json)"
task_access_key="$(jq -r '.Credentials.AccessKeyId // empty' <<< "$task_credentials")"
task_secret_key="$(jq -r '.Credentials.SecretKey // empty' <<< "$task_credentials")"
task_session_token="$(jq -r '.Credentials.SessionToken // empty' <<< "$task_credentials")"
[[ -n "$task_access_key" && -n "$task_secret_key" && -n "$task_session_token" ]] || exit 1

task_request() {
    local task_method="$1"
    local task_path="$2"
    local task_output="$3"
    local task_body="${4:-}"
    local task_args=(
        --silent --show-error --connect-timeout 10 --max-time 30
        --request "$task_method"
        --aws-sigv4 "aws:amz:${task_region}:execute-api"
        --user "${task_access_key}:${task_secret_key}"
        --header "X-Amz-Security-Token: ${task_session_token}"
        --header 'Accept: application/json'
        --header 'Content-Type: application/json'
        --header 'X-ProjectS-Client-Platform: macOS'
        --header 'X-ProjectS-Client-Version: 1.0.0'
        --header 'X-ProjectS-Client-Build: 1'
        --header 'X-ProjectS-Environment: dev'
        --output "$task_output" --write-out '%{http_code}'
    )
    if [[ "$task_method" == "POST" ]]; then
        task_args+=(--data "$task_body")
    fi
    curl "${task_args[@]}" "${task_api}${task_path}"
}

task_expect() {
    local task_status="$1"
    local task_expected_status="$2"
    local task_file="$3"
    local task_filter="$4"
    local task_label="$5"
    if [[ "$task_status" != "$task_expected_status" ]] \
        || ! jq -e "$task_filter" "$task_file" >/dev/null; then
        printf 'FAIL: %s (HTTP %s)\n' "$task_label" "$task_status" >&2
        jq -c . "$task_file" >&2 || true
        exit 1
    fi
    printf 'PASS: %s\n' "$task_label"
}

task_bootstrap="$task_tmp_dir/bootstrap.json"
task_status="$(task_request GET /bootstrap "$task_bootstrap")"
task_expect "$task_status" 200 "$task_bootstrap" \
    '.state.storageMode == "SERVER_ONLY_V1" and .economySnapshot.dailyLogin.nextDay == 1 and .economySnapshot.dailyLogin.claimable == true and (.economySnapshot.dailyLogin.serverDayKey | type == "string" and length == 10)' \
    'new guest can claim day 1'

task_save="$task_tmp_dir/save.json"
task_save_body="$(jq -c --arg requestId "$(uuidgen)" \
    '{requestId: $requestId, trigger: "ExplicitlyConfigured", expectedSnapshotVersion: (.economySnapshot.snapshotVersion // 0), snapshot: .economySnapshot}' \
    "$task_bootstrap")"
task_status="$(task_request POST /save-all "$task_save" "$task_save_body")"
task_expect "$task_status" 200 "$task_save" \
    '.snapshotVersion == .snapshot.snapshotVersion' 'pre-claim snapshot save'

task_claim_id="$(uuidgen)"
task_claim="$task_tmp_dir/claim.json"
task_claim_body="$(jq -nc --arg requestId "$task_claim_id" \
    --argjson version "$(jq '.snapshotVersion' "$task_save")" \
    '{requestId: $requestId, expectedSnapshotVersion: $version}')"
task_status="$(task_request POST /daily-login/claim "$task_claim" "$task_claim_body")"
task_expect "$task_status" 200 "$task_claim" \
    '.claimedDay == 1 and .rewardItemId == "gold" and .rewardCount == 1000 and .snapshot.wallet.gold == 1000 and .snapshot.dailyLogin.nextDay == 2 and .snapshot.dailyLogin.claimable == false' \
    'day 1 credited exactly 1000 gold'

task_replay="$task_tmp_dir/replay.json"
task_status="$(task_request POST /daily-login/claim "$task_replay" "$task_claim_body")"
task_expect "$task_status" 200 "$task_replay" \
    '.replayed == true and .snapshot.wallet.gold == 1000' 'same request is replayed once'

task_duplicate="$task_tmp_dir/duplicate.json"
task_duplicate_body="$(jq -nc --arg requestId "$(uuidgen)" \
    --argjson version "$(jq '.snapshot.snapshotVersion' "$task_claim")" \
    '{requestId: $requestId, expectedSnapshotVersion: $version}')"
task_status="$(task_request POST /daily-login/claim "$task_duplicate" "$task_duplicate_body")"
task_expect "$task_status" 409 "$task_duplicate" \
    '.error == "DAILY_LOGIN_ALREADY_CLAIMED"' 'different request is rejected on the same day'

task_economy="$task_tmp_dir/economy.json"
task_status="$(task_request GET /economy "$task_economy")"
task_expect "$task_status" 200 "$task_economy" \
    '.wallet.gold == 1000 and .dailyLogin.nextDay == 2 and .dailyLogin.claimable == false' \
    'credited balance persists on reload'
