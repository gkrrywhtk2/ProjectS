#!/usr/bin/env bash
# Deploy only the inert live dependency layer; this does not enable checkout.
set -euo pipefail
task_script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_infra="$(cd "$task_script_dir/.." && pwd)"
task_profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_env="${PROJECT_S_ENVIRONMENT:?Set PROJECT_S_ENVIRONMENT=live}"
task_account="${PROJECT_S_EXPECTED_ACCOUNT_ID:?Set the expected AWS account ID}"
task_bucket="${PROJECT_S_CLOUDFORMATION_BUCKET:?Set the artifact bucket}"
task_python="${PROJECT_S_PYTHON:-python3}"
if [[ "$task_env" != live || "${PROJECT_S_ENABLE_LIVE_IAP_LAYER_DEPLOY:-false}" != true || ! "$task_account" =~ ^[0-9]{12}$ ]]; then
    printf 'Requires live environment, exact account ID and PROJECT_S_ENABLE_LIVE_IAP_LAYER_DEPLOY=true.\n' >&2
    exit 1
fi
task_aws=(aws --profile "$task_profile" --region "$task_region")
if [[ "$("${task_aws[@]}" sts get-caller-identity --query Account --output text)" != "$task_account" ]]; then
    printf 'AWS account mismatch.\n' >&2
    exit 1
fi
task_stack=project-s-live-boss-season-domain
task_domain_bucket="$("${task_aws[@]}" cloudformation describe-stacks --stack-name "$task_stack" --query "Stacks[0].Parameters[?ParameterKey=='CodeBucket'].ParameterValue | [0]" --output text)"
task_domain_key="$("${task_aws[@]}" cloudformation describe-stacks --stack-name "$task_stack" --query "Stacks[0].Parameters[?ParameterKey=='CodeKey'].ParameterValue | [0]" --output text)"
task_domain_arn="$("${task_aws[@]}" cloudformation describe-stacks --stack-name "$task_stack" --query "Stacks[0].Outputs[?OutputKey=='BossSeasonDomainLayerArn'].OutputValue | [0]" --output text)"
if [[ -z "$task_domain_bucket" || ! "$task_domain_key" =~ ^project-s/live/boss-season/domain/[0-9a-f]{64}\.zip$ || ! "$task_domain_arn" =~ ^arn:.*:lambda:.*:layer:project-s-live-boss-season-domain:[0-9]+$ ]]; then
    printf 'Unexpected live domain layer artifact or ARN.\n' >&2
    exit 1
fi
if [[ "$("${task_aws[@]}" lambda get-layer-version-by-arn --arn "$task_domain_arn" --query "contains(CompatibleRuntimes, 'python3.12') && contains(CompatibleArchitectures, 'arm64')" --output text)" != True ]]; then
    printf 'Deployed live domain layer is not declared compatible with Python 3.12 ARM64.\n' >&2
    exit 1
fi
task_work="$(mktemp -d)"
trap 'rm -rf "$task_work"' EXIT
"${task_aws[@]}" s3 cp "s3://$task_domain_bucket/$task_domain_key" "$task_work/domain.zip" --only-show-errors
task_expected_hash="${task_domain_key##*/}"
task_expected_hash="${task_expected_hash%.zip}"
if [[ "$(shasum -a 256 "$task_work/domain.zip" | awk '{print $1}')" != "$task_expected_hash" ]]; then
    printf 'Live domain artifact digest does not match its stack key.\n' >&2
    exit 1
fi
task_country_stack=project-s-live-country-lookup
task_country_bucket="$("${task_aws[@]}" cloudformation describe-stacks --stack-name "$task_country_stack" --query "Stacks[0].Parameters[?ParameterKey=='CodeBucket'].ParameterValue | [0]" --output text)"
task_country_key="$("${task_aws[@]}" cloudformation describe-stacks --stack-name "$task_country_stack" --query "Stacks[0].Parameters[?ParameterKey=='CodeKey'].ParameterValue | [0]" --output text)"
if [[ -z "$task_country_bucket" || ! "$task_country_key" =~ ^project-s/live/country-lookup/[0-9a-f]{64}\.zip$ ]]; then
    printf 'Unexpected live country layer artifact.\n' >&2
    exit 1
fi
"${task_aws[@]}" s3 cp "s3://$task_country_bucket/$task_country_key" "$task_work/country.zip" --only-show-errors
task_country_hash="${task_country_key##*/}"
task_country_hash="${task_country_hash%.zip}"
if [[ "$(shasum -a 256 "$task_work/country.zip" | awk '{print $1}')" != "$task_country_hash" ]]; then
    printf 'Live country artifact digest does not match its stack key.\n' >&2
    exit 1
fi
task_google_zip="${PROJECT_S_CANDIDATE_GOOGLE_IAP_ZIP:-}"
task_expected_google_hash="${PROJECT_S_EXPECTED_GOOGLE_IAP_SHA256:-}"
if [[ -n "$task_google_zip" || -n "$task_expected_google_hash" ]]; then
    if [[ ! -f "$task_google_zip" || ! "$task_expected_google_hash" =~ ^[0-9a-f]{64}$ ]]; then
        printf 'A Google IAP candidate archive and its SHA-256 are both required.\n' >&2
        exit 1
    fi
else
    task_google_zip="$task_work/google-live.zip"
    "$task_python" "$task_script_dir/package_google_play_iap.py" --requirements "$task_infra/google-iap/requirements-live.txt" --output "$task_google_zip"
fi
task_hash="$(shasum -a 256 "$task_google_zip" | awk '{print $1}')"
if [[ -n "$task_expected_google_hash" && "$task_hash" != "$task_expected_google_hash" ]]; then
    printf 'Google IAP candidate archive hash mismatch.\n' >&2
    exit 1
fi
"$task_python" "$task_script_dir/verify_live_iap_layers.py" "$task_work/domain.zip" "$task_google_zip" --domain-source "$task_infra/boss-season-domain/python" --other-layer "$task_work/country.zip"
task_key="project-s/live/google-play-iap/$task_hash.zip"
"${task_aws[@]}" s3 cp "$task_google_zip" "s3://$task_bucket/$task_key" --only-show-errors
"${task_aws[@]}" cloudformation deploy --stack-name project-s-live-google-play-iap-layer \
    --template-file "$task_infra/cloudformation/project-s-google-play-live-iap-layer.yml" \
    --parameter-overrides CodeBucket="$task_bucket" CodeKey="$task_key" --no-fail-on-empty-changeset
printf 'Live Google Play layer deployed. Checkout remains disabled; configure API only after readiness checks.\n'
