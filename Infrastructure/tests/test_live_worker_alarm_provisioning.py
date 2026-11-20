"""CloudFormation alarm lifecycle for disabled internal billing workers."""
from pathlib import Path
import unittest

import yaml


class CfnLoader(yaml.SafeLoader):
    pass


def intrinsic(loader, tag, node):
    if isinstance(node, yaml.ScalarNode):
        value = loader.construct_scalar(node)
    elif isinstance(node, yaml.SequenceNode):
        value = loader.construct_sequence(node, deep=True)
    else:
        value = loader.construct_mapping(node, deep=True)
    return {tag: value}


CfnLoader.add_multi_constructor("!", intrinsic)


class LiveWorkerAlarmProvisioningTests(unittest.TestCase):
    def check_template(self, filename, enabled, provision, condition, create_condition, prefix):
        path = Path(__file__).resolve().parents[1] / "cloudformation" / filename
        template = yaml.load(path.read_text(), Loader=CfnLoader)
        self.assertEqual(template["Parameters"][enabled]["Default"], "false")
        self.assertEqual(template["Parameters"][provision]["Default"], "false")
        self.assertEqual(template["Conditions"][create_condition], {
            "Or": [{"Condition": condition}, {"Equals": [{"Ref": provision}, "true"]}]})
        self.assertEqual(template["Rules"]["AlertsRequiredForEnabledWorker"]["RuleCondition"], {
            "Or": [{"Equals": [{"Ref": enabled}, "true"]}, {"Equals": [{"Ref": provision}, "true"]}]})
        rule = template["Resources"][prefix + "Schedule"]["Properties"]
        self.assertEqual(rule["State"], {"If": [condition, "ENABLED", "DISABLED"]})
        for name in (prefix + "WorkerErrorAlarm", prefix + "WorkerMissingAlarm"):
            alarm = template["Resources"][name]
            self.assertEqual(alarm["Condition"], create_condition)
            self.assertEqual(alarm["Properties"]["ActionsEnabled"], {"If": [condition, True, False]})
            self.assertEqual(alarm["Properties"]["AlarmActions"], [{"Ref": "AlertTopicArn"}])
        missing = template["Resources"][prefix + "WorkerMissingAlarm"]["Properties"]
        self.assertEqual(missing["TreatMissingData"], {"If": [condition, "breaching", "notBreaching"]})
        error = template["Resources"][prefix + "WorkerErrorAlarm"]["Properties"]
        self.assertEqual(error["TreatMissingData"], "notBreaching")

        def resolve(value, params):
            if not isinstance(value, dict) or len(value) != 1:
                return value
            name, arg = next(iter(value.items()))
            if name == "Ref":
                return params[arg]
            if name == "Condition":
                return resolve(template["Conditions"][arg], params)
            if name == "Equals":
                return resolve(arg[0], params) == resolve(arg[1], params)
            if name == "Not":
                return not resolve(arg[0], params)
            if name == "Or":
                return any(resolve(item, params) for item in arg)
            if name == "If":
                return resolve(arg[1] if resolve({"Condition": arg[0]}, params) else arg[2], params)
            raise AssertionError("Unexpected intrinsic " + name)

        for run, stage in ((False, False), (False, True), (True, False), (True, True)):
            params = {enabled: str(run).lower(), provision: str(stage).lower(), "AlertTopicArn": ""}
            with self.subTest(worker=prefix, run=run, stage=stage):
                self.assertEqual(resolve(template["Conditions"][create_condition], params), run or stage)
                self.assertEqual(resolve(rule["State"], params), "ENABLED" if run else "DISABLED")
                self.assertEqual(resolve(missing["ActionsEnabled"], params), run)
                self.assertEqual(resolve(error["ActionsEnabled"], params), run)
                self.assertEqual(resolve(missing["TreatMissingData"], params), "breaching" if run else "notBreaching")
                required = resolve(template["Rules"]["AlertsRequiredForEnabledWorker"]["RuleCondition"], params)
                assertion = template["Rules"]["AlertsRequiredForEnabledWorker"]["Assertions"][0]["Assert"]
                self.assertEqual(required, run or stage)
                self.assertFalse(resolve(assertion, params))
                params["AlertTopicArn"] = "arn:aws:sns:ap-northeast-2:123456789012:test"
                self.assertTrue(resolve(assertion, params))

    def test_consume_alarms_can_be_staged_without_actions_or_schedule(self):
        self.check_template("project-s-google-play-live-consume-worker.yml", "EnableConsumeRetry",
                            "ProvisionConsumeAlarms", "ConsumeRetryEnabled", "CreateConsumeAlarms", "Consume")

    def test_void_alarms_can_be_staged_without_actions_or_schedule(self):
        self.check_template("project-s-google-play-live-void-worker.yml", "EnableVoidReconciliation",
                            "ProvisionVoidAlarms", "ReconciliationEnabled", "CreateVoidAlarms", "Void")


if __name__ == "__main__":
    unittest.main()
