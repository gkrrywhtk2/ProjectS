#!/usr/bin/env bash
set -euo pipefail
task_script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_infra_dir="$(cd "$task_script_dir/.." && pwd)"
task_phase="${1:?Pass domain or worker}"
task_environment="${PROJECT_S_ENVIRONMENT:-dev}"
task_profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_expected_account="${PROJECT_S_EXPECTED_ACCOUNT_ID:?Expected account is required}"
task_bucket="${PROJECT_S_BOSS_ARTIFACT_BUCKET:-${PROJECT_S_CLOUDFORMATION_BUCKET:-}}"
if [[ "$task_environment" != dev && "$task_environment" != live ]] ||
   [[ "$task_phase" != domain && "$task_phase" != worker ]] ||
   [[ ! "$task_expected_account" =~ ^[0-9]{12}$ || -z "$task_bucket" ]]; then
    printf 'Invalid phase, environment, account or artifact bucket.\n' >&2
    exit 1
fi
task_aws=(aws --profile "$task_profile" --region "$task_region")
if [[ "$("${task_aws[@]}" sts get-caller-identity --query Account --output text)" != "$task_expected_account" ]]; then
    printf 'AWS account mismatch.\n' >&2
    exit 1
fi
if [[ "$task_phase" == domain ]]; then
    task_zip="${PROJECT_S_CANDIDATE_DOMAIN_ZIP:-}"
    task_expected_hash="${PROJECT_S_EXPECTED_DOMAIN_SHA256:-}"
else
    task_zip="${PROJECT_S_CANDIDATE_WORKER_ZIP:-}"
    task_expected_hash="${PROJECT_S_EXPECTED_WORKER_SHA256:-}"
fi
if [[ -n "$task_zip" || -n "$task_expected_hash" ]]; then
    if [[ ! -f "$task_zip" || ! "$task_expected_hash" =~ ^[0-9a-f]{64}$ ]]; then
        printf 'A candidate archive and its SHA-256 are both required.\n' >&2
        exit 1
    fi
else
    python3 "$task_script_dir/package_boss_season.py"
    task_zip="$task_infra_dir/boss-season-${task_phase}/dist/${task_phase}.zip"
fi
task_hash="$(shasum -a 256 "$task_zip" | awk '{print $1}')"
if [[ -n "$task_expected_hash" && "$task_hash" != "$task_expected_hash" ]]; then
    printf 'Candidate %s archive hash mismatch.\n' "$task_phase" >&2
    exit 1
fi
task_key="project-s/$task_environment/boss-season/$task_phase/$task_hash.zip"
task_template="$task_infra_dir/cloudformation/project-s-boss-season-$task_phase.yml"
if [[ "$task_phase" == worker && -n "${PROJECT_S_CANDIDATE_WORKER_TEMPLATE:-}" ]]; then
    task_template="$PROJECT_S_CANDIDATE_WORKER_TEMPLATE"
    task_template_hash="${PROJECT_S_EXPECTED_WORKER_TEMPLATE_SHA256:-}"
    if [[ ! -f "$task_template" || ! "$task_template_hash" =~ ^[0-9a-f]{64}$ \
        || "$(shasum -a 256 "$task_template" | awk '{print $1}')" != "$task_template_hash" ]]; then
        printf 'Candidate worker infrastructure template hash mismatch.\n' >&2
        exit 1
    fi
fi
"${task_aws[@]}" s3 cp "$task_zip" "s3://$task_bucket/$task_key" --only-show-errors
task_parameters=(EnvironmentName="$task_environment" CodeBucket="$task_bucket" CodeKey="$task_key")
if [[ "$task_phase" == worker ]]; then
    task_layer="$("${task_aws[@]}" cloudformation describe-stacks \
        --stack-name "project-s-$task_environment-boss-season-domain" \
        --query "Stacks[0].Outputs[?OutputKey=='BossSeasonDomainLayerArn'].OutputValue | [0]" --output text)"
    if [[ "$task_layer" != arn:*:lambda:*:layer:* ]]; then
        printf 'Deploy the domain layer before the worker.\n' >&2
        exit 1
    fi
    task_parameters+=(DomainLayerArn="$task_layer")
fi
"${task_aws[@]}" cloudformation deploy \
    --stack-name "project-s-$task_environment-boss-season-$task_phase" \
    --template-file "$task_template" \
    --parameter-overrides "${task_parameters[@]}" \
    --capabilities CAPABILITY_IAM --no-fail-on-empty-changeset
