#!/usr/bin/env bash

set -euo pipefail

task_script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_infrastructure_dir="$(cd "$task_script_dir/.." && pwd)"
task_portal_dir="$(cd "$task_infrastructure_dir/../AdminPortal" && pwd)"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
task_expected_account_id="${PROJECT_S_EXPECTED_ACCOUNT_ID:-}"
task_stack="project-s-dev-admin-portal"
task_check_only=false

if [[ "${1:-}" == "--check" && "$#" -eq 1 ]]; then
    task_check_only=true
elif [[ "$#" -ne 0 ]]; then
    printf 'Usage: %s [--check]\n' "$0" >&2
    exit 1
fi

if [[ ! "$task_expected_account_id" =~ ^[0-9]{12}$ ]]; then
    printf 'ERROR: PROJECT_S_EXPECTED_ACCOUNT_ID must be the 12-digit AWS account ID.\n' >&2
    exit 1
fi
for task_command in aws jq npm; do
    command -v "$task_command" >/dev/null 2>&1 || {
        printf 'ERROR: %s is required.\n' "$task_command" >&2
        exit 1
    }
done

task_aws=(aws --profile "$task_profile")
task_actual_account_id="$("${task_aws[@]}" sts get-caller-identity --query Account --output text)"
if [[ "$task_actual_account_id" != "$task_expected_account_id" ]]; then
    printf 'ERROR: AWS account %s does not match expected %s.\n' "$task_actual_account_id" "$task_expected_account_id" >&2
    exit 1
fi

stack_parameter() {
    local task_key="$1"
    "${task_aws[@]}" cloudformation describe-stacks \
        --stack-name "$task_stack" --region "$task_region" \
        --query "Stacks[0].Parameters[?ParameterKey=='${task_key}'].ParameterValue | [0]" \
        --output text
}

stack_output() {
    local task_key="$1"
    local task_value
    task_value="$("${task_aws[@]}" cloudformation describe-stacks \
        --stack-name "$task_stack" --region "$task_region" \
        --query "Stacks[0].Outputs[?OutputKey=='${task_key}'].OutputValue | [0]" \
        --output text)"
    if [[ -z "$task_value" || "$task_value" == "None" ]]; then
        printf 'ERROR: %s is missing from %s.\n' "$task_key" "$task_stack" >&2
        return 1
    fi
    printf '%s' "$task_value"
}

task_stack_status="$("${task_aws[@]}" cloudformation describe-stacks \
    --stack-name "$task_stack" --region "$task_region" \
    --query 'Stacks[0].StackStatus' --output text)"
if [[ "$task_stack_status" != "CREATE_COMPLETE" && "$task_stack_status" != "UPDATE_COMPLETE" ]]; then
    printf 'ERROR: portal stack is not ready for a UI update (%s).\n' "$task_stack_status" >&2
    exit 1
fi

task_expected_table_arn="arn:aws:dynamodb:${task_region}:${task_expected_account_id}:table"
if [[ "$(stack_parameter EnvironmentName)" != "dev" \
    || "$(stack_parameter PlayerStateTableName)" != "project-s-dev-player-state" \
    || "$(stack_parameter PlayerStateTableArn)" != "${task_expected_table_arn}/project-s-dev-player-state" \
    || "$(stack_parameter ServiceControlTableName)" != "project-s-dev-service-control" \
    || "$(stack_parameter ServiceControlTableArn)" != "${task_expected_table_arn}/project-s-dev-service-control" \
    || "$(stack_parameter UserDirectoryTableName)" != "project-s-dev-user-directory" \
    || "$(stack_parameter UserDirectoryTableArn)" != "${task_expected_table_arn}/project-s-dev-user-directory" \
    || "$(stack_parameter AdminAuditTableName)" != "project-s-dev-admin-audit" \
    || "$(stack_parameter AdminAuditTableArn)" != "${task_expected_table_arn}/project-s-dev-admin-audit" ]]; then
    printf 'ERROR: the existing portal stack is not restricted to the expected dev tables.\n' >&2
    exit 1
