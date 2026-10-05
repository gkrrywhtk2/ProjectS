#!/usr/bin/env bash
# Verifies BOX_STATE commands through a newly-created, isolated Cognito guest.
# The script seeds only that guest's server wallet so it can exercise real
# upgrades without waiting for gameplay rewards. It intentionally leaves the
# generated dev record in DynamoDB for auditability.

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
task_tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/project-s-box-state-test.XXXXXX")"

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

printf 'Created an isolated Cognito guest identity for BOX_STATE verification.\n'

task_bootstrap_file="$task_tmp_dir/bootstrap.json"
task_status="$(task_api_request GET /bootstrap '' "$task_bootstrap_file")"
task_expect_status "$task_status" 200 'server-only guest bootstrap'
task_expect_json "$task_bootstrap_file" \
    '.created == true and .state.storageMode == "SERVER_ONLY_V1"' \
    'isolated guest has a server-only baseline'
task_player_id="$(jq -r '.state.playerId // empty' "$task_bootstrap_file")"
[[ -n "$task_player_id" ]] || task_fail 'The bootstrap response did not contain a player ID.'

task_economy_file="$task_tmp_dir/economy-initial.json"
task_status="$(task_api_request GET /economy '' "$task_economy_file")"
task_expect_status "$task_status" 200 'initial Box economy snapshot'
task_expect_json "$task_economy_file" \
    '.wallet.version == 1 and .wallet.gold == 0 and .resources.version == 1 and .resources.migrationVersion == "server-resource-state-v1" and .resources.normalKey == 0 and .resources.epicKey == 0 and .resources.dungeonKey == 1 and .resources.energy == 30 and .resources.maxEnergy == 30 and .resources.energyRecoverySeconds == 300 and .box.version == 1 and .box.migrationVersion == "server-box-state-v1" and .box.contentVersion == .boxContentVersion and .box.level == 1 and .box.selectedSkinId == "4000" and ([.box.skins[] | select(.skinId == "4000" and .isUnlocked == true)] | length == 1) and ([.box.skins[] | select(.skinId != "4000" and .isUnlocked == true)] | length == 0)' \
    'new guest receives the authoritative Box baseline'
task_box_content_version="$(jq -r '.boxContentVersion // empty' "$task_economy_file")"
task_stage_content_version="$(jq -r '.stageContentVersion // empty' "$task_economy_file")"
[[ -n "$task_box_content_version" ]] || task_fail 'The server did not return boxContentVersion.'
[[ -n "$task_stage_content_version" ]] || task_fail 'The server did not return stageContentVersion.'

# This is the only direct table write. It targets only this newly-created
# verification player and makes no production/known-player mutation.
task_wallet_key="$(jq -cn --arg playerId "$task_player_id" '{
    pk: {S: ("player#" + $playerId)},
    sk: {S: "wallet"}
}')"
task_wallet_values="$(jq -cn --argjson updatedAt "$(date +%s)" '{
    ":gold": {N: "50000"},
    ":updatedAt": {N: ($updatedAt | tostring)},
    ":version": {N: "1"},
    ":migrationVersion": {S: "legacy-wallet-v1"}
}')"
aws dynamodb update-item \
    --table-name "$task_table_name" \
    --key "$task_wallet_key" \
    --update-expression 'SET gold = :gold, updatedAt = :updatedAt' \
    --condition-expression 'version = :version AND migrationVersion = :migrationVersion' \
    --expression-attribute-values "$task_wallet_values" \
    --region "$task_region" \
    --profile "$task_profile" \
    --output json >/dev/null
printf 'PASS: seeded only the isolated guest wallet for Box command coverage\n'

task_wallet_version=1
task_box_version=1

