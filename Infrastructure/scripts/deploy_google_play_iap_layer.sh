#!/usr/bin/env bash
set -euo pipefail

task_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_infrastructure="$(cd "$task_dir/.." && pwd)"
task_profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_environment="${PROJECT_S_ENVIRONMENT:-dev}"
task_account="${PROJECT_S_EXPECTED_ACCOUNT_ID:?Expected AWS account is required}"
task_bucket="${PROJECT_S_CLOUDFORMATION_BUCKET:?Artifact bucket is required}"
task_python="${PROJECT_S_PYTHON:-python3}"
if [[ "$task_environment" != dev || ! "$task_account" =~ ^[0-9]{12}$ ]]; then
    printf 'Google Play test verification may only be deployed to the development environment.\n' >&2
    exit 1
fi
task_aws=(aws --profile "$task_profile" --region "$task_region")
if [[ "$("${task_aws[@]}" sts get-caller-identity --query Account --output text)" != "$task_account" ]]; then
    printf 'AWS account mismatch.\n' >&2
    exit 1
fi
task_work="$(mktemp -d)"
trap 'rm -rf "$task_work"' EXIT
task_zip="${PROJECT_S_CANDIDATE_GOOGLE_IAP_ZIP:-}"
task_expected_hash="${PROJECT_S_EXPECTED_GOOGLE_IAP_SHA256:-}"
if [[ -n "$task_zip" || -n "$task_expected_hash" ]]; then
    if [[ ! -f "$task_zip" || ! "$task_expected_hash" =~ ^[0-9a-f]{64}$ ]]; then
        printf 'A Google IAP candidate archive and its SHA-256 are both required.\n' >&2
        exit 1
    fi
else
    task_zip="$task_work/google-play-iap-layer.zip"
    "$task_python" "$task_dir/package_google_play_iap.py" --output "$task_zip"
fi
task_hash="$(shasum -a 256 "$task_zip" | awk '{print $1}')"
if [[ -n "$task_expected_hash" && "$task_hash" != "$task_expected_hash" ]]; then
    printf 'Google IAP candidate archive hash mismatch.\n' >&2
    exit 1
fi
task_key="project-s/dev/google-play-iap/$task_hash.zip"
"${task_aws[@]}" s3 cp "$task_zip" "s3://$task_bucket/$task_key" --only-show-errors
"${task_aws[@]}" cloudformation deploy --stack-name project-s-dev-google-play-iap-layer \
    --template-file "$task_infrastructure/cloudformation/project-s-google-play-iap-layer.yml" \
    --parameter-overrides CodeBucket="$task_bucket" CodeKey="$task_key" --no-fail-on-empty-changeset
