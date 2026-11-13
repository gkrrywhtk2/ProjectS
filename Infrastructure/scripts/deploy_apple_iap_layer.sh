#!/usr/bin/env bash
set -euo pipefail
task_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_root="$(cd "$task_dir/.." && pwd)"
task_profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_environment="${PROJECT_S_ENVIRONMENT:-dev}"
task_account="${PROJECT_S_EXPECTED_ACCOUNT_ID:?Expected account is required}"
task_bucket="${PROJECT_S_CLOUDFORMATION_BUCKET:?Artifact bucket is required}"
if [[ "$task_environment" != dev || ! "$task_account" =~ ^[0-9]{12}$ ]]; then
    printf 'Apple sandbox verification may only be deployed to the development environment.\n' >&2
    exit 1
fi
task_aws=(aws --profile "$task_profile" --region "$task_region")
if [[ "$("${task_aws[@]}" sts get-caller-identity --query Account --output text)" != "$task_account" ]]; then
    printf 'AWS account mismatch.\n' >&2
    exit 1
fi
"${PROJECT_S_PYTHON:-python3}" "$task_dir/package_apple_iap.py"
task_zip="$task_root/apple-iap/dist/apple-iap-layer.zip"
task_hash="$(shasum -a 256 "$task_zip" | awk '{print $1}')"
task_key="project-s/dev/apple-iap/$task_hash.zip"
"${task_aws[@]}" s3 cp "$task_zip" "s3://$task_bucket/$task_key" --only-show-errors
"${task_aws[@]}" cloudformation deploy --stack-name project-s-dev-apple-iap-layer \
    --template-file "$task_root/cloudformation/project-s-apple-iap-layer.yml" \
    --parameter-overrides CodeBucket="$task_bucket" CodeKey="$task_key" --no-fail-on-empty-changeset
