#!/usr/bin/env bash

set -euo pipefail

task_script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_infrastructure_dir="$(cd "$task_script_dir/.." && pwd)"
task_environment="${PROJECT_S_ENVIRONMENT:-dev}"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
task_expected_account_id="${PROJECT_S_EXPECTED_ACCOUNT_ID:-}"
task_template_bucket="${PROJECT_S_CLOUDFORMATION_BUCKET:-}"
task_control_stack="project-s-${task_environment}-admin-control-plane"
task_game_stack="project-s-${task_environment}-guest-crud"
task_apple_secret="${PROJECT_S_DEV_APPLE_SECRET_ARN:-}"
task_google_audience="${PROJECT_S_DEV_GOOGLE_WEB_CLIENT_ID:-}"
if [[ "$task_environment" == "live" ]]; then
    # Live uses its own credentials; the dev variables never leak into live.
    task_apple_secret="${PROJECT_S_LIVE_APPLE_SECRET_ARN:-}"
    task_google_audience="${PROJECT_S_LIVE_GOOGLE_WEB_CLIENT_ID:-}"
fi
task_apple_parameters=()
task_google_parameters=()
task_live_parameters=()
task_dev_parameters=()
if [[ -n "$task_apple_secret" ]]; then
    task_apple_parameters=(AppleAuthSecretArn="$task_apple_secret")
fi
if [[ -n "$task_google_audience" ]]; then
    task_google_parameters=(GoogleAuthAudience="$task_google_audience")
fi
if [[ "$task_environment" == "live" ]]; then
    # Keep the approved live sale settings stable across routine deployments.
    # Set an explicit false value only when intentionally closing a capability.
    task_live_parameters=(
        PublicLiveApiEnabled="${PROJECT_S_LIVE_PUBLIC_API:-true}"
        GooglePlayLiveIapAllPlayers="${PROJECT_S_LIVE_IAP_ALL_PLAYERS:-true}"
        GooglePlayLiveIapRecoveryEnabled="${PROJECT_S_LIVE_IAP_RECOVERY:-true}"
        GooglePlayLiveIapCheckoutEnabled="${PROJECT_S_LIVE_IAP_CHECKOUT:-true}"
        GooglePlayLiveIapAllProductsEnabled="${PROJECT_S_LIVE_IAP_ALL_PRODUCTS:-true}"
        GooglePlayLiveNoAdsCheckoutEnabled="${PROJECT_S_LIVE_NO_ADS_CHECKOUT:-false}"
    )
    if [[ "${PROJECT_S_LIVE_PUBLIC_API:-true}" == "true" ]]; then
        # Public launch. The restricted tester modes treat EVERY request as a
        # fenced test request (maintenance-only, one identity, few routes), so
        # they must be switched off or guest and normal Google sign-in fail.
        if [[ "${PROJECT_S_LIVE_IAP_ALL_PLAYERS:-true}" != "true" \
            || "${PROJECT_S_LIVE_IAP_RECOVERY:-true}" != "true" \
            || "${PROJECT_S_LIVE_IAP_CHECKOUT:-true}" != "true" \
            || "${PROJECT_S_LIVE_IAP_ALL_PRODUCTS:-true}" != "true" ]]; then
            printf 'ERROR: Public gem sales require all-player scope, purchase recovery, checkout, and all five products.\n' >&2
            exit 1
        fi
        task_live_parameters+=(
            GoogleLiveMultiTestEnabled=false
            EnableRestrictedLiveTest=false
            ExposeRestrictedLiveTestEndpoint=false
            RestrictedLiveTestAllowAllNetworks=false
        )
    fi
fi
if [[ "$task_environment" == "dev" ]]; then
    task_dev_parameters=(
        GooglePlayDevNoAdsCheckoutEnabled="${PROJECT_S_DEV_NO_ADS_CHECKOUT:-false}"
    )
fi
task_player_table="project-s-${task_environment}-player-state"

if [[ "$task_environment" != "dev" && "$task_environment" != "live" ]]; then
    printf 'ERROR: PROJECT_S_ENVIRONMENT must be dev or live.\n' >&2
    exit 1
