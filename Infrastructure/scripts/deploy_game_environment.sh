#!/usr/bin/env bash

set -euo pipefail

task_script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_infrastructure_dir="$(cd "$task_script_dir/.." && pwd)"
task_check_only=false
if [[ "$#" -eq 1 && "$1" == --check ]]; then
    task_check_only=true
elif [[ "$#" -ne 0 ]]; then
    printf 'Usage: %s [--check]\n' "$0" >&2
    exit 1
fi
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
if [[ -n "$task_apple_secret" ]]; then
    task_apple_parameters=(AppleAuthSecretArn="$task_apple_secret")
fi
if [[ -n "$task_google_audience" ]]; then
    task_google_parameters=(GoogleAuthAudience="$task_google_audience")
fi
if [[ "$task_environment" == live && "${PROJECT_S_LIVE_GOOGLE_ADDITIONAL_AUDIENCE+x}" == x ]]; then
    if [[ -n "$PROJECT_S_LIVE_GOOGLE_ADDITIONAL_AUDIENCE" && ! "$PROJECT_S_LIVE_GOOGLE_ADDITIONAL_AUDIENCE" =~ ^[0-9]+-[A-Za-z0-9_-]+\.apps\.googleusercontent\.com$ ]]; then
        printf 'ERROR: invalid additional LIVE Google audience.\n' >&2; exit 1
    fi
    task_google_parameters+=(GoogleAuthAdditionalAudience="$PROJECT_S_LIVE_GOOGLE_ADDITIONAL_AUDIENCE")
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
python3 "$task_script_dir/sync_hero_prices.py" --check
python3 "$task_script_dir/sync_hero_reward_catalog.py" --check
python3 "$task_script_dir/sync_mail_reward_catalog.py" --check
python3 "$task_script_dir/generate_public_profile_catalog.py" --check

for task_command in aws jq; do
    command -v "$task_command" >/dev/null 2>&1 || {
        printf 'ERROR: %s is required.\n' "$task_command" >&2
        exit 1
    }
done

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

# Resolve all explicit capability changes before any stack or seed writes.
# Unspecified parameters are omitted so CloudFormation uses previous values.
source "$task_script_dir/deployment_capabilities.sh"
task_stack_exists=true
task_capability_json='[]'
if [[ "$task_game_stack_status" == "None" || -z "$task_game_stack_status" ]]; then
    task_stack_exists=false
else
    if [[ "$task_game_stack_status" != CREATE_COMPLETE && "$task_game_stack_status" != UPDATE_COMPLETE ]]; then
        printf 'ERROR: game stack is not ready for deployment (%s).\n' "$task_game_stack_status" >&2
        exit 1
    fi
    task_capability_json="$("${task_aws[@]}" cloudformation describe-stacks \
        --stack-name "$task_game_stack" --region "$task_region" \
        --query 'Stacks[0].Parameters' --output json)"
