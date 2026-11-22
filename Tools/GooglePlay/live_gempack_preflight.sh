#!/usr/bin/env bash
# Read-only preflight for the live gem-pack rollout. Makes no changes to AWS.
# Usage (from the ProjectS folder): bash Tools/GooglePlay/live_gempack_preflight.sh
set -uo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."
profile="${PROJECT_S_AWS_PROFILE:-easy-calendar-dev}"
region="${PROJECT_S_AWS_REGION:-ap-northeast-2}"
out="Builds/GooglePlay/live_gempack_preflight.txt"
mkdir -p "$(dirname "$out")"
aws_=(aws --profile "$profile" --region "$region")
{
  echo "== $(date -u +%FT%TZ) preflight (read-only) =="
  echo "-- caller"; "${aws_[@]}" sts get-caller-identity --query '{Account:Account}' --output json 2>&1
  for s in project-s-live-admin-control-plane project-s-live-boss-season-domain \
           project-s-live-country-lookup project-s-live-google-play-iap-layer project-s-live-guest-crud; do
    echo "-- stack $s"
    "${aws_[@]}" cloudformation describe-stacks --stack-name "$s" \
      --query 'Stacks[0].{Status:StackStatus,Updated:LastUpdatedTime,Params:Parameters[?!contains(ParameterKey,`Secret`) && !contains(ParameterKey,`Key`)].[ParameterKey,ParameterValue]}' \
      --output json 2>&1
  done
  echo "-- service mode"
  "${aws_[@]}" dynamodb scan --table-name project-s-live-service-control --output json 2>&1 | head -c 2000
  echo
  echo "-- guest-crud lambda env flags (GOOGLE_PLAY_LIVE* only)"
  fn="$("${aws_[@]}" cloudformation describe-stack-resources --stack-name project-s-live-guest-crud \
        --query "StackResources[?ResourceType=='AWS::Lambda::Function'].PhysicalResourceId" --output text 2>&1)"
  for f in $fn; do
    echo "  $f"
    "${aws_[@]}" lambda get-function-configuration --function-name "$f" \
      --query 'Environment.Variables' --output json 2>/dev/null | grep -E 'GOOGLE_PLAY_LIVE' || true
  done
} | tee "$out"
echo "Saved: $out"
