import ast
import copy
from pathlib import Path
import sys
import time
import unittest
from unittest.mock import Mock, patch

import boto3
from botocore.exceptions import ClientError
from moto import mock_aws

from test_profile_language import profile_namespace, TEMPLATE

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "country-lookup/python"))
import project_s_country as country


class CountryLookupTests(unittest.TestCase):
    def test_trusted_gateway_source_ip_for_both_gateway_formats(self):
        for context, expected in [
            ({"identity": {"sourceIp": "8.8.8.8"}}, "8.8.8.8"),
            ({"http": {"sourceIp": "2001:4860:4860::8888"}}, "2001:4860:4860::8888"),
            ({"identity": {"sourceIp": "::ffff:8.8.8.8"}}, "8.8.8.8"),
        ]:
            reader = Mock()
            reader.get.return_value = {"country": {"iso_code": "kr"}}
            with self.subTest(context=context), patch.object(country, "_reader", return_value=reader):
                event = {"requestContext": context, "headers": {"X-Forwarded-For": "1.1.1.1"},
                         "body": '{"countryCode":"US","languageCode":"en"}'}
                self.assertEqual(country.country_from_event(event), "KR")
                reader.get.assert_called_once_with(expected)

    def test_client_headers_and_nonpublic_addresses_cannot_set_country(self):
        for source in (None, "", "invalid", "127.0.0.1", "10.0.0.1", "192.168.1.1", "::1", "224.0.0.1"):
            with self.subTest(source=source), patch.object(country, "_reader") as reader:
                event = {"requestContext": {"identity": {"sourceIp": source}},
                         "headers": {"CloudFront-Viewer-Country": "KR", "X-Forwarded-For": "8.8.8.8"}}
                self.assertEqual(country.country_from_event(event), "")
                reader.assert_not_called()

    def test_missing_country_and_database_failure_do_not_block_login(self):
        event = {"requestContext": {"identity": {"sourceIp": "8.8.8.8"}}}
        for record in (None, {}, {"country": {"iso_code": "ZZ"}}, {"country": {"iso_code": "USA"}}):
            with patch.object(country, "_reader", return_value=Mock(get=Mock(return_value=record))):
                self.assertEqual(country.country_from_event(event), "")
        with patch.object(country, "_reader", side_effect=RuntimeError("broken database")):
            with self.assertLogs(country.LOG, level="WARNING") as logs:
                self.assertEqual(country.country_from_event(event), "")
            self.assertNotIn("8.8.8.8", str(logs.output))


@mock_aws
class SavedCountryTests(unittest.TestCase):
    def setUp(self):
        resource = boto3.resource("dynamodb", region_name="ap-northeast-2")
        self.table = resource.create_table(TableName="players", BillingMode="PAY_PER_REQUEST",
            AttributeDefinitions=[{"AttributeName": key, "AttributeType": "S"} for key in ("pk", "sk")],
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}])
        self.key = {"pk": "player#test", "sk": "state"}
        self.state = {**self.key, "playerId": "test", "version": 1,
                      "profile": {"displayName": "Player", "equippedProfileIconId": "3", "languageCode": "en"}}
        self.table.put_item(Item=self.state)
        text = TEMPLATE.read_text()
        code = text.split("      Code:\n        ZipFile: |\n", 1)[1].split("\n  GuestCrudFunctionLogGroup:", 1)[0]
        code = "\n".join(line[10:] if line.startswith("          ") else line for line in code.splitlines())
        nodes = [node for node in ast.parse(code).body
                 if isinstance(node, ast.FunctionDef) and node.name == "record_login_country"]
        self.ns = profile_namespace()
        self.ns.update(TABLE=self.table, time=time, ClientError=ClientError,
            state_key=lambda _: self.key, get_state=lambda _: self.load(), country_from_event=lambda _: "KR")
        exec(compile(ast.Module(body=nodes, type_ignores=[]), str(TEMPLATE), "exec"), self.ns)

    def load(self):
        return self.table.get_item(Key=self.key, ConsistentRead=True)["Item"]

    def test_country_saved_versioned_and_exposed_separately_from_language(self):
        state = self.ns["record_login_country"]("test", self.state, {})
        self.assertEqual(state["profile"]["countryCode"], "KR")
        self.assertEqual(state["profile"]["languageCode"], "en")
        self.assertEqual(state["version"], 2)
        self.assertEqual(state["countrySource"], "IP")
        self.assertEqual(self.ns["public_state"](state)["profile"]["countryCode"], "KR")
        self.assertEqual(self.ns["user_directory_item"](state)["countryCode"], "KR")
        self.assertEqual(self.ns["record_login_country"]("test", state, {})["version"], 2)

    def test_lookup_failure_keeps_previous_country(self):
        state = self.ns["record_login_country"]("test", self.state, {})
        self.ns["country_from_event"] = lambda _: ""
        self.assertEqual(self.ns["record_login_country"]("test", state, {}), state)
        self.assertEqual(self.load()["profile"]["countryCode"], "KR")

    def test_country_update_retries_without_overwriting_concurrent_profile_save(self):
        updated = copy.deepcopy(self.state)
        updated["version"] = 2
        updated["profile"].update(displayName="New Name", equippedProfileIconId="7")
        self.table.put_item(Item=updated)
        state = self.ns["record_login_country"]("test", self.state, {})
        self.assertEqual(state["version"], 3)
        self.assertEqual(state["profile"], {**updated["profile"], "countryCode": "KR"})

    def test_profile_and_snapshot_projections_cannot_spoof_country(self):
        self.state["profile"]["countryCode"] = "KR"
        projection = self.ns["sanitized_profile_projection"]({"profile": {
            "displayName": "New Name", "equippedProfileIconId": "4", "languageCode": "ja", "countryCode": "US"}})
        self.assertNotIn("countryCode", projection)
        profile = self.ns["profile_with_projection"](self.state, projection)
        self.assertEqual(profile["countryCode"], "KR")
        self.assertEqual(profile["languageCode"], "ja")


if __name__ == "__main__":
    unittest.main()
