#!/usr/bin/env bash

set -euo pipefail

task_script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_infrastructure_dir="$(cd "$task_script_dir/.." && pwd)"
task_source_dir="$task_infrastructure_dir/admin-api/src"
task_output_dir="${PROJECT_S_ADMIN_API_OUTPUT_DIR:-$task_infrastructure_dir/admin-api/dist}"
task_output_file="$task_output_dir/admin-api.zip"

python3 "$task_script_dir/sync_mail_reward_catalog.py" --check
python3 "$task_script_dir/sync_stage_ids.py" --check

command -v zip >/dev/null 2>&1 || {
    printf 'ERROR: zip is required.\n' >&2
    exit 1
}

mkdir -p "$task_output_dir"
rm -f -- "$task_output_file"
(
    cd "$task_source_dir"
    zip -q -r "$task_output_file" . -x '__pycache__/*' '*.pyc'
)

printf 'Packaged Admin API: %s\n' "$task_output_file"