fi
if [[ ! "$task_expected_account_id" =~ ^[0-9]{12}$ ]]; then
    printf 'ERROR: PROJECT_S_EXPECTED_ACCOUNT_ID must be the 12-digit AWS account ID.\n' >&2
    exit 1
fi
if [[ -z "$task_template_bucket" ]]; then
    printf 'ERROR: PROJECT_S_CLOUDFORMATION_BUCKET is required for the large game template.\n' >&2
    exit 1
fi
python3 "$task_script_dir/sync_hero_reward_catalog.py" --check
python3 "$task_script_dir/sync_mail_reward_catalog.py" --check
python3 "$task_script_dir/generate_public_profile_catalog.py" --check

command -v aws >/dev/null 2>&1 || {
    printf 'ERROR: aws CLI is required.\n' >&2
    exit 1
}

task_aws=(aws --profile "$task_profile")
task_actual_account_id="$("${task_aws[@]}" sts get-caller-identity --query Account --output text)"
if [[ "$task_actual_account_id" != "$task_expected_account_id" ]]; then
    printf 'ERROR: AWS credentials resolve to account %s, expected %s.\n' "$task_actual_account_id" "$task_expected_account_id" >&2
    exit 1
fi

stack_output() {
    local task_stack_name="$1"
    local task_output_key="$2"
    local task_value
    task_value="$("${task_aws[@]}" cloudformation describe-stacks \
        --stack-name "$task_stack_name" \
        --region "$task_region" \
        --query "Stacks[0].Outputs[?OutputKey=='${task_output_key}'].OutputValue | [0]" \
        --output text)"
    if [[ -z "$task_value" || "$task_value" == "None" ]]; then
        printf 'ERROR: stack %s has no output named %s.\n' "$task_stack_name" "$task_output_key" >&2
        return 1
    fi
    printf '%s' "$task_value"
}

task_game_stack_status="$("${task_aws[@]}" cloudformation list-stacks \
    --region "$task_region" \
    --query "StackSummaries[?StackName=='$task_game_stack' && StackStatus!='DELETE_COMPLETE'].StackStatus | [0]" \
    --output text)"

if [[ "$task_game_stack_status" == "None" || -z "$task_game_stack_status" ]]; then
    if task_table_description="$("${task_aws[@]}" dynamodb describe-table \
        --table-name "$task_player_table" \
        --region "$task_region" \
        --query 'Table.TableStatus' \
        --output text 2>&1)"; then
        printf 'ERROR: %s exists without its CloudFormation stack. Refusing to treat this as a first deployment.\n' "$task_player_table" >&2
        exit 1
    elif [[ "$task_table_description" != *"ResourceNotFoundException"* ]]; then
        printf 'ERROR: could not confirm whether %s exists: %s\n' "$task_player_table" "$task_table_description" >&2
        exit 1
    fi
    if [[ "$task_environment" == "live" ]]; then
        printf 'Preparing the first live game stack. Confirmed there is no existing live game stack or retained PlayerState table.\n'
    fi
elif [[ "$task_environment" == "live" ]]; then
    task_live_mode="$("${task_aws[@]}" dynamodb get-item \
        --table-name "project-s-live-service-control" \
        --key '{"pk":{"S":"SERVICE_CONTROL"},"sk":{"S":"CURRENT"}}' \
        --consistent-read \
        --region "$task_region" \
        --query 'Item.mode.S' \
        --output text)"
    if [[ "$task_live_mode" != "HARD_MAINTENANCE" ]]; then
        printf 'ERROR: live updates require ServiceControl mode HARD_MAINTENANCE (current: %s).\n' "$task_live_mode" >&2
        exit 1
    fi
    printf 'Live access is blocked. Waiting for the service cache and in-flight game requests to drain.\n'
    sleep 16
    task_live_mode="$("${task_aws[@]}" dynamodb get-item \
        --table-name "project-s-live-service-control" \
        --key '{"pk":{"S":"SERVICE_CONTROL"},"sk":{"S":"CURRENT"}}' \
        --consistent-read \
        --region "$task_region" \
        --query 'Item.mode.S' \
        --output text)"
    if [[ "$task_live_mode" != "HARD_MAINTENANCE" ]]; then
        printf 'ERROR: live ServiceControl changed during the cache-expiry wait (current: %s).\n' "$task_live_mode" >&2
        exit 1
    fi
