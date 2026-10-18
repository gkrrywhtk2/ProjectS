#!/usr/bin/env bash

set -euo pipefail

task_script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_infrastructure_dir="$(cd "$task_script_dir/.." && pwd)"
task_repository_dir="$(cd "$task_infrastructure_dir/.." && pwd)"
task_portal_dir="$task_repository_dir/AdminPortal"
task_environment="ops"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_edge_region="us-east-1"
task_profile="${PROJECT_S_AWS_PROFILE:-}"
task_expected_account_id="${PROJECT_S_EXPECTED_ACCOUNT_ID:-}"
task_artifact_bucket="${PROJECT_S_ADMIN_ARTIFACT_BUCKET:-}"
task_dev_game_stack="project-s-dev-guest-crud"
task_dev_control_stack="project-s-dev-admin-control-plane"
task_live_game_stack="project-s-live-guest-crud"
task_live_control_stack="project-s-live-admin-control-plane"
task_edge_stack="project-s-dev-admin-edge"
task_portal_stack="project-s-ops-admin-portal"

if [[ -z "$task_artifact_bucket" ]]; then
    printf 'ERROR: PROJECT_S_ADMIN_ARTIFACT_BUCKET is required.\n' >&2
    exit 1
fi
if [[ ! "$task_expected_account_id" =~ ^[0-9]{12}$ ]]; then
    printf 'ERROR: PROJECT_S_EXPECTED_ACCOUNT_ID must be the 12-digit AWS account ID before deploying the shared dev/live portal.\n' >&2
    exit 1
fi

for task_command in aws jq npm zip shasum; do
    command -v "$task_command" >/dev/null 2>&1 || {
        printf 'ERROR: %s is required.\n' "$task_command" >&2
        exit 1
    }
done

task_aws=(aws)
if [[ -n "$task_profile" ]]; then
    task_aws+=(--profile "$task_profile")
fi

task_actual_account_id="$("${task_aws[@]}" sts get-caller-identity --query Account --output text)"
if [[ "$task_actual_account_id" != "$task_expected_account_id" ]]; then
    printf 'ERROR: AWS credentials resolve to account %s, expected %s.\n' "$task_actual_account_id" "$task_expected_account_id" >&2
    exit 1
fi

stack_output() {
    local task_stack_name="$1"
    local task_output_key="$2"
    local task_output_region="$3"
    local task_value
    task_value="$("${task_aws[@]}" cloudformation describe-stacks \
        --stack-name "$task_stack_name" \
        --region "$task_output_region" \
        --query "Stacks[0].Outputs[?OutputKey=='${task_output_key}'].OutputValue | [0]" \
        --output text)"
    if [[ -z "$task_value" || "$task_value" == "None" ]]; then
        printf 'ERROR: stack %s has no output named %s.\n' "$task_stack_name" "$task_output_key" >&2
        return 1
    fi
    printf '%s' "$task_value"
}

table_arn() {
    local task_table_name="$1"
    "${task_aws[@]}" dynamodb describe-table \
        --table-name "$task_table_name" \
        --region "$task_region" \
        --query 'Table.TableArn' \
        --output text
}

