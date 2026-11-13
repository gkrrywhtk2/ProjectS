#!/usr/bin/env bash
# Tests claim and cancellation of targeted mail for an isolated dev guest.
# The test guest, mail, receipt, and audit rows remain in dev DynamoDB for traceability.

set -euo pipefail

task_profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
task_region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
task_game_stack="project-s-dev-guest-crud"
task_admin_function="project-s-dev-admin-api"
task_tmp_dir="$(mktemp -d "${TMPDIR:-/tmp}/project-s-mail-smoke.XXXXXX")"
trap 'rm -rf -- "$task_tmp_dir"' EXIT

for task_command in aws curl jq uuidgen; do
    command -v "$task_command" >/dev/null 2>&1 || {
        printf 'Missing command: %s\n' "$task_command" >&2
        exit 1
    }
done

task_pool="$(aws cloudformation describe-stacks --profile "$task_profile" \
    --region "$task_region" --stack-name "$task_game_stack" \
    --query "Stacks[0].Outputs[?OutputKey=='GuestIdentityPoolId'].OutputValue | [0]" \
    --output text)"
task_api="$(aws cloudformation describe-stacks --profile "$task_profile" \
    --region "$task_region" --stack-name "$task_game_stack" \
    --query "Stacks[0].Outputs[?OutputKey=='ApiEndpoint'].OutputValue | [0]" \
    --output text)"
[[ "$task_api" == */dev && -n "$task_pool" && "$task_pool" != "None" ]] || {
    printf 'Refusing to test a non-dev game backend.\n' >&2
    exit 1
}

task_identity="$(aws cognito-identity get-id --profile "$task_profile" \
    --region "$task_region" --identity-pool-id "$task_pool" \
    --query IdentityId --output text)"
task_credentials="$(aws cognito-identity get-credentials-for-identity \
    --profile "$task_profile" --region "$task_region" \
    --identity-id "$task_identity" --output json)"
task_access_key="$(jq -r '.Credentials.AccessKeyId // empty' <<< "$task_credentials")"
task_secret_key="$(jq -r '.Credentials.SecretKey // empty' <<< "$task_credentials")"
task_session_token="$(jq -r '.Credentials.SessionToken // empty' <<< "$task_credentials")"
[[ -n "$task_access_key" && -n "$task_secret_key" && -n "$task_session_token" ]] || exit 1

task_request() {
    local task_method="$1"
    local task_path="$2"
    local task_output="$3"
    local task_body_file="${4:-}"
    local task_text_protocol="${5:-}"
    local task_args=(
        --silent --show-error --connect-timeout 10 --max-time 30
        --request "$task_method"
        --aws-sigv4 "aws:amz:${task_region}:execute-api"
        --user "${task_access_key}:${task_secret_key}"
        --header "X-Amz-Security-Token: ${task_session_token}"
        --header 'Accept: application/json'
        --header 'Content-Type: application/json'
        --header 'X-ProjectS-Client-Platform: macOS'
        --header 'X-ProjectS-Client-Version: 1.0.0'
        --header 'X-ProjectS-Client-Build: 1'
        --header 'X-ProjectS-Environment: dev'
        --output "$task_output" --write-out '%{http_code}'
    )
    if [[ -n "$task_body_file" ]]; then
        task_args+=(--data-binary "@${task_body_file}")
    fi
    if [[ -n "$task_text_protocol" ]]; then
        task_args+=(--header "X-ProjectS-Text-Protocol: ${task_text_protocol}")
    fi
    curl "${task_args[@]}" "${task_api}${task_path}"
}

task_expect() {
    local task_status="$1"
    local task_expected_status="$2"
    local task_file="$3"
    local task_filter="$4"
    local task_label="$5"
    shift 5
    if [[ "$task_status" != "$task_expected_status" ]] \
        || ! jq -e "$@" "$task_filter" "$task_file" >/dev/null; then
        printf 'FAIL: %s (HTTP %s)\n' "$task_label" "$task_status" >&2
        jq -c . "$task_file" >&2 || true
        exit 1
    fi
    printf 'PASS: %s\n' "$task_label"
}

