#!/usr/bin/env bash
# Source from a deployment script after the account and stack have been checked.
# Omitted parameters retain CloudFormation's existing value on stack updates.

prepare_capability_parameters() {
    local task_stack_exists="$1"
    local task_parameters_json="$2"
    shift 2
    local task_parameter task_variable task_current task_requested task_count task_effective
    local task_reason="${PROJECT_S_CAPABILITY_CHANGE_REASON:-}"
    CAPABILITY_PARAMETERS=()
    CAPABILITY_NAMES=()
    CAPABILITY_VALUES=()
    while [[ "$#" -gt 0 ]]; do
        task_parameter="$1"
        task_variable="$2"
        shift 2
        if [[ "$task_stack_exists" == true ]]; then
            task_count="$(jq -r --arg name "$task_parameter" '[.[] | select(.ParameterKey == $name)] | length' <<< "$task_parameters_json")" || return 1
            # These flags are introduced by this template revision. Existing
            # stacks cannot have a prior value before their first upgrade;
            # their documented CloudFormation defaults are all false.
            if [[ "$task_count" == 0 && ( "$task_parameter" == GooglePlayDevParityRecoveryEnabled \
                    || "$task_parameter" == AppleIapLiveSandboxEnabled \
                    || "$task_parameter" == AppleIapLiveRecoveryEnabled \
                    || "$task_parameter" == AppleIapLiveCheckoutEnabled \
                    || "$task_parameter" == AppleUidNoAdsCheckoutEnabled \
                    || "$task_parameter" == GoogleUidNoAdsCheckoutEnabled \
                    || "$task_parameter" == DevSingleSessionEnabled \
                    || "$task_parameter" == LiveSingleSessionEnabled \
                    || "$task_parameter" == GooglePlayDevParityCheckoutEnabled \
                    || "$task_parameter" == GooglePlayDevParityAllProductsEnabled \
                    || "$task_parameter" == GooglePlayDevParityAllNewPlayersEnabled ) ]]; then
                task_current=false
            elif [[ "$task_count" != 1 ]]; then
                printf 'ERROR: missing or duplicate existing capability parameter %s.\n' "$task_parameter" >&2
                return 1
            else
                task_current="$(jq -r --arg name "$task_parameter" '.[] | select(.ParameterKey == $name) | .ParameterValue' <<< "$task_parameters_json")" || return 1
            fi
            if [[ "$task_current" != true && "$task_current" != false ]]; then
                printf 'ERROR: invalid existing value for capability %s.\n' "$task_parameter" >&2
                return 1
            fi
        else
            # All capabilities passed here have a false template default.
            task_current=false
        fi
        task_effective="$task_current"
        if [[ "${!task_variable+x}" == x ]]; then
            task_requested="${!task_variable}"
            if [[ "$task_requested" != true && "$task_requested" != false ]]; then
                printf 'ERROR: %s must be true or false.\n' "$task_variable" >&2
                return 1
            fi
            if [[ "$task_requested" != "$task_current" ]]; then
                if [[ "${PROJECT_S_ALLOW_CAPABILITY_CHANGES:-false}" != true || -z "${task_reason//[[:space:]]/}" ]]; then
                    printf 'ERROR: %s would change %s from %s to %s. Set PROJECT_S_ALLOW_CAPABILITY_CHANGES=true and a non-empty PROJECT_S_CAPABILITY_CHANGE_REASON for an intentional change.\n' "$task_variable" "$task_parameter" "$task_current" "$task_requested" >&2
                    return 1
                fi
                printf 'Intentional capability change: %s %s -> %s\n' "$task_parameter" "$task_current" "$task_requested" >&2
                printf 'Capability change reason: %s\n' "$task_reason" >&2
            fi
            task_effective="$task_requested"
            CAPABILITY_PARAMETERS+=("$task_parameter=$task_requested")
        fi
        CAPABILITY_NAMES+=("$task_parameter")
        CAPABILITY_VALUES+=("$task_effective")
    done
}