fi
if [[ "$task_environment" == live ]]; then
    prepare_capability_parameters "$task_stack_exists" "$task_capability_json" \
        PublicLiveApiEnabled PROJECT_S_LIVE_PUBLIC_API \
        GooglePlayLiveIapAllPlayers PROJECT_S_LIVE_IAP_ALL_PLAYERS \
        GooglePlayLiveIapRecoveryEnabled PROJECT_S_LIVE_IAP_RECOVERY \
        GooglePlayLiveIapCheckoutEnabled PROJECT_S_LIVE_IAP_CHECKOUT \
        GooglePlayLiveIapAllProductsEnabled PROJECT_S_LIVE_IAP_ALL_PRODUCTS \
        GooglePlayLiveNoAdsCheckoutEnabled PROJECT_S_LIVE_NO_ADS_CHECKOUT \
        GoogleUidNoAdsCheckoutEnabled PROJECT_S_LIVE_GOOGLE_UID_NO_ADS_CHECKOUT \
        AppleIapLiveSandboxEnabled PROJECT_S_LIVE_APPLE_SANDBOX_ENABLED \
        AppleIapLiveRecoveryEnabled PROJECT_S_LIVE_APPLE_IAP_RECOVERY \
        AppleIapLiveCheckoutEnabled PROJECT_S_LIVE_APPLE_IAP_CHECKOUT \
        AppleUidNoAdsCheckoutEnabled PROJECT_S_LIVE_APPLE_UID_NO_ADS_CHECKOUT \
        LiveSingleSessionEnabled PROJECT_S_LIVE_SINGLE_SESSION \
        GooglePlayServerOwnedGemTestEnabled PROJECT_S_LIVE_SERVER_OWNED_GEM_TEST \
        GooglePlayDevParityRecoveryEnabled PROJECT_S_LIVE_DEV_PARITY_RECOVERY \
        GooglePlayDevParityCheckoutEnabled PROJECT_S_LIVE_DEV_PARITY_CHECKOUT \
        GooglePlayDevParityAllProductsEnabled PROJECT_S_LIVE_DEV_PARITY_ALL_PRODUCTS \
        GooglePlayDevParityAllNewPlayersEnabled PROJECT_S_LIVE_DEV_PARITY_ALL_NEW_PLAYERS \
        GoogleLiveMultiTestEnabled PROJECT_S_LIVE_MULTI_TEST \
        EnableRestrictedLiveTest PROJECT_S_LIVE_RESTRICTED_TEST \
        ExposeRestrictedLiveTestEndpoint PROJECT_S_LIVE_RESTRICTED_ENDPOINT \
        RestrictedLiveTestAllowAllNetworks PROJECT_S_LIVE_RESTRICTED_ALL_NETWORKS
    validate_live_capabilities
    prepare_apple_live_iap_configuration "$task_stack_exists" "$task_capability_json"
else
    prepare_capability_parameters "$task_stack_exists" "$task_capability_json" \
        DevSingleSessionEnabled PROJECT_S_DEV_SINGLE_SESSION \
        GooglePlayDevNoAdsCheckoutEnabled PROJECT_S_DEV_NO_ADS_CHECKOUT \
        GoogleUidNoAdsCheckoutEnabled PROJECT_S_DEV_GOOGLE_UID_NO_ADS_CHECKOUT \
        AppleUidNoAdsCheckoutEnabled PROJECT_S_DEV_APPLE_UID_NO_ADS_CHECKOUT \
        GooglePlayServerOwnedGemTestEnabled PROJECT_S_DEV_SERVER_OWNED_GEM_TEST \
        GooglePlayDevParityRecoveryEnabled PROJECT_S_DEV_PARITY_RECOVERY \
        GooglePlayDevParityCheckoutEnabled PROJECT_S_DEV_PARITY_CHECKOUT \
        GooglePlayDevParityAllProductsEnabled PROJECT_S_DEV_PARITY_ALL_PRODUCTS \
        GooglePlayDevParityAllNewPlayersEnabled PROJECT_S_DEV_PARITY_ALL_NEW_PLAYERS
    validate_dev_capabilities
fi
task_capability_parameters=("${CAPABILITY_PARAMETERS[@]+${CAPABILITY_PARAMETERS[@]}}")
if [[ "$task_environment" == live ]]; then
    task_capability_parameters+=("${APPLE_LIVE_IAP_CONFIGURATION_PARAMETERS[@]+${APPLE_LIVE_IAP_CONFIGURATION_PARAMETERS[@]}}")
fi
task_dev_parity_parameters=()
if [[ "$task_environment" == dev ]]; then
    prepare_dev_parity_configuration "$task_stack_exists" "$task_capability_json" \
        GooglePlayDevParityPlayerId PROJECT_S_DEV_PARITY_PLAYER_ID "" \
        GooglePlayDevParityKmsKeyArn PROJECT_S_DEV_PARITY_KMS_KEY_ARN "" \
        GooglePlayDevParityMinimumAndroidBuild PROJECT_S_DEV_PARITY_MINIMUM_BUILD 0
    task_dev_parity_parameters=("${DEV_PARITY_CONFIGURATION_PARAMETERS[@]+${DEV_PARITY_CONFIGURATION_PARAMETERS[@]}}")
fi