task_upgrade_request_id="$(task_uuid)"
task_upgrade_body="$(jq -cn \
    --arg requestId "$task_upgrade_request_id" \
    --arg contentVersion "$task_box_content_version" \
    --argjson expectedWalletVersion "$task_wallet_version" \
    --argjson expectedBoxVersion "$task_box_version" \
    '{
        requestId: $requestId,
        command: "UpgradeBox",
        contentVersion: $contentVersion,
        expectedWalletVersion: $expectedWalletVersion,
        expectedBoxVersion: $expectedBoxVersion,
        payload: {}
    }')"
task_upgrade_file="$task_tmp_dir/upgrade-level-2.json"
task_status="$(task_api_request POST /commands "$task_upgrade_body" "$task_upgrade_file")"
task_expect_status "$task_status" 200 'first Box upgrade'
task_expect_json "$task_upgrade_file" \
    '.replayed == false and .includesWallet == true and .wallet.version == 2 and .wallet.gold == 49000 and .includesBox == true and .box.version == 2 and .box.level == 2 and .box.selectedSkinId == "4000"' \
    'Box upgrade atomically debits gold and returns its authoritative patch'

task_upgrade_replay_file="$task_tmp_dir/upgrade-level-2-replay.json"
task_status="$(task_api_request POST /commands "$task_upgrade_body" "$task_upgrade_replay_file")"
task_expect_status "$task_status" 200 'Box upgrade requestId replay'
task_expect_json "$task_upgrade_replay_file" \
    '.replayed == true and .wallet.version == 2 and .wallet.gold == 49000 and .box.version == 2 and .box.level == 2' \
    'Box upgrade replay did not debit gold twice'

task_wallet_version=2
task_box_version=2

task_locked_skin_file="$task_tmp_dir/locked-skin.json"
task_locked_skin_body="$(jq -cn \
    --arg requestId "$(task_uuid)" \
    --arg contentVersion "$task_box_content_version" \
    --argjson expectedBoxVersion "$task_box_version" \
    '{
        requestId: $requestId,
        command: "SelectBoxSkin",
        contentVersion: $contentVersion,
        expectedBoxVersion: $expectedBoxVersion,
        payload: {boxSkinId: "4003"}
    }')"
task_status="$(task_api_request POST /commands "$task_locked_skin_body" "$task_locked_skin_file")"
task_expect_status "$task_status" 409 'locked Box skin selection'
task_expect_json "$task_locked_skin_file" '.error == "BOX_SKIN_LOCKED"' \
    'server rejects a locked BoxLevel skin'

for task_level in $(seq 2 9); do
    task_next_level="$((task_level + 1))"
    task_upgrade_file="$task_tmp_dir/upgrade-level-${task_next_level}.json"
    task_upgrade_body="$(jq -cn \
        --arg requestId "$(task_uuid)" \
        --arg contentVersion "$task_box_content_version" \
        --argjson expectedWalletVersion "$task_wallet_version" \
        --argjson expectedBoxVersion "$task_box_version" \
        '{
            requestId: $requestId,
            command: "UpgradeBox",
            contentVersion: $contentVersion,
            expectedWalletVersion: $expectedWalletVersion,
            expectedBoxVersion: $expectedBoxVersion,
            payload: {}
        }')"
    task_status="$(task_api_request POST /commands "$task_upgrade_body" "$task_upgrade_file")"
    task_expect_status "$task_status" 200 "Box upgrade to level ${task_next_level}"
    task_expect_json "$task_upgrade_file" \
        ".includesWallet == true and .includesBox == true and .box.level == ${task_next_level}" \
        "Box level ${task_next_level} authoritative patch"
    task_wallet_version="$(jq -r '.wallet.version' "$task_upgrade_file")"
    task_box_version="$(jq -r '.box.version' "$task_upgrade_file")"
done

[[ "$task_wallet_version" == "10" && "$task_box_version" == "10" ]] \
    || task_fail 'Unexpected revisions after Box upgrade loop.'