capability_effective_value() {
    local task_name="$1" task_index
    for ((task_index=0; task_index<${#CAPABILITY_NAMES[@]}; task_index++)); do
        if [[ "${CAPABILITY_NAMES[$task_index]}" == "$task_name" ]]; then
            printf '%s' "${CAPABILITY_VALUES[$task_index]}"
            return 0
        fi
    done
    printf 'ERROR: capability %s was not checked.\n' "$task_name" >&2
    return 1
}

prepare_apple_live_iap_configuration() {
    local task_exists="$1" task_json="$2" task_current="" task_count task_requested
    local task_reason="${PROJECT_S_CAPABILITY_CHANGE_REASON:-}"
    APPLE_LIVE_IAP_CONFIGURATION_PARAMETERS=()
    if [[ "$task_exists" == true ]]; then
        task_count="$(jq -r '[.[] | select(.ParameterKey == "AppleIapLiveSecretArn")] | length' <<< "$task_json")" || return 1
        if [[ "$task_count" == 1 ]]; then
            task_current="$(jq -r '.[] | select(.ParameterKey == "AppleIapLiveSecretArn") | .ParameterValue' <<< "$task_json")" || return 1
        elif [[ "$task_count" != 0 ]]; then
            printf 'ERROR: duplicate Apple live IAP secret parameters.\n' >&2
            return 1
        fi
    fi
    [[ "${PROJECT_S_LIVE_APPLE_IAP_SECRET_ARN+x}" == x ]] || return 0
    task_requested="$PROJECT_S_LIVE_APPLE_IAP_SECRET_ARN"
    [[ -z "$task_requested" || "$task_requested" =~ ^arn:[^:]+:secretsmanager:[^:]+:[0-9]{12}:secret:.+$ ]] || {
        printf 'ERROR: invalid Apple live IAP secret ARN.\n' >&2; return 1;
    }
    if [[ "$task_requested" != "$task_current" ]] && \
            [[ "${PROJECT_S_ALLOW_CAPABILITY_CHANGES:-false}" != true || -z "${task_reason//[[:space:]]/}" ]]; then
        printf 'ERROR: changing the Apple live IAP secret requires explicit capability-change intent and reason.\n' >&2
        return 1
    fi
    APPLE_LIVE_IAP_CONFIGURATION_PARAMETERS+=("AppleIapLiveSecretArn=$task_requested")
}

validate_live_capabilities() {
    local task_public task_recovery task_checkout task_all_products task_no_ads task_restricted task_dev_gem task_parity task_apple_recovery task_apple_checkout
    task_public="$(capability_effective_value PublicLiveApiEnabled)" || return 1
    task_recovery="$(capability_effective_value GooglePlayLiveIapRecoveryEnabled)" || return 1
    task_checkout="$(capability_effective_value GooglePlayLiveIapCheckoutEnabled)" || return 1
    task_all_products="$(capability_effective_value GooglePlayLiveIapAllProductsEnabled)" || return 1
    task_no_ads="$(capability_effective_value GooglePlayLiveNoAdsCheckoutEnabled)" || return 1
    task_apple_recovery="$(capability_effective_value AppleIapLiveRecoveryEnabled)" || return 1
    task_apple_checkout="$(capability_effective_value AppleIapLiveCheckoutEnabled)" || return 1
    task_dev_gem="$(capability_effective_value GooglePlayServerOwnedGemTestEnabled)" || return 1
    if [[ "$task_dev_gem" != false ]]; then
        printf 'ERROR: the development server-owned gem test cannot be enabled in live.\n' >&2
        return 1
    fi
    for task_parity in GooglePlayDevParityRecoveryEnabled GooglePlayDevParityCheckoutEnabled GooglePlayDevParityAllProductsEnabled GooglePlayDevParityAllNewPlayersEnabled; do
        if [[ "$(capability_effective_value "$task_parity")" != false ]]; then
            printf 'ERROR: development parity capability %s cannot be enabled in live.\n' "$task_parity" >&2
            return 1
        fi
    done
    if [[ "$task_recovery" != true && ( "$task_checkout" == true || "$task_no_ads" == true ) ]] \
        || [[ "$task_checkout" != true && "$task_all_products" == true ]]; then
        printf 'ERROR: live checkout settings require the corresponding recovery and checkout settings.\n' >&2
        return 1
    fi
    if [[ "$task_apple_checkout" == true && "$task_apple_recovery" != true ]]; then
        printf 'ERROR: Apple checkout requires purchase recovery to remain enabled.\n' >&2
        return 1
    fi
    if [[ "$task_public" == true ]]; then
        for task_restricted in GoogleLiveMultiTestEnabled EnableRestrictedLiveTest ExposeRestrictedLiveTestEndpoint RestrictedLiveTestAllowAllNetworks; do
            if [[ "$(capability_effective_value "$task_restricted")" != false ]]; then
                printf 'ERROR: public live API cannot be combined with %s.\n' "$task_restricted" >&2
                return 1
            fi
        done
    fi
}

validate_dev_capabilities() {
    local task_recovery task_checkout task_all task_new task_legacy
    task_recovery="$(capability_effective_value GooglePlayDevParityRecoveryEnabled)" || return 1
    task_checkout="$(capability_effective_value GooglePlayDevParityCheckoutEnabled)" || return 1
    task_all="$(capability_effective_value GooglePlayDevParityAllProductsEnabled)" || return 1
    task_new="$(capability_effective_value GooglePlayDevParityAllNewPlayersEnabled)" || return 1
    task_legacy="$(capability_effective_value GooglePlayServerOwnedGemTestEnabled)" || return 1
    if [[ ( "$task_checkout" == true && "$task_recovery" != true ) \
        || ( "$task_all" == true && "$task_checkout" != true ) \
        || ( "$task_new" == true && "$task_recovery" != true ) \
        || ( "$task_recovery" == true && "$task_legacy" == true ) ]]; then
        printf 'ERROR: DEV parity requires recovery before checkout, checkout before all products, and the legacy gem switch disabled.\n' >&2
        return 1
    fi
}

# Scoped DEV parity settings can also strand outstanding purchases if changed
# unintentionally. Preserve them unless an explicit reviewed change is given.
prepare_dev_parity_configuration() {
    local task_exists="$1" task_json="$2" task_name task_variable task_default task_count task_current task_value
    local task_reason="${PROJECT_S_CAPABILITY_CHANGE_REASON:-}"
    DEV_PARITY_CONFIGURATION_PARAMETERS=()
    shift 2
    while [[ "$#" -gt 0 ]]; do
        task_name="$1"; task_variable="$2"; task_default="$3"; shift 3
        task_current="$task_default"
        if [[ "$task_exists" == true ]]; then
            task_count="$(jq -r --arg name "$task_name" '[.[] | select(.ParameterKey == $name)] | length' <<< "$task_json")" || return 1
            if [[ "$task_count" == 1 ]]; then
                task_current="$(jq -r --arg name "$task_name" '.[] | select(.ParameterKey == $name) | .ParameterValue' <<< "$task_json")" || return 1
            elif [[ "$task_count" != 0 ]]; then
                printf 'ERROR: duplicate DEV parity parameter %s.\n' "$task_name" >&2
                return 1
            fi
        fi
        if [[ "${!task_variable+x}" != x ]]; then continue; fi
        task_value="${!task_variable}"
        case "$task_name" in
            GooglePlayDevParityPlayerId)
                [[ -z "$task_value" || "$task_value" =~ ^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$ ]] || return 1 ;;
            GooglePlayDevParityKmsKeyArn)
                [[ -z "$task_value" || "$task_value" =~ ^arn:[^:]+:kms:[^:]+:[0-9]{12}:key/[A-Za-z0-9-]+$ ]] || return 1 ;;
            GooglePlayDevParityMinimumAndroidBuild)
                [[ "$task_value" =~ ^(0|[1-9][0-9]{0,9})$ ]] && (( 10#$task_value <= 2100000000 )) || return 1 ;;
            *) printf 'ERROR: unknown DEV parity configuration %s.\n' "$task_name" >&2; return 1 ;;
        esac
        if [[ "$task_value" != "$task_current" ]]; then
            if [[ "${PROJECT_S_ALLOW_CAPABILITY_CHANGES:-false}" != true || -z "${task_reason//[[:space:]]/}" ]]; then
                printf 'ERROR: changing %s requires PROJECT_S_ALLOW_CAPABILITY_CHANGES=true and a non-empty PROJECT_S_CAPABILITY_CHANGE_REASON.\n' "$task_name" >&2
                return 1
            fi
            printf 'Intentional DEV parity configuration change: %s\n' "$task_name" >&2
            printf 'Capability change reason: %s\n' "$task_reason" >&2
        fi
        DEV_PARITY_CONFIGURATION_PARAMETERS+=("$task_name=$task_value")
    done
}
