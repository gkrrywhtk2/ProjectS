#!/usr/bin/env bash

set -euo pipefail

task_script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_infrastructure_dir="$(cd "$task_script_dir/.." && pwd)"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
task_expected_account_id="${PROJECT_S_EXPECTED_ACCOUNT_ID:-}"
task_stack="project-s-dev-admin-portal"

if [[ ! "$task_expected_account_id" =~ ^[0-9]{12}$ ]]; then
    printf 'ERROR: PROJECT_S_EXPECTED_ACCOUNT_ID must be the expected 12-digit AWS account ID.\n' >&2
    exit 1
fi
for task_command in aws jq shasum zip; do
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

task_stack_status="$("${task_aws[@]}" cloudformation describe-stacks \
    --stack-name "$task_stack" --region "$task_region" \
    --query 'Stacks[0].StackStatus' --output text)"
if [[ "$task_stack_status" != "CREATE_COMPLETE" && "$task_stack_status" != "UPDATE_COMPLETE" ]]; then
    printf 'ERROR: dev admin portal stack is not ready (%s).\n' "$task_stack_status" >&2
    exit 1
fi

# The dev-named portal also controls live operations. Never replace existing
# live capabilities with defaults during an ordinary admin deployment.
source "$task_script_dir/deployment_capabilities.sh"
task_capability_json="$("${task_aws[@]}" cloudformation describe-stacks \
    --stack-name "$task_stack" --region "$task_region" \
    --query 'Stacks[0].Parameters' --output json)"
prepare_capability_parameters true "$task_capability_json" \
    EnableLiveAdminReadOnly PROJECT_S_ENABLE_LIVE_ADMIN_READ_ONLY \
    EnableLiveTableCopy PROJECT_S_ENABLE_LIVE_TABLE_COPY \
    EnableLiveServiceToggle PROJECT_S_ENABLE_LIVE_SERVICE_TOGGLE \
    EnableLiveMail PROJECT_S_ENABLE_LIVE_MAIL
task_capability_parameters=("${CAPABILITY_PARAMETERS[@]+${CAPABILITY_PARAMETERS[@]}}")

task_table_arn_prefix="arn:aws:dynamodb:${task_region}:${task_expected_account_id}:table"
for task_table in PlayerState ServiceControl UserDirectory AdminAudit; do
    case "$task_table" in
        PlayerState) task_table_suffix="player-state" ;;
        ServiceControl) task_table_suffix="service-control" ;;
        UserDirectory) task_table_suffix="user-directory" ;;
        AdminAudit) task_table_suffix="admin-audit" ;;
    esac
    task_expected_table="project-s-dev-${task_table_suffix}"
    if [[ "$(stack_parameter "${task_table}TableName")" != "$task_expected_table" \
        || "$(stack_parameter "${task_table}TableArn")" != "${task_table_arn_prefix}/${task_expected_table}" ]]; then
        printf 'ERROR: %s does not match the expected dev table.\n' "$task_table" >&2
        exit 1
    fi
done

task_artifact_bucket="$(stack_parameter AdminApiCodeBucket)"
task_web_acl_arn="$(stack_parameter AdminWebAclArn)"
if [[ -z "$task_artifact_bucket" || "$task_artifact_bucket" == "None" \
    || "$task_web_acl_arn" != arn:aws:wafv2:us-east-1:${task_expected_account_id}:global/webacl/* ]]; then
    printf 'ERROR: existing artifact bucket or Web ACL is invalid.\n' >&2
    exit 1
fi

task_boss_layer="$("${task_aws[@]}" cloudformation describe-stacks \
    --stack-name project-s-dev-boss-season-domain --region "$task_region" \
    --query "Stacks[0].Outputs[?OutputKey=='BossSeasonDomainLayerArn'].OutputValue | [0]" --output text)"
if [[ "$task_boss_layer" != arn:*:lambda:*:layer:* ]]; then
    printf 'ERROR: deploy the boss season domain layer first.\n' >&2
    exit 1
fi
PROJECT_S_AWS_PROFILE="$task_profile" PROJECT_S_AWS_REGION="$task_region" \
    bash "$task_script_dir/verify_boss_layers.sh" "$task_boss_layer"

bash "$task_script_dir/package_admin_api.sh"
task_api_zip="$task_infrastructure_dir/admin-api/dist/admin-api.zip"
task_api_hash="$(shasum -a 256 "$task_api_zip" | awk '{print $1}')"
task_api_key="project-s/dev/admin-api/${task_api_hash}.zip"
"${task_aws[@]}" s3 cp "$task_api_zip" "s3://${task_artifact_bucket}/${task_api_key}" \
    --region "$task_region" --only-show-errors

"${task_aws[@]}" cloudformation deploy \
    --stack-name "$task_stack" \
    --template-file "$task_infrastructure_dir/cloudformation/project-s-dev-admin-portal.yml" \
    --parameter-overrides \
        EnvironmentName=dev \
        AdminApiCodeBucket="$task_artifact_bucket" \
        BossSeasonDomainLayerArn="$task_boss_layer" \
        AdminApiCodeKey="$task_api_key" \
        AdminWebAclArn="$task_web_acl_arn" \
        PlayerStateTableName="$(stack_parameter PlayerStateTableName)" \
        PlayerStateTableArn="$(stack_parameter PlayerStateTableArn)" \
        ServiceControlTableName="$(stack_parameter ServiceControlTableName)" \
        ServiceControlTableArn="$(stack_parameter ServiceControlTableArn)" \
        UserDirectoryTableName="$(stack_parameter UserDirectoryTableName)" \
        UserDirectoryTableArn="$(stack_parameter UserDirectoryTableArn)" \
        AdminAuditTableName="$(stack_parameter AdminAuditTableName)" \
        AdminAuditTableArn="$(stack_parameter AdminAuditTableArn)" \
        ${task_capability_parameters[@]+"${task_capability_parameters[@]}"} \
    --capabilities CAPABILITY_NAMED_IAM \
    --region "$task_region" \
    --no-fail-on-empty-changeset

PROJECT_S_EXPECTED_ACCOUNT_ID="$task_expected_account_id" \
PROJECT_S_AWS_PROFILE="$task_profile" \
PROJECT_S_AWS_REGION="$task_region" \
    bash "$task_script_dir/deploy_dev_admin_portal_ui.sh"
