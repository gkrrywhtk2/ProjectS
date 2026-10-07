#!/usr/bin/env bash

set -euo pipefail

task_test_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
task_infrastructure_dir="$(cd "$task_test_dir/.." && pwd)"
task_repository_dir="$(cd "$task_infrastructure_dir/.." && pwd)"

PYTHONPYCACHEPREFIX=/tmp/project-s-admin-pycache \
    python3 -m unittest discover -s "$task_infrastructure_dir/admin-api/tests" -p 'test_*.py' -v
PYTHONPYCACHEPREFIX=/tmp/project-s-admin-pycache \
    python3 -m unittest discover -s "$task_test_dir" -p 'test_*.py' -v

ruby -e 'require "yaml"; ARGV.each { |file| YAML.load_file(file); puts "parsed #{file}" }' \
    "$task_infrastructure_dir/cloudformation/project-s-admin-control-plane.yml" \
    "$task_infrastructure_dir/cloudformation/project-s-admin-edge.yml" \
    "$task_infrastructure_dir/cloudformation/project-s-admin-portal.yml" \
    "$task_infrastructure_dir/cloudformation/project-s-dev-admin-portal.yml" \
    "$task_infrastructure_dir/cloudformation/project-s-dev-guest-crud.yml"

bash -n "$task_infrastructure_dir/scripts/package_admin_api.sh"
bash -n "$task_infrastructure_dir/scripts/deploy_admin_portal.sh"
bash -n "$task_infrastructure_dir/scripts/deploy_dev_admin_portal.sh"
bash "$task_infrastructure_dir/scripts/package_admin_api.sh"

(
    cd "$task_repository_dir/AdminPortal"
    npm run typecheck
    npm test
    npm run build
)