# Resolve both environments before changing the shared portal stack.
task_dev_player_table="$(stack_output "$task_dev_game_stack" PlayerStateTableName "$task_region")"
task_dev_player_arn="$(table_arn "$task_dev_player_table")"
task_dev_service_table="$(stack_output "$task_dev_control_stack" ServiceControlTableName "$task_region")"
task_dev_service_arn="$(stack_output "$task_dev_control_stack" ServiceControlTableArn "$task_region")"
task_dev_directory_table="$(stack_output "$task_dev_control_stack" UserDirectoryTableName "$task_region")"
task_dev_directory_arn="$(stack_output "$task_dev_control_stack" UserDirectoryTableArn "$task_region")"
task_dev_audit_table="$(stack_output "$task_dev_control_stack" AdminAuditTableName "$task_region")"
task_dev_audit_arn="$(stack_output "$task_dev_control_stack" AdminAuditTableArn "$task_region")"
task_live_player_table="$(stack_output "$task_live_game_stack" PlayerStateTableName "$task_region")"
task_live_player_arn="$(table_arn "$task_live_player_table")"
task_live_service_table="$(stack_output "$task_live_control_stack" ServiceControlTableName "$task_region")"
task_live_service_arn="$(stack_output "$task_live_control_stack" ServiceControlTableArn "$task_region")"
task_live_directory_table="$(stack_output "$task_live_control_stack" UserDirectoryTableName "$task_region")"
task_live_directory_arn="$(stack_output "$task_live_control_stack" UserDirectoryTableArn "$task_region")"
task_live_audit_table="$(stack_output "$task_live_control_stack" AdminAuditTableName "$task_region")"
task_live_audit_arn="$(stack_output "$task_live_control_stack" AdminAuditTableArn "$task_region")"
if [[ "$task_dev_player_table" != "project-s-dev-player-state" \
    || "$task_dev_service_table" != "project-s-dev-service-control" \
    || "$task_dev_directory_table" != "project-s-dev-user-directory" \
    || "$task_dev_audit_table" != "project-s-dev-admin-audit" \
    || "$task_live_player_table" != "project-s-live-player-state" \
    || "$task_live_service_table" != "project-s-live-service-control" \
    || "$task_live_directory_table" != "project-s-live-user-directory" \
    || "$task_live_audit_table" != "project-s-live-admin-audit" ]]; then
    printf 'ERROR: one or more game/control-plane outputs do not match their dev/live stack names.\n' >&2
    exit 1
fi

task_boss_layer="$("${task_aws[@]}" cloudformation describe-stacks \
    --stack-name project-s-dev-boss-season-domain --region "$task_region" \
    --query "Stacks[0].Outputs[?OutputKey=='BossSeasonDomainLayerArn'].OutputValue | [0]" --output text)"
if [[ "$task_boss_layer" != arn:*:lambda:*:layer:* ]]; then
    printf 'ERROR: deploy the boss season domain layer first.\n' >&2
    exit 1
fi
task_live_boss_layer="$(stack_output project-s-live-boss-season-domain BossSeasonDomainLayerArn "$task_region")"
PROJECT_S_AWS_PROFILE="$task_profile" PROJECT_S_AWS_REGION="$task_region" \
    bash "$task_script_dir/verify_boss_layers.sh" "$task_boss_layer" "$task_live_boss_layer"

bash "$task_script_dir/package_admin_api.sh"
task_api_zip="$task_infrastructure_dir/admin-api/dist/admin-api.zip"
task_api_hash="$(shasum -a 256 "$task_api_zip" | awk '{print $1}')"
task_api_key="project-s/ops/admin-api/${task_api_hash}.zip"
"${task_aws[@]}" s3 cp "$task_api_zip" "s3://${task_artifact_bucket}/${task_api_key}" \
    --region "$task_region" \
    --only-show-errors

"${task_aws[@]}" cloudformation deploy \
    --stack-name "$task_edge_stack" \
    --template-file "$task_infrastructure_dir/cloudformation/project-s-admin-edge.yml" \
    --parameter-overrides EnvironmentName=dev \
    --region "$task_edge_region" \
    --no-fail-on-empty-changeset

