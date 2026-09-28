#!/usr/bin/env bash
# Validates RESOURCE_STATE and the internal RewardGrant path through a new,
# isolated SERVER_ONLY_V1 guest. It leaves the guest record in dev for audit.
# The only direct table update advances that guest's issued stage-run clock so
# the real CompleteStage transaction can be tested without waiting 400 seconds.

set -euo pipefail

task_profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_stack_name="${PROJECT_S_STACK_NAME:-project-s-dev-guest-crud}"
task_identity_pool_id="${PROJECT_S_IDENTITY_POOL_ID:-}"
task_api_url="${PROJECT_S_API_URL:-}"
task_client_platform="${PROJECT_S_TEST_CLIENT_PLATFORM:-macOS}"
task_client_version="${PROJECT_S_TEST_CLIENT_VERSION:-1.0.0}"
task_client_build="${PROJECT_S_TEST_CLIENT_BUILD:-1}"
task_client_environment="${PROJECT_S_TEST_CLIENT_ENVIRONMENT:-dev}"
task_tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/project-s-resource-reward-test.XXXXXX")"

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
    local task_status

    if [[ "$task_method" == "GET" ]]; then
        task_status="$(curl \
            --silent --show-error \
            --connect-timeout 10 --max-time 30 \
            --request GET \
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
    else
        task_status="$(curl \
            --silent --show-error \
            --connect-timeout 10 --max-time 30 \
            --request POST \
            --aws-sigv4 "aws:amz:${task_region}:execute-api" \
            --user "${task_access_key}:${task_secret_key}" \
            --header "X-Amz-Security-Token: ${task_session_token}" \
            --header 'Accept: application/json' \
            --header 'Content-Type: application/json' \
            --header "X-ProjectS-Client-Platform: ${task_client_platform}" \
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

task_table_name="$(aws cloudformation describe-stacks \
    --stack-name "$task_stack_name" \
    --region "$task_region" \
    --profile "$task_profile" \
    --query "Stacks[0].Outputs[?OutputKey=='PlayerStateTableName'].OutputValue | [0]" \
    --output text)"

[[ -n "$task_identity_pool_id" && "$task_identity_pool_id" != "None" ]] \
    || task_fail 'GuestIdentityPoolId output is unavailable.'
[[ -n "$task_api_url" && "$task_api_url" != "None" ]] \
    || task_fail 'ApiEndpoint output is unavailable.'
[[ -n "$task_table_name" && "$task_table_name" != "None" ]] \
    || task_fail 'PlayerStateTableName output is unavailable.'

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

printf 'Created an isolated Cognito guest identity for RESOURCE_STATE and RewardGrant verification.\n'

task_bootstrap_file="$task_tmp_dir/bootstrap.json"
task_status="$(task_api_request GET /bootstrap '' "$task_bootstrap_file")"
task_expect_status "$task_status" 200 'server-only guest bootstrap'
task_expect_json "$task_bootstrap_file" \
    '.created == true and .state.storageMode == "SERVER_ONLY_V1" and .state.newPlayerBaselineVersion == 1' \
    'isolated guest has a server-only baseline'
task_player_id="$(jq -r '.state.playerId // empty' "$task_bootstrap_file")"
[[ -n "$task_player_id" ]] || task_fail 'The bootstrap response did not contain a player ID.'

task_initial_economy_file="$task_tmp_dir/economy-initial.json"
task_status="$(task_api_request GET /economy '' "$task_initial_economy_file")"
task_expect_status "$task_status" 200 'initial resource-state economy snapshot'
task_expect_json "$task_initial_economy_file" \
    '.wallet.version == 1 and .wallet.gold == 0 and .wallet.gem == 0 and .resources.version == 1 and .resources.migrationVersion == "server-resource-state-v1" and .resources.normalKey == 0 and .resources.epicKey == 0 and .resources.dungeonKey == 0 and .resources.energy == 0 and .resources.maxEnergy == 30 and .resources.energyRecoverySeconds == 300 and (.resources.serverNow | type == "number") and (.resources.nextEnergyRecoveryAt | type == "number") and .skills.version == 1 and .stages.version == 1 and .box.version == 1' \
    'new guest receives authoritative resource baseline'
task_stage_content_version="$(jq -r '.stageContentVersion // empty' "$task_initial_economy_file")"
[[ -n "$task_stage_content_version" ]] || task_fail 'The server did not return stageContentVersion.'

