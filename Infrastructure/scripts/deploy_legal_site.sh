#!/usr/bin/env bash

set -euo pipefail

task_script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_infrastructure_dir="$(cd "$task_script_dir/.." && pwd)"
task_repository_dir="$(cd "$task_infrastructure_dir/.." && pwd)"
task_site_dir="$task_repository_dir/LegalSite"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_profile="${PROJECT_S_AWS_PROFILE:-}"
task_expected_account_id="${PROJECT_S_EXPECTED_ACCOUNT_ID:-}"
task_stack="project-s-legal-site"
task_template="$task_infrastructure_dir/cloudformation/project-s-legal-site.yml"
task_dist="$task_site_dir/dist"
task_publication_approved="${PROJECT_S_LEGAL_PUBLICATION_APPROVED:-}"

if [[ "$task_publication_approved" != "YES" ]]; then
    printf 'ERROR: The legal source copy and localized pages must be approved before public deployment. Set PROJECT_S_LEGAL_PUBLICATION_APPROVED=YES when the owner authorizes publication.\n' >&2
    exit 1
fi
if [[ ! "$task_expected_account_id" =~ ^[0-9]{12}$ ]]; then
    printf 'ERROR: PROJECT_S_EXPECTED_ACCOUNT_ID must be the 12-digit AWS account ID before deploying the legal site.\n' >&2
    exit 1
fi
for task_command in aws python3; do
    command -v "$task_command" >/dev/null 2>&1 || {
        printf 'ERROR: %s is required.\n' "$task_command" >&2
        exit 1
    }
done

task_aws=(aws)
if [[ -n "$task_profile" ]]; then
    task_aws+=(--profile "$task_profile")
fi

task_actual_account_id="$("${task_aws[@]}" sts get-caller-identity --query Account --output text)"
if [[ "$task_actual_account_id" != "$task_expected_account_id" ]]; then
    printf 'ERROR: AWS credentials resolve to account %s, expected %s.\n' "$task_actual_account_id" "$task_expected_account_id" >&2
    exit 1
fi

python3 "$task_site_dir/build_site.py"

"${task_aws[@]}" cloudformation deploy \
    --stack-name "$task_stack" \
    --template-file "$task_template" \
    --region "$task_region" \
    --no-fail-on-empty-changeset \
    --tags Project=ProjectS Service=KomopiratesLegalSite ManagedBy=CloudFormation

task_bucket="$("${task_aws[@]}" cloudformation describe-stacks \
    --stack-name "$task_stack" --region "$task_region" \
    --query "Stacks[0].Outputs[?OutputKey=='LegalSiteBucketName'].OutputValue | [0]" \
    --output text)"
task_distribution_id="$("${task_aws[@]}" cloudformation describe-stacks \
    --stack-name "$task_stack" --region "$task_region" \
    --query "Stacks[0].Outputs[?OutputKey=='LegalSiteDistributionId'].OutputValue | [0]" \
    --output text)"
task_site_url="$("${task_aws[@]}" cloudformation describe-stacks \
    --stack-name "$task_stack" --region "$task_region" \
    --query "Stacks[0].Outputs[?OutputKey=='LegalSiteUrl'].OutputValue | [0]" \
    --output text)"

if [[ "$task_bucket" != "project-s-legal-site-${task_expected_account_id}-${task_region}" \
    || -z "$task_distribution_id" || "$task_distribution_id" == "None" ]]; then
    printf 'ERROR: legal-site stack outputs do not match the dedicated site resources.\n' >&2
    exit 1
fi

# Keep long-lived cache headers only on fingerprinted assets. HTML pages get a short
# browser/CDN lifetime so updated policy text becomes visible quickly.
"${task_aws[@]}" s3 sync "$task_dist/" "s3://$task_bucket/" \
    --delete --region "$task_region" \
    --exclude 'assets/*' \
    --exclude 'app-ads.txt' \
    --cache-control 'public,max-age=300,s-maxage=300' \
    --content-type 'text/html; charset=utf-8'
"${task_aws[@]}" s3 cp "$task_dist/app-ads.txt" "s3://$task_bucket/app-ads.txt" \
    --region "$task_region" \
    --cache-control 'public,max-age=300,s-maxage=300' \
    --content-type 'text/plain; charset=utf-8'
"${task_aws[@]}" s3 sync "$task_dist/assets/" "s3://$task_bucket/assets/" \
    --delete --region "$task_region" \
    --cache-control 'public,max-age=31536000,immutable'
"${task_aws[@]}" cloudfront create-invalidation \
    --distribution-id "$task_distribution_id" \
    --paths '/*' >/dev/null

printf 'Legal site deployed to %s\n' "$task_site_url"