fi

"${task_aws[@]}" cloudformation deploy \
    --stack-name "$task_control_stack" \
    --template-file "$task_infrastructure_dir/cloudformation/project-s-admin-control-plane.yml" \
    --parameter-overrides EnvironmentName="$task_environment" \
    --region "$task_region" \
    --no-fail-on-empty-changeset

PROJECT_S_ENVIRONMENT="$task_environment" \
PROJECT_S_AWS_PROFILE="$task_profile" \
PROJECT_S_AWS_REGION="$task_region" \
PROJECT_S_EXPECTED_ACCOUNT_ID="$task_expected_account_id" \
bash "$task_script_dir/seed_service_control.sh"

if [[ "$task_environment" == "live" ]]; then
    task_live_mode="$("${task_aws[@]}" dynamodb get-item \
        --table-name "project-s-live-service-control" \
        --key '{"pk":{"S":"SERVICE_CONTROL"},"sk":{"S":"CURRENT"}}' \
        --consistent-read \
        --region "$task_region" \
        --query 'Item.mode.S' \
        --output text)"
    if [[ "$task_live_mode" != "HARD_MAINTENANCE" ]]; then
        printf 'ERROR: live deployment requires ServiceControl mode HARD_MAINTENANCE (current: %s).\n' "$task_live_mode" >&2
        exit 1
    fi
fi

PROJECT_S_ENVIRONMENT="$task_environment" \
PROJECT_S_AWS_PROFILE="$task_profile" \
PROJECT_S_AWS_REGION="$task_region" \
PROJECT_S_EXPECTED_ACCOUNT_ID="$task_expected_account_id" \
PROJECT_S_CLOUDFORMATION_BUCKET="$task_template_bucket" \
    bash "$task_script_dir/deploy_boss_season.sh" domain

deploy_boss_worker() {
    PROJECT_S_ENVIRONMENT="$task_environment" \
    PROJECT_S_AWS_PROFILE="$task_profile" \
    PROJECT_S_AWS_REGION="$task_region" \
    PROJECT_S_EXPECTED_ACCOUNT_ID="$task_expected_account_id" \
    PROJECT_S_CLOUDFORMATION_BUCKET="$task_template_bucket" \
        bash "$task_script_dir/deploy_boss_season.sh" worker
}

if [[ "$task_game_stack_status" != "None" && -n "$task_game_stack_status" ]]; then
    # The reset route must never run alongside an older settlement worker that
    # can recreate retired players' mail/results. Its Lambda timeout is 60 s.
    deploy_boss_worker
    printf 'Waiting for previous settlement worker invocations to finish before enabling the game API update.\n'
    sleep 60
fi

PROJECT_S_ENVIRONMENT="$task_environment" \
PROJECT_S_AWS_PROFILE="$task_profile" \
PROJECT_S_AWS_REGION="$task_region" \
PROJECT_S_EXPECTED_ACCOUNT_ID="$task_expected_account_id" \
PROJECT_S_CLOUDFORMATION_BUCKET="$task_template_bucket" \
    bash "$task_script_dir/deploy_country_lookup.sh"
task_country_layer="$(stack_output "project-s-$task_environment-country-lookup" CountryLookupLayerArn)"
task_boss_layer="$(stack_output "project-s-$task_environment-boss-season-domain" BossSeasonDomainLayerArn)"
task_iap_parameters=()
if [[ "$task_environment" == dev && "${PROJECT_S_ENABLE_APPLE_IAP_SANDBOX:-false}" == true ]]; then
    PROJECT_S_ENVIRONMENT=dev PROJECT_S_AWS_PROFILE="$task_profile" \
    PROJECT_S_AWS_REGION="$task_region" PROJECT_S_EXPECTED_ACCOUNT_ID="$task_expected_account_id" \
    PROJECT_S_CLOUDFORMATION_BUCKET="$task_template_bucket" \
        bash "$task_script_dir/deploy_apple_iap_layer.sh"
    task_iap_layer="$(stack_output project-s-dev-apple-iap-layer AppleIapLayerArn)"
    if [[ "$task_iap_layer" != arn:*:lambda:*:layer:* ]]; then
        printf 'ERROR: Apple IAP layer deployment did not return a valid ARN.\n' >&2
        exit 1
    fi
    task_iap_parameters+=(AppleIapSandboxLayerArn="$task_iap_layer")