task_admin_request() {
    local task_method="$1"
    local task_path="$2"
    local task_body_file="$3"
    local task_response_file="$4"
    local task_event_file="$task_tmp_dir/admin-event.json"
    jq -n --arg method "$task_method" --arg path "$task_path" \
        --rawfile body "$task_body_file" \
        '{rawPath:$path,requestContext:{http:{method:$method},authorizer:{jwt:{claims:{
          sub:"00000000-0000-4000-8000-00000000da7a",email:"dev-mail-smoke@example.invalid",
          "cognito:groups":"[admin]"}}}},body:$body}' > "$task_event_file"
    aws lambda invoke --profile "$task_profile" --region "$task_region" \
        --function-name "$task_admin_function" \
        --cli-binary-format raw-in-base64-out \
        --payload "fileb://${task_event_file}" \
        "$task_response_file" >/dev/null
}

task_bootstrap="$task_tmp_dir/bootstrap.json"
task_status="$(task_request GET /bootstrap "$task_bootstrap")"
task_expect "$task_status" 200 "$task_bootstrap" \
    '.state.storageMode == "SERVER_ONLY_V1" and .economySnapshot.wallet.gold == 0' \
    'isolated guest baseline'
task_player_id="$(jq -r '.state.playerId' "$task_bootstrap")"

task_progression="$task_tmp_dir/progression.json"
task_status="$(task_request GET /player-progression "$task_progression")"
task_expect "$task_status" 200 "$task_progression" \
    '.snapshot.profileState.profile.progressionVersion == .progression.version and .snapshot.wallet.gold == 0' \
    'coherent progression snapshot for the isolated guest'

task_save_body="$task_tmp_dir/save-body.json"
jq -c --arg requestId "$(uuidgen | tr '[:upper:]' '[:lower:]')" \
    '{requestId: $requestId, trigger: "ExplicitlyConfigured", expectedSnapshotVersion: (.snapshot.snapshotVersion // 0), snapshot: .snapshot}' \
    "$task_progression" > "$task_save_body"
task_save="$task_tmp_dir/save.json"
task_status="$(task_request POST /save-all "$task_save" "$task_save_body")"
task_expect "$task_status" 200 "$task_save" \
    '.snapshotVersion == .snapshot.snapshotVersion and .snapshot.wallet.gold == 0' \
    'full snapshot saved before mail claim'

task_future_save_body="$task_tmp_dir/future-save-body.json"
jq -c --arg requestId "$(uuidgen | tr '[:upper:]' '[:lower:]')" \
    '{requestId:$requestId,trigger:"FutureDisplayReason",expectedSnapshotVersion:.snapshotVersion,snapshot:.snapshot}' \
    "$task_save" > "$task_future_save_body"
task_future_save="$task_tmp_dir/future-save.json"
task_status="$(task_request POST /save-all "$task_future_save" "$task_future_save_body")"
task_expect "$task_status" 200 "$task_future_save" \
    '.replayed == false and .snapshotVersion == .snapshot.snapshotVersion and .snapshot.wallet.gold == 0' \
    'new save reason is accepted without changing the wallet'
task_future_save_replay="$task_tmp_dir/future-save-replay.json"
task_status="$(task_request POST /save-all "$task_future_save_replay" "$task_future_save_body")"
task_expect "$task_status" 200 "$task_future_save_replay" \
    '.replayed == true and .snapshotVersion == .snapshot.snapshotVersion and .snapshot.wallet.gold == 0' \
    'new save reason remains idempotent'

task_expires_at="$(($(date +%s) + 3600))"
task_send_body="$task_tmp_dir/send-body.json"
jq -nc --arg requestId "$(uuidgen | tr '[:upper:]' '[:lower:]')" \
    --arg playerId "$task_player_id" --argjson expiresAt "$task_expires_at" \
    '{requestId:$requestId,scope:"PLAYER",playerId:$playerId,itemId:"gold",quantity:7,
      title:{ko:"개발 우편 검증",en:"Dev mail smoke test",ja:"開発メール検証"},
      body:{ko:"우편 보상 수령 검증",en:"Mail reward claim verification",ja:"メール報酬の受取検証"},
      expiresAt:$expiresAt,reason:"Automated dev mail delivery verification"}' \
    > "$task_send_body"
task_admin_response="$task_tmp_dir/admin-response.json"
task_admin_request POST /v1/mails "$task_send_body" "$task_admin_response"
if ! jq -e --arg playerId "$task_player_id" \
    '.statusCode == 201 and (.body | fromjson | .mail.playerId == $playerId and .mail.itemId == "gold" and .mail.quantity == 7)' \
    "$task_admin_response" >/dev/null; then
    printf 'FAIL: admin Lambda could not send targeted dev mail.\n' >&2
    jq -c . "$task_admin_response" >&2 || true
    exit 1
fi
printf 'PASS: admin Lambda sent targeted dev mail\n'
task_mail_id="$(jq -r '.body | fromjson | .mail.mailId' "$task_admin_response")"