task_web_acl_arn="$(stack_output "$task_edge_stack" AdminWebAclArn "$task_edge_region")"
"${task_aws[@]}" cloudformation deploy \
    --stack-name "$task_portal_stack" \
    --template-file "$task_infrastructure_dir/cloudformation/project-s-admin-portal.yml" \
    --parameter-overrides \
        EnvironmentName=ops \
        AdminApiCodeBucket="$task_artifact_bucket" \
        BossSeasonDomainLayerArn="$task_boss_layer" \
        AdminApiCodeKey="$task_api_key" \
        AdminWebAclArn="$task_web_acl_arn" \
        DevPlayerStateTableName="$task_dev_player_table" \
        DevPlayerStateTableArn="$task_dev_player_arn" \
        DevServiceControlTableName="$task_dev_service_table" \
        DevServiceControlTableArn="$task_dev_service_arn" \
        DevUserDirectoryTableName="$task_dev_directory_table" \
        DevUserDirectoryTableArn="$task_dev_directory_arn" \
        DevAdminAuditTableName="$task_dev_audit_table" \
        DevAdminAuditTableArn="$task_dev_audit_arn" \
        LivePlayerStateTableName="$task_live_player_table" \
        LivePlayerStateTableArn="$task_live_player_arn" \
        LiveServiceControlTableName="$task_live_service_table" \
        LiveServiceControlTableArn="$task_live_service_arn" \
        LiveUserDirectoryTableName="$task_live_directory_table" \
        LiveUserDirectoryTableArn="$task_live_directory_arn" \
        LiveAdminAuditTableName="$task_live_audit_table" \
        LiveAdminAuditTableArn="$task_live_audit_arn" \
    --capabilities CAPABILITY_NAMED_IAM \
    --region "$task_region" \
    --no-fail-on-empty-changeset

task_api_url="$(stack_output "$task_portal_stack" AdminApiBaseUrl "$task_region")"
task_portal_url="$(stack_output "$task_portal_stack" AdminPortalUrl "$task_region")"
task_portal_bucket="$(stack_output "$task_portal_stack" AdminPortalBucketName "$task_region")"
task_distribution_id="$(stack_output "$task_portal_stack" AdminPortalDistributionId "$task_region")"
task_user_pool="$(stack_output "$task_portal_stack" AdminUserPoolId "$task_region")"
task_client_id="$(stack_output "$task_portal_stack" AdminUserPoolClientId "$task_region")"
task_hosted_domain="$(stack_output "$task_portal_stack" AdminHostedUiDomain "$task_region")"

(
    cd "$task_portal_dir"
    npm ci
    npm run build
)

jq -n \
    --arg apiBaseUrl "$task_api_url" \
    --arg cognitoDomain "$task_hosted_domain" \
    --arg clientId "$task_client_id" \
    --arg userPoolId "$task_user_pool" \
    --arg region "$task_region" \
    --arg redirectUri "${task_portal_url}/auth/callback" \
    --arg logoutUri "${task_portal_url}/login" \
    '{apiBaseUrl:$apiBaseUrl,cognitoDomain:$cognitoDomain,clientId:$clientId,userPoolId:$userPoolId,region:$region,redirectUri:$redirectUri,logoutUri:$logoutUri}' \
    > "$task_portal_dir/dist/runtime-config.json"

"${task_aws[@]}" s3 sync "$task_portal_dir/dist" "s3://${task_portal_bucket}" \
    --delete \
    --exclude index.html \
    --exclude runtime-config.json \
    --cache-control 'public,max-age=31536000,immutable' \
    --region "$task_region" \
    --only-show-errors
"${task_aws[@]}" s3 cp "$task_portal_dir/dist/index.html" "s3://${task_portal_bucket}/index.html" \
    --cache-control 'no-store,max-age=0' \
    --content-type 'text/html' \
    --region "$task_region" \
    --only-show-errors
"${task_aws[@]}" s3 cp "$task_portal_dir/dist/runtime-config.json" "s3://${task_portal_bucket}/runtime-config.json" \
    --cache-control 'no-store,max-age=0' \
    --content-type 'application/json' \
    --region "$task_region" \
    --only-show-errors
"${task_aws[@]}" cloudfront create-invalidation \
    --distribution-id "$task_distribution_id" \
    --paths '/*' \
    --region "$task_edge_region" >/dev/null

printf 'AdminPortal deployed: %s\n' "$task_portal_url"
