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
python3 "$task_script_dir/package_boss_season.py"
task_zip="$task_infra_dir/boss-season-${task_phase}/dist/${task_phase}.zip"
task_hash="$(shasum -a 256 "$task_zip" | awk '{print $1}')"
task_key="project-s/$task_environment/boss-season/$task_phase/$task_hash.zip"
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
    --template-file "$task_infra_dir/cloudformation/project-s-boss-season-$task_phase.yml" \
    --parameter-overrides "${task_parameters[@]}" \
    --capabilities CAPABILITY_IAM --no-fail-on-empty-changeset