task_start_body="$(jq -cn \
    --arg requestId "$(task_uuid)" \
    --arg contentVersion "$task_stage_content_version" \
    '{
        requestId: $requestId,
        command: "StartStageRun",
        contentVersion: $contentVersion,
        expectedStageVersion: 1,
        payload: {stageNumber: 1, stageLevel: 1}
    }')"
task_start_file="$task_tmp_dir/stage-start.json"
task_status="$(task_api_request POST /commands "$task_start_body" "$task_start_file")"
task_expect_status "$task_status" 200 'server stage run start'
task_expect_json "$task_start_file" \
    '.includesStages == true and .stages.version == 2 and .includesActiveStageRun == true and (.activeStageRun.runId | type == "string")' \
    'server issued an active stage run'
task_run_id="$(jq -r '.activeStageRun.runId // empty' "$task_start_file")"
[[ -n "$task_run_id" ]] || task_fail 'The stage run response did not contain a run ID.'

task_stage_run_key="$(jq -cn --arg playerId "$task_player_id" '{
    pk: {S: ("player#" + $playerId)},
    sk: {S: "stage-run"}
}')"
task_force_complete_at="$(( $(date +%s) - 1 ))"
task_stage_run_values="$(jq -cn \
    --arg runId "$task_run_id" \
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
printf 'PASS: advanced only the isolated server stage-run clock\n'

task_complete_request_id="$(task_uuid)"
task_complete_body="$(jq -cn \
    --arg requestId "$task_complete_request_id" \
    --arg contentVersion "$task_stage_content_version" \
    --arg runId "$task_run_id" \
    '{
        requestId: $requestId,
        command: "CompleteStage",
        contentVersion: $contentVersion,
        expectedWalletVersion: 1,
        expectedResourceVersion: 1,
        expectedSkillVersion: 1,
        expectedStageVersion: 2,
        expectedBoxVersion: 1,
        payload: {runId: $runId, healthPermille: 1000}
    }')"
task_complete_file="$task_tmp_dir/stage-complete.json"
task_status="$(task_api_request POST /commands "$task_complete_body" "$task_complete_file")"
task_expect_status "$task_status" 200 'server stage completion with RewardGrant'
task_expect_json "$task_complete_file" \
    '.includesWallet == true and .wallet.version == 2 and .wallet.gold == 500 and .includesResources == true and .resources.version == 1 and .resources.energy == 0 and .includesSkills == true and .skills.version == 1 and .includesStages == true and .stages.version == 3 and .includesBox == true and .box.version == 2 and .includesActiveStageRun == true and .activeStageRun == null and ([.grantedRewards[] | select(.itemId == "gold" and .count == 500)] | length == 1)' \
    'stage completion atomically returns wallet resource skill stage and box patches'

task_complete_replay_file="$task_tmp_dir/stage-complete-replay.json"
task_status="$(task_api_request POST /commands "$task_complete_body" "$task_complete_replay_file")"
task_expect_status "$task_status" 200 'stage completion requestId replay'
task_expect_json "$task_complete_replay_file" \
    '.replayed == true and .wallet.version == 2 and .resources.version == 1 and .skills.version == 1 and .stages.version == 3 and .box.version == 2' \
    'completion replay did not duplicate the grant'

task_stale_resource_claim_body="$(jq -cn \
    --arg requestId "$(task_uuid)" \
    --arg contentVersion "$task_stage_content_version" \
    '{
        requestId: $requestId,
        command: "ClaimStageReward",
        contentVersion: $contentVersion,
        expectedWalletVersion: 2,
        expectedResourceVersion: 999,
        expectedSkillVersion: 1,
        expectedStageVersion: 3,
        payload: {stageNumber: 1, stageLevel: 1, boxIndex: 3}
    }')"
task_stale_resource_claim_file="$task_tmp_dir/stage-claim-stale-resource.json"
task_status="$(task_api_request POST /commands "$task_stale_resource_claim_body" "$task_stale_resource_claim_file")"
task_expect_status "$task_status" 409 'stale resource revision reward claim'
task_expect_json "$task_stale_resource_claim_file" \
    '.error == "STATE_REVISION_CONFLICT"' \
    'resource revision is a command concurrency boundary'

task_claim_request_id="$(task_uuid)"
task_claim_body="$(jq -cn \
    --arg requestId "$task_claim_request_id" \
    --arg contentVersion "$task_stage_content_version" \
    '{
        requestId: $requestId,
        command: "ClaimStageReward",
        contentVersion: $contentVersion,
        expectedWalletVersion: 2,
        expectedResourceVersion: 1,
        expectedSkillVersion: 1,
        expectedStageVersion: 3,
        payload: {stageNumber: 1, stageLevel: 1, boxIndex: 3}
    }')"