task_list="$task_tmp_dir/list.json"
task_status="$(task_request GET /mail "$task_list")"
task_expect "$task_status" 200 "$task_list" \
    '.items | any(.[]; .mailId == $mailId and .claimed == false)' \
    'targeted mail appears unclaimed' --arg mailId "$task_mail_id"

task_claim_body="$task_tmp_dir/claim-body.json"
jq -nc --arg mailId "$task_mail_id" \
    --arg requestId "$(uuidgen | tr '[:upper:]' '[:lower:]')" \
    --argjson version "$(jq '.snapshotVersion' "$task_future_save")" \
    '{mailId:$mailId,requestId:$requestId,expectedSnapshotVersion:$version}' \
    > "$task_claim_body"
task_claim="$task_tmp_dir/claim.json"
task_status="$(task_request POST /mail/claim "$task_claim" "$task_claim_body")"
task_expect "$task_status" 200 "$task_claim" \
    '.replayed == false and .snapshot.wallet.gold == 7 and (.snapshot.snapshotVersion | type == "number")' \
    'mail claim credits seven gold'

task_replay="$task_tmp_dir/replay.json"
task_status="$(task_request POST /mail/claim "$task_replay" "$task_claim_body")"
task_expect "$task_status" 200 "$task_replay" \
    '.replayed == true and .snapshot.wallet.gold == 7' \
    'same claim does not credit twice'

task_economy="$task_tmp_dir/economy.json"
task_status="$(task_request GET /economy "$task_economy")"
task_expect "$task_status" 200 "$task_economy" \
    '.wallet.gold == 7' 'mail reward persists after reload'

task_list_after="$task_tmp_dir/list-after.json"
task_status="$(task_request GET /mail "$task_list_after")"
task_expect "$task_status" 200 "$task_list_after" \
    '.items | any(.[]; .mailId == $mailId and .claimed == true)' \
    'mail appears claimed after reload' --arg mailId "$task_mail_id"

task_cancel_body="$task_tmp_dir/cancel-body.json"
jq -nc --arg requestId "$(uuidgen | tr '[:upper:]' '[:lower:]')" \
    '{requestId:$requestId,reason:"Automated dev cancellation verification"}' \
    > "$task_cancel_body"
task_claimed_cancel="$task_tmp_dir/claimed-cancel.json"
task_admin_request POST "/v1/mails/${task_mail_id}/cancel" \
    "$task_cancel_body" "$task_claimed_cancel"
task_expect "$(jq -r '.statusCode' "$task_claimed_cancel")" 409 "$task_claimed_cancel" \
    '.statusCode == 409 and (.body | fromjson | .error == "MAIL_ALREADY_CLAIMED")' \
    'claimed targeted mail cannot be cancelled'

task_second_send_body="$task_tmp_dir/second-send-body.json"
jq --arg requestId "$(uuidgen | tr '[:upper:]' '[:lower:]')" \
    '.requestId = $requestId' "$task_send_body" > "$task_second_send_body"
task_second_send="$task_tmp_dir/second-send.json"
task_admin_request POST /v1/mails "$task_second_send_body" "$task_second_send"
task_expect "$(jq -r '.statusCode' "$task_second_send")" 201 "$task_second_send" \
    '.statusCode == 201 and (.body | fromjson | .mail.itemId == "gold" and .mail.quantity == 7)' \
    'second targeted mail sent for cancellation'
task_second_mail_id="$(jq -r '.body | fromjson | .mail.mailId' "$task_second_send")"

task_list_before_cancel="$task_tmp_dir/list-before-cancel.json"
task_status="$(task_request GET /mail "$task_list_before_cancel")"
task_expect "$task_status" 200 "$task_list_before_cancel" \
    '.items | any(.[]; .mailId == $mailId and .claimed == false)' \
    'second targeted mail is available' --arg mailId "$task_second_mail_id"

task_dismiss_body="$task_tmp_dir/dismiss-body.json"
jq -nc --arg claimedMailId "$task_mail_id" --arg unclaimedMailId "$task_second_mail_id" \
    '{mailIds:[$claimedMailId,$unclaimedMailId]}' > "$task_dismiss_body"
task_dismiss="$task_tmp_dir/dismiss.json"
task_status="$(task_request POST /mail/dismiss-claimed "$task_dismiss" "$task_dismiss_body")"
task_expect "$task_status" 200 "$task_dismiss" \
    '.dismissedMailIds == [$claimedMailId]' \
    'only claimed mail is dismissed' --arg claimedMailId "$task_mail_id"
