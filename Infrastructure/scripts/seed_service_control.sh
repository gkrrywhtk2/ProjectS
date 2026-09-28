#!/usr/bin/env bash

set -euo pipefail

task_profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_environment="${PROJECT_S_ENVIRONMENT:-dev}"
task_table_name="${PROJECT_S_SERVICE_CONTROL_TABLE_NAME:-project-s-${task_environment}-service-control}"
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

jq -n \
    --argjson now "$task_now" \
    '{
      pk: {S: "SERVICE_CONTROL"},
      sk: {S: "CURRENT"},
      version: {N: "1"},
      mode: {S: "OPEN"},
      message: {M: {ko: {S: ""}, en: {S: ""}}},
      retryAfterSeconds: {N: "300"},
      minimumClientBuilds: {M: {
        iOS: {M: {minimumVersion: {S: "1.0.0"}, minimumBuild: {N: "1"}, storeUrl: {S: ""}}},
        Android: {M: {minimumVersion: {S: "1.0.0"}, minimumBuild: {N: "1"}, storeUrl: {S: ""}}},
        macOS: {M: {minimumVersion: {S: "1.0.0"}, minimumBuild: {N: "1"}, storeUrl: {S: ""}}}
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