# A staged release must use the exact already-tested archives and IAP layer.
# Validate the whole bundle before the first control-plane or stack write.
task_candidate_mode=false
if [[ -n "${PROJECT_S_CANDIDATE_DOMAIN_ZIP:-}${PROJECT_S_CANDIDATE_WORKER_ZIP:-}${PROJECT_S_CANDIDATE_GOOGLE_IAP_ZIP:-}${PROJECT_S_CANDIDATE_IAP_LAYER_ARN:-}${PROJECT_S_CANDIDATE_APPLE_IAP_ZIP:-}" ]]; then
    task_candidate_mode=true
    for task_pair in DOMAIN WORKER GOOGLE_IAP; do
        case "$task_pair" in
            DOMAIN) task_archive="${PROJECT_S_CANDIDATE_DOMAIN_ZIP:-}"; task_hash="${PROJECT_S_EXPECTED_DOMAIN_SHA256:-}" ;;
            WORKER) task_archive="${PROJECT_S_CANDIDATE_WORKER_ZIP:-}"; task_hash="${PROJECT_S_EXPECTED_WORKER_SHA256:-}" ;;
            GOOGLE_IAP) task_archive="${PROJECT_S_CANDIDATE_GOOGLE_IAP_ZIP:-}"; task_hash="${PROJECT_S_EXPECTED_GOOGLE_IAP_SHA256:-}" ;;
        esac
        if [[ ! -f "$task_archive" || ! "$task_hash" =~ ^[0-9a-f]{64}$ \
            || "$(shasum -a 256 "$task_archive" | awk '{print $1}')" != "$task_hash" ]]; then
            printf 'ERROR: invalid or changed %s candidate archive.\n' "$task_pair" >&2
            exit 1
        fi
    done
    task_template_hash="${PROJECT_S_EXPECTED_GAME_TEMPLATE_SHA256:-}"
    if [[ ! "$task_template_hash" =~ ^[0-9a-f]{64}$ \
        || "$(shasum -a 256 "$task_infrastructure_dir/cloudformation/project-s-dev-guest-crud.yml" | awk '{print $1}')" != "$task_template_hash" ]]; then
        printf 'ERROR: game template differs from the staged release.\n' >&2
        exit 1
    fi
    task_worker_template="${PROJECT_S_CANDIDATE_WORKER_TEMPLATE:-}"
    task_worker_template_hash="${PROJECT_S_EXPECTED_WORKER_TEMPLATE_SHA256:-}"
    if [[ ! -f "$task_worker_template" || ! "$task_worker_template_hash" =~ ^[0-9a-f]{64}$ \
        || "$(shasum -a 256 "$task_worker_template" | awk '{print $1}')" != "$task_worker_template_hash" ]]; then
        printf 'ERROR: worker infrastructure template differs from the staged release.\n' >&2
        exit 1
    fi
    task_other_layers=()
    task_country_zip="${PROJECT_S_CANDIDATE_COUNTRY_ZIP:-}"
    task_expected_country_hash="${PROJECT_S_EXPECTED_COUNTRY_SHA256:-}"
    if [[ ! -f "$task_country_zip" || ! "$task_expected_country_hash" =~ ^[0-9a-f]{64}$ \
        || "$(shasum -a 256 "$task_country_zip" | awk '{print $1}')" != "$task_expected_country_hash" ]]; then
        printf 'ERROR: invalid or changed country candidate archive.\n' >&2
        exit 1
    fi
    task_other_layers+=(--other-layer "$task_country_zip")
    task_candidate_apple_arn=""
    if [[ "$task_environment" == dev || "$task_environment" == live ]]; then
        task_existing_apple_arn="$(printf '%s' "$task_capability_json" | jq -r '.[] | select(.ParameterKey == "AppleIapSandboxLayerArn") | .ParameterValue')"
        if [[ -n "$task_existing_apple_arn" || "${PROJECT_S_ENABLE_APPLE_IAP_SANDBOX:-false}" == true || -n "${PROJECT_S_CANDIDATE_APPLE_IAP_ZIP:-}" ]]; then
            task_apple_zip="${PROJECT_S_CANDIDATE_APPLE_IAP_ZIP:-}"
            task_apple_hash="${PROJECT_S_EXPECTED_APPLE_IAP_SHA256:-}"
            task_candidate_apple_arn="${PROJECT_S_CANDIDATE_APPLE_IAP_LAYER_ARN:-}"
            if [[ ! -f "$task_apple_zip" || ! "$task_apple_hash" =~ ^[0-9a-f]{64}$ \
                || "$(shasum -a 256 "$task_apple_zip" | awk '{print $1}')" != "$task_apple_hash" \
                || -z "$task_candidate_apple_arn" \
                || "$task_candidate_apple_arn" != "$(stack_output "project-s-$task_environment-apple-iap-layer" AppleIapLayerArn)" ]]; then
                printf 'ERROR: invalid or changed Apple IAP candidate archive or layer.\n' >&2
                exit 1
            fi
            task_apple_aws_hash="$("${task_aws[@]}" lambda get-layer-version-by-arn --arn "$task_candidate_apple_arn" \
                --region "$task_region" --query Content.CodeSha256 --output text)"
            task_apple_expected_b64="$(python3 - "$task_apple_hash" <<'PY'
