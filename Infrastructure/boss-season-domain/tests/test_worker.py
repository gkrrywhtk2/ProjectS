import importlib.util
from pathlib import Path
import sys
import unittest
from types import SimpleNamespace
from unittest.mock import Mock, patch

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "boss-season-domain/python"))
from project_s_boss.domain import BossError

spec = importlib.util.spec_from_file_location("boss_worker", ROOT / "boss-season-worker/src/handler.py")
worker = importlib.util.module_from_spec(spec)
spec.loader.exec_module(worker)


class WorkerOrchestrationTests(unittest.TestCase):
    def setUp(self):
        self.seasons, self.settlement = Mock(), Mock()
        self.seasons.current.return_value = {"current": {"endsAt": 5000}, "automationEnabled": False}
        self.seasons.now.return_value = 1000
        self.context = SimpleNamespace(get_remaining_time_in_millis=lambda: 60000)

    def test_paused_transition_still_resumes_expired_settlement_lease(self):
        workflow = Mock()
        workflow.exceptions.ExecutionAlreadyExists = type("ExecutionAlreadyExists", (Exception,), {})
        job = {"phase": "DELIVERING", "lastProgressAt": 900, "leaseUntil": 0, "version": 12}
        with patch.object(worker, "services", return_value=(self.seasons, self.settlement)), \
             patch.object(worker, "query", return_value={"Items": [{"seasonId": "season-01"}]}), \
             patch.object(worker, "get", return_value=job), patch.object(worker, "metric"), \
             patch.object(worker.boto3, "client", return_value=workflow), \
             patch.dict(worker.os.environ, {"WORKFLOW_ARN": "test-workflow"}):
            first = worker.lambda_handler({"action": "coordinate"}, self.context)
            name = workflow.start_execution.call_args.kwargs["name"]
            self.assertEqual(first, {"enabled": False, "started": 1})
            self.seasons.advance.assert_not_called()
            self.seasons.now.return_value += 60
            worker.lambda_handler({"action": "coordinate"}, self.context)
            self.assertNotEqual(workflow.start_execution.call_args.kwargs["name"], name)
            job["leaseUntil"] = 2000
            self.assertEqual(worker.lambda_handler({"action": "coordinate"}, self.context)["started"], 0)

    def test_automation_state_is_published_for_monitoring(self):
        with patch.object(worker, "services", return_value=(self.seasons, self.settlement)), \
             patch.object(worker, "query", return_value={"Items": []}), \
             patch.object(worker, "metric") as metric, patch.object(worker.boto3, "client"), \
             patch.dict(worker.os.environ, {"WORKFLOW_ARN": "test-workflow"}):
            worker.lambda_handler({"action": "coordinate"}, self.context)
            metric.assert_any_call("SeasonAutomationDisabled", 1)
            self.seasons.current.return_value["automationEnabled"] = True
            self.seasons.advance.return_value = False
            worker.lambda_handler({"action": "coordinate"}, self.context)
            metric.assert_any_call("SeasonAutomationDisabled", 0)

    def test_permanent_error_is_recorded_and_signals_workflow_failure(self):
        self.settlement.step.side_effect = BossError("BOSS_AWARD_PROGRESS_INCONSISTENT")
        with patch.object(worker, "services", return_value=(self.seasons, self.settlement)), patch.object(worker, "metric"):
            result = worker.lambda_handler({"action": "step", "seasonId": "season-01", "executionId": "run", "steps": 3}, self.context)
        self.assertTrue(result["failed"])
        self.assertFalse(result["more"])
        self.settlement.fail.assert_called_once_with("season-01", "run", "BOSS_AWARD_PROGRESS_INCONSISTENT")

    def test_busy_duplicate_does_not_fail_the_lease_owner(self):
        self.settlement.step.side_effect = BossError("BOSS_SETTLEMENT_BUSY")
        with patch.object(worker, "services", return_value=(self.seasons, self.settlement)), patch.object(worker, "metric"):
            result = worker.lambda_handler({"action": "step", "seasonId": "season-01", "executionId": "other"}, self.context)
        self.assertFalse(result["more"])
        self.assertNotIn("failed", result)
        self.settlement.fail.assert_not_called()

    def test_bounded_workflow_releases_lease_for_the_next_execution(self):
        self.settlement.step.return_value = True
        with patch.object(worker, "services", return_value=(self.seasons, self.settlement)):
            result = worker.lambda_handler({"action": "step", "seasonId": "season-01", "executionId": "run", "steps": 399}, self.context)
        self.assertFalse(result["more"])
        self.settlement.release.assert_called_once_with("season-01", "run")