fi

task_service_table="$(stack_output "$task_control_stack" ServiceControlTableName)"
task_service_arn="$(stack_output "$task_control_stack" ServiceControlTableArn)"
task_directory_table="$(stack_output "$task_control_stack" UserDirectoryTableName)"
task_directory_arn="$(stack_output "$task_control_stack" UserDirectoryTableArn)"
task_expected_service_table="project-s-${task_environment}-service-control"
task_expected_directory_table="project-s-${task_environment}-user-directory"
if [[ "$task_service_table" != "$task_expected_service_table" \
    || "$task_directory_table" != "$task_expected_directory_table" ]]; then
    printf 'ERROR: control-plane outputs do not match the selected %s environment.\n' "$task_environment" >&2
    exit 1
fi

"${task_aws[@]}" cloudformation deploy \
    --stack-name "$task_game_stack" \
    --template-file "$task_infrastructure_dir/cloudformation/project-s-dev-guest-crud.yml" \
    --s3-bucket "$task_template_bucket" \
    --s3-prefix "project-s/$task_environment/cloudformation" \
    --parameter-overrides \
        EnvironmentName="$task_environment" \
        BossSeasonDomainLayerArn="$task_boss_layer" \
        CountryLookupLayerArn="$task_country_layer" \
        ${task_iap_parameters[@]+"${task_iap_parameters[@]}"} \
        ServiceControlTableName="$task_service_table" \
        ServiceControlTableArn="$task_service_arn" \
        UserDirectoryTableName="$task_directory_table" \
        UserDirectoryTableArn="$task_directory_arn" \
        ${task_apple_parameters[@]+"${task_apple_parameters[@]}"} \
        ${task_google_parameters[@]+"${task_google_parameters[@]}"} \
        GooglePlayServerOwnedGemTestEnabled=false \
        ${task_dev_parameters[@]+"${task_dev_parameters[@]}"} \
        ${task_live_parameters[@]+"${task_live_parameters[@]}"} \
    --capabilities CAPABILITY_NAMED_IAM \
    --region "$task_region" \
    --no-fail-on-empty-changeset

task_api_endpoint="$(stack_output "$task_game_stack" ApiEndpoint)"
task_identity_pool="$(stack_output "$task_game_stack" GuestIdentityPoolId)"
task_player_table="$(stack_output "$task_game_stack" PlayerStateTableName)"
task_expected_player_table="project-s-${task_environment}-player-state"
if [[ "$task_player_table" != "$task_expected_player_table" \
    || "$task_api_endpoint" != */"$task_environment" \
    || -z "$task_identity_pool" ]]; then
    printf 'ERROR: game stack outputs do not match the selected %s environment.\n' "$task_environment" >&2
    exit 1
fi

task_api_id="$(stack_output "$task_game_stack" GuestCrudApiId)"
"${task_aws[@]}" apigateway create-deployment \
    --rest-api-id "$task_api_id" \
    --stage-name "$task_environment" \
    --description "ProjectS $task_environment release $(date -u +%Y-%m-%dT%H:%MZ)" \
    --region "$task_region" >/dev/null

printf 'ProjectS %s game backend deployed.\nAPI: %s\nGuest Identity Pool: %s\n' \
    "$task_environment" "$task_api_endpoint" "$task_identity_pool"

if [[ "$task_game_stack_status" == "None" || -z "$task_game_stack_status" ]]; then
    # A new environment has no old players; create the worker after its tables.
    deploy_boss_worker
fi