task_dismiss_replay="$task_tmp_dir/dismiss-replay.json"
task_status="$(task_request POST /mail/dismiss-claimed "$task_dismiss_replay" "$task_dismiss_body")"
task_expect "$task_status" 200 "$task_dismiss_replay" \
    '.dismissedMailIds == [$claimedMailId]' \
    'dismissal retry is idempotent' --arg claimedMailId "$task_mail_id"
task_list_dismissed="$task_tmp_dir/list-dismissed.json"
task_status="$(task_request GET /mail "$task_list_dismissed")"
task_expect "$task_status" 200 "$task_list_dismissed" \
    '(.items | all(.[]; .mailId != $claimedMailId)) and
     (.items | any(.[]; .mailId == $unclaimedMailId and .claimed == false))' \
    'claimed mail stays hidden while unclaimed mail remains' \
    --arg claimedMailId "$task_mail_id" --arg unclaimedMailId "$task_second_mail_id"

task_cancelled="$task_tmp_dir/cancelled.json"
task_admin_request POST "/v1/mails/${task_second_mail_id}/cancel" \
    "$task_cancel_body" "$task_cancelled"
task_expect "$(jq -r '.statusCode' "$task_cancelled")" 200 "$task_cancelled" \
    '.statusCode == 200 and (.body | fromjson | .mailId == $mailId and .replayed == false and (.cancelledAt | type == "number"))' \
    'unclaimed targeted mail cancelled' --arg mailId "$task_second_mail_id"

task_cancel_replay="$task_tmp_dir/cancel-replay.json"
task_admin_request POST "/v1/mails/${task_second_mail_id}/cancel" \
    "$task_cancel_body" "$task_cancel_replay"
task_expect "$(jq -r '.statusCode' "$task_cancel_replay")" 200 "$task_cancel_replay" \
    '.statusCode == 200 and (.body | fromjson | .mailId == $mailId and .replayed == true)' \
    'cancellation retry is idempotent' --arg mailId "$task_second_mail_id"

task_admin_history="$task_tmp_dir/admin-history.json"
task_admin_request GET /v1/mails "$task_cancel_body" "$task_admin_history"
task_expect "$(jq -r '.statusCode' "$task_admin_history")" 200 "$task_admin_history" \
    '.statusCode == 200 and (.body | fromjson | .items |
      (any(.[]; .mailId == $cancelledMailId and (.cancelledAt | type == "number"))) and
      (any(.[]; .mailId == $claimedMailId and (.claimedAt | type == "number"))))' \
    'admin history records claim and cancellation' \
    --arg cancelledMailId "$task_second_mail_id" --arg claimedMailId "$task_mail_id"

task_list_cancelled="$task_tmp_dir/list-cancelled.json"
task_status="$(task_request GET /mail "$task_list_cancelled")"
task_expect "$task_status" 200 "$task_list_cancelled" \
    '.items | all(.[]; .mailId != $mailId)' \
    'cancelled mail is hidden from recipient' --arg mailId "$task_second_mail_id"

task_claim_cancelled_body="$task_tmp_dir/claim-cancelled-body.json"
jq -nc --arg mailId "$task_second_mail_id" \
    --arg requestId "$(uuidgen | tr '[:upper:]' '[:lower:]')" \
    --argjson version "$(jq '.snapshot.snapshotVersion' "$task_claim")" \
    '{mailId:$mailId,requestId:$requestId,expectedSnapshotVersion:$version}' \
    > "$task_claim_cancelled_body"
task_claim_cancelled="$task_tmp_dir/claim-cancelled.json"
task_status="$(task_request POST /mail/claim "$task_claim_cancelled" "$task_claim_cancelled_body")"
task_expect "$task_status" 409 "$task_claim_cancelled" \
    '.error == "MAIL_CANCELLED"' 'cancelled mail cannot be claimed'

task_economy_after_cancel="$task_tmp_dir/economy-after-cancel.json"
task_status="$(task_request GET /economy "$task_economy_after_cancel")"
task_expect "$task_status" 200 "$task_economy_after_cancel" \
    '.wallet.gold == 7' 'cancellation preserves previously claimed reward'

