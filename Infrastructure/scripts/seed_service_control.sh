#!/usr/bin/env bash

set -euo pipefail

task_profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_environment="${PROJECT_S_ENVIRONMENT:-dev}"
task_expected_account_id="${PROJECT_S_EXPECTED_ACCOUNT_ID:-}"
task_table_name="project-s-${task_environment}-service-control"
task_initial_mode="OPEN"
task_minimum_version="0.1.0"
if [[ "$task_environment" == "live" ]]; then
    task_initial_mode="HARD_MAINTENANCE"
    task_minimum_version="1.0.0"
fi
task_now="$(date +%s)"
task_tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/project-s-service-control.XXXXXX")"
task_item_file="${task_tmp_dir}/service-control.json"

task_cleanup() {
    rm -rf -- "$task_tmp_dir"
}
trap task_cleanup EXIT

command -v aws >/dev/null 2>&1 || {
    printf 'ERROR: aws CLI is required.\n' >&2
    exit 1
}
command -v jq >/dev/null 2>&1 || {
    printf 'ERROR: jq is required.\n' >&2
    exit 1
}

if [[ "$task_environment" != "dev" && "$task_environment" != "live" ]]; then
    printf 'ERROR: PROJECT_S_ENVIRONMENT must be dev or live.\n' >&2
    exit 1
fi
if [[ -n "${PROJECT_S_SERVICE_CONTROL_TABLE_NAME:-}" \
    && "${PROJECT_S_SERVICE_CONTROL_TABLE_NAME}" != "$task_table_name" ]]; then
    printf 'ERROR: ServiceControl table must match the selected environment (%s).\n' "$task_table_name" >&2
    exit 1
fi
if [[ ! "$task_expected_account_id" =~ ^[0-9]{12}$ ]]; then
    printf 'ERROR: PROJECT_S_EXPECTED_ACCOUNT_ID must be the 12-digit AWS account ID before seeding ServiceControl.\n' >&2
    exit 1
fi
task_actual_account_id="$(aws sts get-caller-identity \
    --region "$task_region" \
    --profile "$task_profile" \
    --query Account \
    --output text)"
if [[ "$task_actual_account_id" != "$task_expected_account_id" ]]; then
    printf 'ERROR: AWS credentials resolve to account %s, expected %s.\n' "$task_actual_account_id" "$task_expected_account_id" >&2
    exit 1
fi

jq -n \
    --argjson now "$task_now" \
    --arg initialMode "$task_initial_mode" \
    --arg minimumVersion "$task_minimum_version" \
    '{
      pk: {S: "SERVICE_CONTROL"},
      sk: {S: "CURRENT"},
      version: {N: "1"},
      mode: {S: $initialMode},
      message: {M: {ko: {S: ""}, en: {S: ""}}},
      retryAfterSeconds: {N: "300"},
      minimumClientBuilds: {M: {
        iOS: {M: {minimumVersion: {S: $minimumVersion}, minimumBuild: {N: "1"}, storeUrl: {S: ""}}},
        Android: {M: {minimumVersion: {S: $minimumVersion}, minimumBuild: {N: "1"}, storeUrl: {S: ""}}},
        macOS: {M: {minimumVersion: {S: $minimumVersion}, minimumBuild: {N: "1"}, storeUrl: {S: ""}}}
      }},
      settlementGraceEndsAt: {NULL: true},
      updatedAt: {N: ($now | tostring)},
      updatedBy: {S: "control-plane-bootstrap"},
      reason: {S: "initial state"}
    }' > "$task_item_file"

task_existing_item="$(aws dynamodb get-item \
    --table-name "$task_table_name" \
    --key '{"pk":{"S":"SERVICE_CONTROL"},"sk":{"S":"CURRENT"}}' \
    --consistent-read \
    --projection-expression 'pk' \
    --region "$task_region" \
    --profile "$task_profile" \
    --output json)"
if jq -e '.Item.pk.S == "SERVICE_CONTROL"' <<< "$task_existing_item" >/dev/null; then
    printf '%s already contains SERVICE_CONTROL/CURRENT; left it unchanged.\n' "$task_table_name"
    exit 0
fi

if aws dynamodb put-item \
    --table-name "$task_table_name" \
    --item "file://${task_item_file}" \
    --condition-expression 'attribute_not_exists(pk)' \
    --region "$task_region" \
    --profile "$task_profile"; then
    printf 'Seeded %s with SERVICE_CONTROL/CURRENT version 1.\n' "$task_table_name"
else
    printf 'ServiceControl seed was not written. The row may already exist; it was not overwritten.\n' >&2
    exit 1
fi
