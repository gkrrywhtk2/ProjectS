#!/usr/bin/env bash
# Read-only release check: admin, game and worker must use the same domain archive.
set -euo pipefail
task_script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
python3 "$task_script_dir/package_boss_season.py"
task_zip="$task_script_dir/../boss-season-domain/dist/domain.zip"
task_expected_hash="$(python3 - "$task_zip" <<'PY'
import base64, hashlib, pathlib, sys
print(base64.b64encode(hashlib.sha256(pathlib.Path(sys.argv[1]).read_bytes()).digest()).decode())
PY
)"
task_aws=(aws --region "${PROJECT_S_AWS_REGION:-ap-northeast-2}")
if [[ -n "${PROJECT_S_AWS_PROFILE:-}" ]]; then
    task_aws+=(--profile "$PROJECT_S_AWS_PROFILE")
fi
if [[ "$#" -eq 0 ]]; then
    printf 'At least one domain layer ARN is required.\n' >&2
    exit 1
fi
for task_layer in "$@"; do
    task_actual_hash="$("${task_aws[@]}" lambda get-layer-version-by-arn --arn "$task_layer" \
        --query Content.CodeSha256 --output text)"
    if [[ "$task_actual_hash" != "$task_expected_hash" ]]; then
        printf 'Boss season domain differs from this checkout: %s. Deploy the matching domain, game API and worker first.\n' "$task_layer" >&2
        exit 1
    fi
done