task_coded_send_body="$task_tmp_dir/coded-send-body.json"
jq -nc --arg requestId "$(uuidgen | tr '[:upper:]' '[:lower:]')" \
    --arg playerId "$task_player_id" --argjson expiresAt "$task_expires_at" \
    '{requestId:$requestId,scope:"PLAYER",playerId:$playerId,itemId:"gold",quantity:7,
      titleCode:"MAIL_GIFT_THANKS",bodyCode:"MAIL_GIFT_THANKS",
      expiresAt:$expiresAt,reason:"Automated dev coded mail verification"}' \
    > "$task_coded_send_body"
task_coded_send="$task_tmp_dir/coded-send.json"
task_admin_request POST /v1/mails "$task_coded_send_body" "$task_coded_send"
task_expect "$(jq -r '.statusCode' "$task_coded_send")" 201 "$task_coded_send" \
    '.statusCode == 201 and (.body | fromjson | .mail.titleCode == "MAIL_GIFT_THANKS" and .mail.bodyCode == "MAIL_GIFT_THANKS")' \
    'admin accepted client-owned message code'
task_coded_mail_id="$(jq -r '.body | fromjson | .mail.mailId' "$task_coded_send")"

task_coded_list="$task_tmp_dir/coded-list.json"
task_status="$(task_request GET /mail "$task_coded_list" '' keys-v1)"
task_expect "$task_status" 200 "$task_coded_list" \
    '.items | any(.[]; .mailId == $mailId and .title == {code:"MAIL_GIFT_THANKS"} and .body == {code:"MAIL_GIFT_THANKS"})' \
    'code-aware client receives codes only' --arg mailId "$task_coded_mail_id"
task_legacy_list="$task_tmp_dir/coded-legacy-list.json"
task_status="$(task_request GET /mail "$task_legacy_list")"
task_expect "$task_status" 200 "$task_legacy_list" \
    '.items | any(.[]; .mailId == $mailId and (.title.ko | type == "string") and (.body.ko | type == "string"))' \
    'legacy client receives a readable fallback' --arg mailId "$task_coded_mail_id"

task_coded_claim_body="$task_tmp_dir/coded-claim-body.json"
jq -nc --arg mailId "$task_coded_mail_id" \
    --arg requestId "$(uuidgen | tr '[:upper:]' '[:lower:]')" \
    --argjson version "$(jq '.snapshot.snapshotVersion' "$task_claim")" \
    '{mailId:$mailId,requestId:$requestId,expectedSnapshotVersion:$version}' > "$task_coded_claim_body"
task_coded_claim="$task_tmp_dir/coded-claim.json"
task_status="$(task_request POST /mail/claim "$task_coded_claim" "$task_coded_claim_body" keys-v1)"
task_expect "$task_status" 200 "$task_coded_claim" \
    '.replayed == false and .snapshot.wallet.gold == 14' 'coded mail reward can be claimed'
task_coded_replay="$task_tmp_dir/coded-replay.json"
task_status="$(task_request POST /mail/claim "$task_coded_replay" "$task_coded_claim_body" keys-v1)"
task_expect "$task_status" 200 "$task_coded_replay" \
    '.replayed == true and .snapshot.wallet.gold == 14' 'coded mail claim remains idempotent'

task_future_send_body="$task_tmp_dir/future-send-body.json"
jq --arg requestId "$(uuidgen | tr '[:upper:]' '[:lower:]')" \
    '.requestId = $requestId | .titleCode = "MAIL_FUTURE_DEV_VERIFICATION" | .bodyCode = "MAIL_FUTURE_DEV_VERIFICATION"' \
    "$task_coded_send_body" > "$task_future_send_body"
task_future_send="$task_tmp_dir/future-send.json"
task_admin_request POST /v1/mails "$task_future_send_body" "$task_future_send"
task_expect "$(jq -r '.statusCode' "$task_future_send")" 201 "$task_future_send" \
    '.statusCode == 201 and (.body | fromjson | .mail.titleCode == "MAIL_FUTURE_DEV_VERIFICATION")' \
    'future message code needs no server inventory'
task_future_mail_id="$(jq -r '.body | fromjson | .mail.mailId' "$task_future_send")"
task_future_list="$task_tmp_dir/future-list.json"
task_status="$(task_request GET /mail "$task_future_list" '' keys-v1)"
task_expect "$task_status" 200 "$task_future_list" \
    '.items | any(.[]; .mailId == $mailId and .title == {code:"MAIL_FUTURE_DEV_VERIFICATION"})' \
    'future message code reaches the client' --arg mailId "$task_future_mail_id"

printf 'Dev mail smoke test completed for player %s, claimed mail %s, cancelled mail %s.\n' \
    "$task_player_id" "$task_mail_id" "$task_second_mail_id"