import base64, sys
print(base64.b64encode(bytes.fromhex(sys.argv[1])).decode())
PY
)"
            if [[ "$task_apple_aws_hash" != "$task_apple_expected_b64" ]]; then
                printf 'ERROR: Apple IAP layer content does not match the tested archive.\n' >&2
                exit 1
            fi
            task_other_layers+=(--other-layer "$task_apple_zip")
        fi
    fi
    task_domain_source="${PROJECT_S_CANDIDATE_DOMAIN_SOURCE:-$task_infrastructure_dir/boss-season-domain/python}"
    [[ -d "$task_domain_source" ]] || { printf 'ERROR: candidate domain source is missing.\n' >&2; exit 1; }
    python3 "$task_script_dir/verify_live_iap_layers.py" "$PROJECT_S_CANDIDATE_DOMAIN_ZIP" "$PROJECT_S_CANDIDATE_GOOGLE_IAP_ZIP" \
        --domain-source "$task_domain_source" "${task_other_layers[@]}"
    python3 - "$PROJECT_S_CANDIDATE_WORKER_ZIP" "$task_infrastructure_dir/boss-season-worker/src/handler.py" <<'PY'
import pathlib, sys, zipfile
with zipfile.ZipFile(sys.argv[1]) as archive:
    if archive.namelist() != ["handler.py"] or archive.read("handler.py") != pathlib.Path(sys.argv[2]).read_bytes():
        raise SystemExit("ERROR: worker candidate differs from the source checkout")
PY
    if [[ "$task_environment" == dev ]]; then
        task_iap_stack=project-s-dev-google-play-iap-layer
        task_iap_output=GooglePlayIapTestLayerArn
    else
        task_iap_stack=project-s-live-google-play-iap-layer
        task_iap_output=GooglePlayLiveIapLayerArn
    fi
    task_candidate_iap_arn="${PROJECT_S_CANDIDATE_IAP_LAYER_ARN:-}"
    if [[ -z "$task_candidate_iap_arn" || "$task_candidate_iap_arn" != "$(stack_output "$task_iap_stack" "$task_iap_output")" ]]; then
        printf 'ERROR: candidate IAP layer is not the selected environment stack output.\n' >&2
        exit 1
    fi
    task_iap_aws_hash="$("${task_aws[@]}" lambda get-layer-version-by-arn --arn "$task_candidate_iap_arn" \
        --region "$task_region" --query Content.CodeSha256 --output text)"
    task_iap_local_hash="$(python3 - "$PROJECT_S_CANDIDATE_GOOGLE_IAP_ZIP" <<'PY'