task_select_file="$task_tmp_dir/select-unlocked-skin.json"
task_select_body="$(jq -cn \
    --arg requestId "$(task_uuid)" \
    --arg contentVersion "$task_box_content_version" \
    --argjson expectedBoxVersion "$task_box_version" \
    '{
        requestId: $requestId,
        command: "SelectBoxSkin",
        contentVersion: $contentVersion,
        expectedBoxVersion: $expectedBoxVersion,
        payload: {boxSkinId: "4003"}
    }')"
task_status="$(task_api_request POST /commands "$task_select_body" "$task_select_file")"
task_expect_status "$task_status" 200 'unlocked Box skin selection'
task_expect_json "$task_select_file" \
    '.includesBox == true and .box.version == 11 and .box.level == 10 and .box.selectedSkinId == "4003" and ([.box.skins[] | select(.skinId == "4003" and .isUnlocked == true)] | length == 1)' \
    'server unlocks and selects the level-10 Box skin'

task_stale_box_file="$task_tmp_dir/stale-box-version.json"
task_stale_box_body="$(jq -cn \
    --arg requestId "$(task_uuid)" \
    --arg contentVersion "$task_box_content_version" \
    '{
        requestId: $requestId,
        command: "SelectBoxSkin",
        contentVersion: $contentVersion,
        expectedBoxVersion: 10,
        payload: {boxSkinId: "4000"}
    }')"
task_status="$(task_api_request POST /commands "$task_stale_box_body" "$task_stale_box_file")"
task_expect_status "$task_status" 409 'stale Box version command'
task_expect_json "$task_stale_box_file" '.error == "STATE_REVISION_CONFLICT"' \
    'stale Box version is rejected before selection changes'

# Seed only this isolated guest with the prerequisites for 1-5. The actual
# StartStageRun and CompleteStage commands below still validate the server
# state, create the run, enforce the run clock, settle rewards, and derive the
# StageClear skin unlock in their own DynamoDB transactions.
task_stage_key="$(jq -cn --arg playerId "$task_player_id" '{
    pk: {S: ("player#" + $playerId)},
    sk: {S: "stage-state"}
}')"
task_seeded_stage_records="$(jq -cn '
    [range(1; 5) | {
        M: {
            stageNumber: {N: "1"},
            stageLevel: {N: (. | tostring)},
            cleared: {BOOL: true},
            rewardBoxes: {L: [
                {M: {boxIndex: {N: "1"}, unlocked: {BOOL: true}, claimed: {BOOL: false}}},
                {M: {boxIndex: {N: "2"}, unlocked: {BOOL: true}, claimed: {BOOL: false}}},
                {M: {boxIndex: {N: "3"}, unlocked: {BOOL: true}, claimed: {BOOL: false}}}
            ]}
        }
    }]')"
task_stage_values="$(jq -cn \
    --argjson stages "$task_seeded_stage_records" \
    --arg contentVersion "$task_stage_content_version" \
    --argjson updatedAt "$(date +%s)" \
    '{
        ":stages": {L: $stages},
        ":updatedAt": {N: ($updatedAt | tostring)},
        ":version": {N: "1"},
        ":migrationVersion": {S: "legacy-stage-progress-v1"},
        ":contentVersion": {S: $contentVersion}
    }')"
aws dynamodb update-item \
    --table-name "$task_table_name" \
    --key "$task_stage_key" \
    --update-expression 'SET #stages = :stages, updatedAt = :updatedAt' \
    --condition-expression 'version = :version AND migrationVersion = :migrationVersion AND contentVersion = :contentVersion' \
    --expression-attribute-names '{"#stages":"stages"}' \
    --expression-attribute-values "$task_stage_values" \
    --region "$task_region" \
    --profile "$task_profile" \
    --output json >/dev/null
printf 'PASS: seeded only the isolated guest stage prerequisites for StageClear Box coverage\n'