fi

task_api_url="$(stack_output AdminApiBaseUrl)"
task_portal_url="$(stack_output AdminPortalUrl)"
task_portal_bucket="$(stack_output AdminPortalBucketName)"
task_distribution_id="$(stack_output AdminPortalDistributionId)"
task_user_pool="$(stack_output AdminUserPoolId)"
task_client_id="$(stack_output AdminUserPoolClientId)"
task_hosted_domain="$(stack_output AdminHostedUiDomain)"
task_live_table_copy="$(stack_parameter EnableLiveTableCopy)"
task_live_service_toggle="$(stack_parameter EnableLiveServiceToggle)"
task_live_mail="$(stack_parameter EnableLiveMail)"
if [[ "$task_live_table_copy" != true ]]; then task_live_table_copy=false; fi
if [[ "$task_live_service_toggle" != true ]]; then task_live_service_toggle=false; fi
if [[ "$task_live_mail" != true ]]; then task_live_mail=false; fi
task_live_read_only="$(stack_parameter EnableLiveAdminReadOnly)"
if [[ "$task_live_read_only" == "None" ]]; then task_live_read_only=false; fi
if [[ "$task_live_read_only" != true && "$task_live_read_only" != false ]]; then
    printf 'ERROR: unexpected live read-only portal configuration.\n' >&2
    exit 1
fi
task_distribution_domain="$("${task_aws[@]}" cloudfront get-distribution \
    --id "$task_distribution_id" --query Distribution.DomainName --output text)"
if [[ "$task_portal_url" != "https://${task_distribution_domain}" ]]; then
    printf 'ERROR: CloudFront distribution does not match portal stack output.\n' >&2
    exit 1
fi
if "$task_check_only"; then
    printf 'Ready to update dev-only AdminPortal UI: %s (bucket: %s, distribution: %s)\n' \
        "$task_portal_url" "$task_portal_bucket" "$task_distribution_id"
    exit 0
fi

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
    --argjson liveReadOnly "$task_live_read_only" \
    --argjson liveTableCopy "$task_live_table_copy" \
    --argjson liveServiceToggle "$task_live_service_toggle" \
    --argjson liveMail "$task_live_mail" \
    '{apiBaseUrl:$apiBaseUrl,cognitoDomain:$cognitoDomain,clientId:$clientId,userPoolId:$userPoolId,region:$region,redirectUri:$redirectUri,logoutUri:$logoutUri,portalMode:(if $liveReadOnly then "shared" else "dev-only" end),liveReadOnly:$liveReadOnly,liveTableCopy:$liveTableCopy,liveServiceToggle:$liveServiceToggle,liveMail:$liveMail}' \
    > "$task_portal_dir/dist/runtime-config.json"

"${task_aws[@]}" s3 sync "$task_portal_dir/dist" "s3://${task_portal_bucket}" \
    --exclude index.html --exclude runtime-config.json \
    --cache-control 'public,max-age=31536000,immutable' \
    --region "$task_region" --only-show-errors
"${task_aws[@]}" s3 cp "$task_portal_dir/dist/runtime-config.json" "s3://${task_portal_bucket}/runtime-config.json" \
    --cache-control 'no-store,max-age=0' --content-type 'application/json' \
    --region "$task_region" --only-show-errors
"${task_aws[@]}" s3 cp "$task_portal_dir/dist/index.html" "s3://${task_portal_bucket}/index.html" \
    --cache-control 'no-store,max-age=0' --content-type 'text/html' \
    --region "$task_region" --only-show-errors
"${task_aws[@]}" cloudfront create-invalidation \
    --distribution-id "$task_distribution_id" --paths '/*' >/dev/null

printf 'AdminPortal UI deployed: %s (live read-only: %s)\n' "$task_portal_url" "$task_live_read_only"
