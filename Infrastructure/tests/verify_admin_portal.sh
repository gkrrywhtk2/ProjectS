#!/usr/bin/env bash

set -euo pipefail

task_test_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_infrastructure_dir="$(cd "$task_test_dir/.." && pwd)"
task_repository_dir="$(cd "$task_infrastructure_dir/.." && pwd)"
task_python="${PROJECT_S_TEST_PYTHON:-python3}"
export PYTHONPATH="$task_infrastructure_dir/boss-season-domain/python${PYTHONPATH:+:$PYTHONPATH}"
if ! "$task_python" -c 'import boto3, moto' 2>/dev/null; then
    printf 'Install Infrastructure/boss-season-domain/requirements-test.txt in the selected Python environment (PROJECT_S_TEST_PYTHON).\n' >&2
    exit 1
fi

PYTHONPYCACHEPREFIX=/tmp/project-s-admin-pycache \
    "$task_python" -m unittest discover -s "$task_infrastructure_dir/admin-api/tests" -p 'test_*.py' -v
PYTHONPYCACHEPREFIX=/tmp/project-s-admin-pycache \
    "$task_python" -m unittest discover -s "$task_test_dir" -p 'test_*.py' -v
PYTHONPYCACHEPREFIX=/tmp/project-s-admin-pycache \
    "$task_python" -m unittest discover -s "$task_infrastructure_dir/boss-season-domain/tests" -p 'test_*.py' -v

ruby -e 'require "yaml"; ARGV.each { |file| YAML.load_file(file); puts "parsed #{file}" }' \
    "$task_infrastructure_dir/cloudformation/project-s-admin-control-plane.yml" \
    "$task_infrastructure_dir/cloudformation/project-s-admin-edge.yml" \
    "$task_infrastructure_dir/cloudformation/project-s-admin-portal.yml" \
    "$task_infrastructure_dir/cloudformation/project-s-dev-admin-portal.yml" \
    "$task_infrastructure_dir/cloudformation/project-s-dev-guest-crud.yml" \
    "$task_infrastructure_dir/cloudformation/project-s-boss-season-domain.yml" \
    "$task_infrastructure_dir/cloudformation/project-s-boss-season-worker.yml"

bash -n "$task_infrastructure_dir/scripts/package_admin_api.sh"
bash -n "$task_infrastructure_dir/scripts/deploy_admin_portal.sh"
bash -n "$task_infrastructure_dir/scripts/deploy_dev_admin_portal.sh"
bash -n "$task_infrastructure_dir/scripts/deploy_boss_season.sh"
bash -n "$task_infrastructure_dir/scripts/verify_boss_layers.sh"
bash "$task_infrastructure_dir/scripts/package_admin_api.sh"
"$task_python" "$task_infrastructure_dir/scripts/package_boss_season.py"

(
    cd "$task_repository_dir/AdminPortal"
    npm run typecheck
    npm test
    npm run build
)