task_start_stage_file="$task_tmp_dir/start-stage-1-5.json"
task_start_stage_body="$(jq -cn \
    --arg requestId "$(task_uuid)" \
    --arg contentVersion "$task_stage_content_version" \
    '{
        requestId: $requestId,
        command: "StartStageRun",
        contentVersion: $contentVersion,
        expectedStageVersion: 1,
        payload: {stageNumber: 1, stageLevel: 5}
    }')"
task_status="$(task_api_request POST /commands "$task_start_stage_body" "$task_start_stage_file")"
task_expect_status "$task_status" 200 'server Stage 1-5 run start'
task_expect_json "$task_start_stage_file" \
    '.includesStages == true and .stages.version == 2 and .includesActiveStageRun == true and .activeStageRun.stageNumber == 1 and .activeStageRun.stageLevel == 5' \
    'server validates seeded prerequisites and issues the stage run'
task_stage_run_id="$(jq -r '.activeStageRun.runId // empty' "$task_start_stage_file")"
[[ -n "$task_stage_run_id" ]] || task_fail 'The server did not return a stage run ID.'

task_stage_run_key="$(jq -cn --arg playerId "$task_player_id" '{
    pk: {S: ("player#" + $playerId)},
    sk: {S: "stage-run"}
}')"
task_stage_run_values="$(jq -cn \
    --arg runId "$task_stage_run_id" \
    --argjson minimumCompleteAt "$(( $(date +%s) - 1 ))" \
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
printf 'PASS: advanced only the isolated stage-run clock for settlement coverage\n'

task_complete_stage_file="$task_tmp_dir/complete-stage-1-5.json"
task_complete_stage_body="$(jq -cn \
    --arg requestId "$(task_uuid)" \
    --arg contentVersion "$task_stage_content_version" \
    --arg runId "$task_stage_run_id" \
    '{
        requestId: $requestId,
        command: "CompleteStage",
        contentVersion: $contentVersion,
        expectedWalletVersion: 10,
        expectedSkillVersion: 1,
        expectedStageVersion: 2,
        expectedBoxVersion: 11,
        expectedResourceVersion: 1,
        payload: {runId: $runId, healthPermille: 1000}
    }')"
task_status="$(task_api_request POST /commands "$task_complete_stage_body" "$task_complete_stage_file")"
task_expect_status "$task_status" 200 'server Stage 1-5 completion'
task_expect_json "$task_complete_stage_file" \
    '.includesWallet == true and .wallet.version == 11 and .wallet.gold == 37900 and .includesResources == true and .resources.version == 1 and .includesSkills == true and .skills.version == 1 and .includesStages == true and .stages.version == 3 and .includesBox == true and .box.version == 12 and .box.level == 10 and .box.selectedSkinId == "4003" and ([.box.skins[] | select(.skinId == "4001" and .isUnlocked == true)] | length == 1) and .includesActiveStageRun == true and .activeStageRun == null' \
    'CompleteStage atomically settles rewards and unlocks the StageClear Box skin'

task_final_economy_file="$task_tmp_dir/economy-final.json"
task_status="$(task_api_request GET /economy '' "$task_final_economy_file")"
task_expect_status "$task_status" 200 'final Box economy snapshot'
task_expect_json "$task_final_economy_file" \
    '.wallet.version == 11 and .wallet.gold == 37900 and .resources.version == 1 and .resources.normalKey == 0 and .resources.epicKey == 0 and .resources.dungeonKey == 1 and .resources.energy == 30 and .stages.version == 3 and ([.stages.stages[] | select(.stageNumber == 1 and .stageLevel == 5 and .cleared == true)] | length == 1) and .box.version == 12 and .box.level == 10 and .box.selectedSkinId == "4003" and ([.box.skins[] | select(.skinId == "4001" and .isUnlocked == true)] | length == 1) and ([.box.skins[] | select(.skinId == "4003" and .isUnlocked == true)] | length == 1)' \
    'final BOX_STATE persists only the server-confirmed changes'

printf 'SUCCESS: isolated guest BOX_STATE command verification completed. The generated remote test record remains in dev for audit.\n'