import base64, hashlib, pathlib, sys
print(base64.b64encode(hashlib.sha256(pathlib.Path(sys.argv[1]).read_bytes()).digest()).decode())
PY
)"
    if [[ "$task_iap_aws_hash" != "$task_iap_local_hash" ]]; then
        printf 'ERROR: candidate IAP layer content does not match the tested archive.\n' >&2
        exit 1
    fi
    task_country_candidate="$(stack_output "project-s-$task_environment-country-lookup" CountryLookupLayerArn)"
    task_country_hash="$("${task_aws[@]}" lambda get-layer-version-by-arn --arn "$task_country_candidate" \
        --region "$task_region" --query Content.CodeSha256 --output text)"
    task_country_expected_b64="$(python3 - "$task_expected_country_hash" <<'PY'
import base64, sys
print(base64.b64encode(bytes.fromhex(sys.argv[1])).decode())
PY
)"
    if [[ "$task_country_hash" != "$task_country_expected_b64" ]]; then
        printf 'ERROR: country layer differs from the tested release.\n' >&2
        exit 1
    fi
fi

if [[ "$task_check_only" == true ]]; then
    printf 'Read-only %s deployment preflight passed (candidate mode: %s). Maintenance state and change sets must still be checked.\n' "$task_environment" "$task_candidate_mode"
    exit 0
fi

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
    task_game_timeout="$("${task_aws[@]}" lambda get-function-configuration \
        --function-name "project-s-live-guest-crud" --region "$task_region" \
        --query Timeout --output text)"
    if [[ ! "$task_game_timeout" =~ ^[0-9]+$ || "$task_game_timeout" -lt 1 || "$task_game_timeout" -gt 900 ]]; then
        printf 'ERROR: cannot establish the deployed game Lambda timeout.\n' >&2
        exit 1
    fi
    # Five-second service-control cache plus the deployed timeout, with a
    # five-second margin. This does not drain independent scheduled workers.
    task_drain_seconds=$((task_game_timeout + 10))
    printf 'Live access is blocked. Waiting %s seconds for the game cache and in-flight requests.\n' "$task_drain_seconds"
    sleep "$task_drain_seconds"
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

if [[ "$task_candidate_mode" != true ]]; then
    PROJECT_S_ENVIRONMENT="$task_environment" \
    PROJECT_S_AWS_PROFILE="$task_profile" \
    PROJECT_S_AWS_REGION="$task_region" \
    PROJECT_S_EXPECTED_ACCOUNT_ID="$task_expected_account_id" \
    PROJECT_S_CLOUDFORMATION_BUCKET="$task_template_bucket" \
        bash "$task_script_dir/deploy_country_lookup.sh"
fi
task_country_layer="$(stack_output "project-s-$task_environment-country-lookup" CountryLookupLayerArn)"
if [[ "$task_candidate_mode" == true && "$task_country_layer" != "$task_country_candidate" ]]; then
    printf 'ERROR: country layer changed after candidate preflight.\n' >&2
    exit 1
fi
task_boss_layer="$(stack_output "project-s-$task_environment-boss-season-domain" BossSeasonDomainLayerArn)"
task_iap_parameters=()
if [[ "$task_candidate_mode" == true ]]; then
    if [[ "$task_environment" == dev ]]; then
        task_iap_parameters+=(GooglePlayIapTestLayerArn="$task_candidate_iap_arn")
    else
        task_iap_parameters+=(GooglePlayLiveIapLayerArn="$task_candidate_iap_arn")
    fi
fi
if [[ "$task_candidate_mode" == true && -n "${task_candidate_apple_arn:-}" ]]; then
    task_iap_parameters+=(AppleIapSandboxLayerArn="$task_candidate_apple_arn")
elif [[ "$task_environment" == dev && "${PROJECT_S_ENABLE_APPLE_IAP_SANDBOX:-false}" == true ]]; then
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

if [[ "$task_candidate_mode" == true \
    && "$(shasum -a 256 "$task_infrastructure_dir/cloudformation/project-s-dev-guest-crud.yml" | awk '{print $1}')" != "$task_template_hash" ]]; then
    printf 'ERROR: game template changed after candidate preflight.\n' >&2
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
        ${task_capability_parameters[@]+"${task_capability_parameters[@]}"} \
        ${task_dev_parity_parameters[@]+"${task_dev_parity_parameters[@]}"} \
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
