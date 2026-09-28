#!/usr/bin/env bash

set -euo pipefail

task_script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_infrastructure_dir="$(cd "$task_script_dir/.." && pwd)"
task_repository_dir="$(cd "$task_infrastructure_dir/.." && pwd)"
task_portal_dir="$task_repository_dir/AdminPortal"
task_environment="${PROJECT_S_ENVIRONMENT:-dev}"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_edge_region="us-east-1"
task_profile="${PROJECT_S_AWS_PROFILE:-}"
task_artifact_bucket="${PROJECT_S_ADMIN_ARTIFACT_BUCKET:-}"
task_game_stack="${PROJECT_S_GAME_STACK:-project-s-${task_environment}-guest-crud}"
task_control_stack="${PROJECT_S_CONTROL_STACK:-project-s-${task_environment}-admin-control-plane}"
task_edge_stack="${PROJECT_S_ADMIN_EDGE_STACK:-project-s-${task_environment}-admin-edge}"
task_portal_stack="${PROJECT_S_ADMIN_PORTAL_STACK:-project-s-${task_environment}-admin-portal}"

if [[ -z "$task_artifact_bucket" ]]; then
    printf 'ERROR: PROJECT_S_ADMIN_ARTIFACT_BUCKET is required.\n' >&2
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

stack_output() {
    local task_stack_name="$1"
    local task_output_key="$2"
    local task_output_region="$3"
    "${task_aws[@]}" cloudformation describe-stacks \
        --stack-name "$task_stack_name" \
        --region "$task_output_region" \
        --query "Stacks[0].Outputs[?OutputKey=='${task_output_key}'].OutputValue | [0]" \
        --output text
}

bash "$task_script_dir/package_admin_api.sh"
task_api_zip="$task_infrastructure_dir/admin-api/dist/admin-api.zip"
task_api_hash="$(shasum -a 256 "$task_api_zip" | awk '{print $1}')"
task_api_key="project-s/${task_environment}/admin-api/${task_api_hash}.zip"
"${task_aws[@]}" s3 cp "$task_api_zip" "s3://${task_artifact_bucket}/${task_api_key}" \
    --region "$task_region" \
    --only-show-errors

"${task_aws[@]}" cloudformation deploy \
    --stack-name "$task_edge_stack" \
    --template-file "$task_infrastructure_dir/cloudformation/project-s-admin-edge.yml" \
    --parameter-overrides EnvironmentName="$task_environment" \
    --region "$task_edge_region" \
    --no-fail-on-empty-changeset

task_web_acl_arn="$(stack_output "$task_edge_stack" AdminWebAclArn "$task_edge_region")"
task_player_table="$(stack_output "$task_game_stack" PlayerStateTableName "$task_region")"
task_player_arn="$("${task_aws[@]}" dynamodb describe-table --table-name "$task_player_table" --region "$task_region" --query 'Table.TableArn' --output text)"
task_service_table="$(stack_output "$task_control_stack" ServiceControlTableName "$task_region")"
task_service_arn="$(stack_output "$task_control_stack" ServiceControlTableArn "$task_region")"
task_directory_table="$(stack_output "$task_control_stack" UserDirectoryTableName "$task_region")"
task_directory_arn="$(stack_output "$task_control_stack" UserDirectoryTableArn "$task_region")"
task_audit_table="$(stack_output "$task_control_stack" AdminAuditTableName "$task_region")"
task_audit_arn="$(stack_output "$task_control_stack" AdminAuditTableArn "$task_region")"

"${task_aws[@]}" cloudformation deploy \
    --stack-name "$task_portal_stack" \
    --template-file "$task_infrastructure_dir/cloudformation/project-s-admin-portal.yml" \
    --parameter-overrides \
        EnvironmentName="$task_environment" \
        AdminApiCodeBucket="$task_artifact_bucket" \
        AdminApiCodeKey="$task_api_key" \
        AdminWebAclArn="$task_web_acl_arn" \
        PlayerStateTableName="$task_player_table" \
        PlayerStateTableArn="$task_player_arn" \
        ServiceControlTableName="$task_service_table" \
        ServiceControlTableArn="$task_service_arn" \
        UserDirectoryTableName="$task_directory_table" \
        UserDirectoryTableArn="$task_directory_arn" \
        AdminAuditTableName="$task_audit_table" \
        AdminAuditTableArn="$task_audit_arn" \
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
    --region "$task_region" >/dev/null

printf 'AdminPortal deployed: %s\n' "$task_portal_url"
