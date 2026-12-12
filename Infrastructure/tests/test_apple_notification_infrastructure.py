"""Safety properties of the unconnected Apple notification infrastructure."""
import unittest
from pathlib import Path

import yaml


class CfnLoader(yaml.SafeLoader):
    pass


def intrinsic(loader, suffix, node):
    if isinstance(node, yaml.ScalarNode):
        value = loader.construct_scalar(node)
    elif isinstance(node, yaml.SequenceNode):
        value = loader.construct_sequence(node)
    else:
        value = loader.construct_mapping(node)
    return {suffix: value}


CfnLoader.add_multi_constructor("!", intrinsic)
ROOT = Path(__file__).resolve().parents[2]


class AppleNotificationInfrastructureTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.template = yaml.load((ROOT / "Infrastructure/cloudformation/project-s-apple-iap-notifications.yml").read_text(),
                                 Loader=CfnLoader)

    def test_all_notification_workers_are_disabled_by_default(self):
        params = self.template["Parameters"]
        for name in ("EnableSandboxDrain", "EnableProductionDrain", "EnableSandboxHistory", "EnableProductionHistory"):
            self.assertEqual(params[name]["Default"], "false")
            self.assertEqual(set(params[name]["AllowedValues"]), {"true", "false"})
        self.assertIn("EnabledWorkersRequireAlertTopic", self.template["Rules"])
        self.assertIn("ProductionHistoryRequiresDrain", self.template["Rules"])

    def test_receivers_are_separate_and_cannot_read_purchase_api_secrets(self):
        resources = self.template["Resources"]
        for name, expected in (("SandboxReceiver", "Sandbox"), ("ProductionReceiver", "Production")):
            fn = resources[name]["Properties"]
            self.assertEqual(fn["Environment"]["Variables"]["APPLE_NOTIFICATION_ENVIRONMENT"], expected)
            self.assertEqual(fn["Environment"]["Variables"]["APPLE_NOTIFICATION_TABLE_NAME"], "project-s-live-player-state")
        receiver_policy = str(resources["ReceiverRole"]["Properties"]["Policies"])
        self.assertNotIn("secretsmanager", receiver_policy)
        self.assertIn("dynamodb:TransactWriteItems", receiver_policy)

    def test_only_post_integrations_are_exposed_and_signatures_are_required(self):
        resources = self.template["Resources"]
        for name in ("SandboxMethod", "ProductionMethod"):
            props = resources[name]["Properties"]
            self.assertEqual(props["HttpMethod"], "POST")
            self.assertEqual(props["Integration"]["Type"], "AWS_PROXY")
        for name in ("SandboxReceiver", "ProductionReceiver"):
            self.assertIn("project_s_apple_notification_receiver", resources[name]["Properties"]["Code"]["ZipFile"])
        self.assertIn("ThrottlingRateLimit", str(resources["NotificationDeployment"]))

    def test_reconciliation_failures_and_missed_worker_runs_are_observable(self):
        resources = self.template["Resources"]
        for name in ("SandboxDrainErrors", "ProductionDrainErrors", "SandboxHistoryErrors", "ProductionHistoryErrors",
                     "SandboxDrainMissing", "ProductionDrainMissing", "ApiServerErrors"):
            self.assertEqual(resources[name]["Type"], "AWS::CloudWatch::Alarm")
            self.assertIn("AlarmActions", resources[name]["Properties"])
        for name in ("SandboxDrain", "ProductionDrain", "SandboxHistory", "ProductionHistory"):
            self.assertNotIn("ReservedConcurrentExecutions", resources[name]["Properties"])


if __name__ == "__main__":
    unittest.main()