task_claim_file="$task_tmp_dir/stage-claim.json"
task_status="$(task_api_request POST /commands "$task_claim_body" "$task_claim_file")"
task_expect_status "$task_status" 200 'reward-box claim through RewardGrant'
task_expect_json "$task_claim_file" \
    '.includesWallet == true and .wallet.version == 3 and .wallet.gold == 1500 and .includesResources == true and .resources.version == 1 and .includesSkills == true and .skills.version == 2 and ([.skills.skills[] | select(.skillId == 0 and .exp == 50)] | length == 1) and .includesStages == true and .stages.version == 4 and ([.stages.stages[] | select(.stageNumber == 1 and .stageLevel == 1 and .rewardBoxes[2].claimed == true)] | length == 1) and ([.grantedRewards[] | select(.itemId == "gold" and .count == 1000)] | length == 1) and ([.grantedRewards[] | select(.itemId == "skill_0_piece" and .count == 50)] | length == 1)' \
    'reward box atomically grants wallet and skill plus authoritative resource patch'

task_claim_replay_file="$task_tmp_dir/stage-claim-replay.json"
task_status="$(task_api_request POST /commands "$task_claim_body" "$task_claim_replay_file")"
task_expect_status "$task_status" 200 'reward-box claim requestId replay'
task_expect_json "$task_claim_replay_file" \
    '.replayed == true and .wallet.version == 3 and .resources.version == 1 and .skills.version == 2 and .stages.version == 4' \
    'claim replay did not duplicate the grant'

task_claim_box_one_body="$(jq -cn \
    --arg requestId "$(task_uuid)" \
    --arg contentVersion "$task_stage_content_version" \
    '{
        requestId: $requestId,
        command: "ClaimStageReward",
        contentVersion: $contentVersion,
        expectedWalletVersion: 3,
        expectedResourceVersion: 1,
        expectedSkillVersion: 2,
        expectedStageVersion: 4,
        payload: {stageNumber: 1, stageLevel: 1, boxIndex: 1}
    }')"
task_claim_box_two_body="$(jq -cn \
    --arg requestId "$(task_uuid)" \
    --arg contentVersion "$task_stage_content_version" \
    '{
        requestId: $requestId,
        command: "ClaimStageReward",
        contentVersion: $contentVersion,
        expectedWalletVersion: 3,
        expectedResourceVersion: 1,
        expectedSkillVersion: 2,
        expectedStageVersion: 4,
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
    task_expect_json "$task_claim_box_two_file" '.error == "STATE_REVISION_CONFLICT"' 'concurrent reward-claim loser reports revision conflict'
elif [[ "$task_claim_box_one_status" == 409 && "$task_claim_box_two_status" == 200 ]]; then
    task_expect_json "$task_claim_box_one_file" '.error == "STATE_REVISION_CONFLICT"' 'concurrent reward-claim loser reports revision conflict'
else
    printf 'Concurrent reward claim responses: one=' >&2
    jq -c . "$task_claim_box_one_file" >&2 || true
    printf ' two=' >&2
    jq -c . "$task_claim_box_two_file" >&2 || true
    task_fail 'Expected exactly one concurrent reward claim to succeed.'
fi
printf 'PASS: concurrent reward claims allow exactly one transaction\n'

task_final_economy_file="$task_tmp_dir/economy-final.json"
task_status="$(task_api_request GET /economy '' "$task_final_economy_file")"
task_expect_status "$task_status" 200 'final resource-state economy snapshot'
task_expect_json "$task_final_economy_file" \
    '.wallet.version == 4 and .wallet.gold == 2500 and .resources.version == 1 and .resources.migrationVersion == "server-resource-state-v1" and .resources.normalKey == 0 and .resources.epicKey == 0 and .resources.dungeonKey == 0 and .resources.energy == 0 and .skills.version == 2 and ([.skills.skills[] | select(.skillId == 0 and .exp == 50)] | length == 1) and .stages.version == 5 and ([.stages.stages[] | select(.stageNumber == 1 and .stageLevel == 1 and .rewardBoxes[2].claimed == true)] | length == 1) and ([.stages.stages[0].rewardBoxes[0].claimed, .stages.stages[0].rewardBoxes[1].claimed] | map(select(. == true)) | length) == 1' \
    'final snapshot retains only server-confirmed RewardGrant changes'

printf 'SUCCESS: isolated RESOURCE_STATE and RewardGrant API verification completed. The generated remote test record remains in dev for audit.\n'
