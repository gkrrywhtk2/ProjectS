import copy
import importlib.util
import json
from pathlib import Path
import sys
import tempfile
import unittest
import zipfile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "boss-season-domain/python"))
from project_s_localization import LanguagePolicy, POLICY


class LocalizationContractTests(unittest.TestCase):
    def expanded_policy(self):
        contract = json.loads((ROOT / "boss-season-domain/python/project_s_languages.json").read_text())
        code = "zz-TEST"
        self.assertNotIn(code, contract["releasedLanguageCodes"])
        contract["releasedLanguageCodes"].append(code)
        contract["languages"].append({
            "code": code, "state": "released", "fallbackCode": "en", "aliases": []
        })
        return LanguagePolicy(contract)

    def test_new_language_is_accepted_from_data_without_new_branches(self):
        policy = self.expanded_policy()
        self.assertEqual(len(policy.codes), len(POLICY.codes) + 1)
        self.assertTrue(policy.supports("zz-TEST"))
        for code in policy.codes:
            self.assertTrue(policy.supports(code))
        for code in ("unknown", "EN", 1, None):
            self.assertFalse(policy.supports(code))

    def test_new_message_entries_preserve_old_fields(self):
        policy = self.expanded_policy()
        text = {"ko": "기존", "en": "Old", "ja": "既存", "fr": "Nouveau"}
        wire = policy.wire(text)
        self.assertEqual(wire["ko"], text["ko"])
        self.assertEqual(wire["en"], text["en"])
        self.assertEqual(wire["ja"], text["ja"])
        self.assertEqual(next(e["text"] for e in wire["entries"] if e["locale"] == "fr"), "Nouveau")
        self.assertNotIn("fr", {key: value for key, value in wire.items() if key != "entries"})
        self.assertEqual(policy.resolve(text, "fr"), "Nouveau")
        self.assertEqual(policy.resolve({"en": "Fallback"}, "fr"), "Fallback")

    def test_released_inventory_and_default_copy_are_complete(self):
        for key in ("mail.default_title", "mail.default_body"):
            self.assertEqual(set(POLICY.default_text(key)), set(POLICY.codes))
            self.assertTrue(all(POLICY.default_text(key).values()))

    def test_bad_contract_fallback_is_rejected(self):
        contract = json.loads((ROOT / "boss-season-domain/python/project_s_languages.json").read_text())
        broken = copy.deepcopy(contract)
        broken["languages"][0]["fallbackCode"] = broken["languages"][0]["code"]
        with self.assertRaises(ValueError):
            LanguagePolicy(broken)

    def test_domain_archive_contains_the_contract_and_bootstrap_defaults(self):
        spec = importlib.util.spec_from_file_location("package_boss_season", ROOT / "scripts/package_boss_season.py")
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        with tempfile.TemporaryDirectory() as directory:
            output = Path(directory) / "domain.zip"
            module.package(ROOT / "boss-season-domain/python", output, "python/")
            with zipfile.ZipFile(output) as archive:
                for name in ("project_s_locale_code.py", "project_s_localization.py", "project_s_languages.json", "project_s_localized_defaults.json"):
                    self.assertIn("python/" + name, archive.namelist())

    def test_adding_client_languages_does_not_change_the_admin_reward_catalog(self):
        spec = importlib.util.spec_from_file_location("sync_mail_reward_catalog", ROOT / "scripts/sync_mail_reward_catalog.py")
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        document = json.loads((ROOT.parent / "Docs/BackendContent/mail-rewards.v1.json").read_text())
        content = json.loads((ROOT.parent / "Docs/BackendContent/content.v1.json").read_text())
        game = (ROOT / "cloudformation/project-s-dev-guest-crud.yml").read_text()
        admin = (ROOT / "admin-api/src/mail_catalog.py").read_text()
        baseline = module.projections(document, content, game, admin)
        for item in document["items"]:
            item["names"]["zz-XA"] = "A future client language"
        self.assertEqual(module.projections(document, content, game, admin), baseline)

    def test_admin_service_legacy_messages_accept_future_tags_without_catalog_updates(self):
        sys.path.insert(0, str(ROOT / "admin-api/src"))
        import validation
        payload = {
            "requestId": "c392e8b7-c03e-4374-a0db-c383230e0e5a", "expectedVersion": 1,
            "mode": "OPEN", "message": {"ko": "기존", "en": "Old"},
            "retryAfterSeconds": 300, "settlementGraceEndsAt": None, "reason": "",
            "minimumClientBuilds": {platform: {"minimumVersion": "1.0.0", "minimumBuild": 1, "storeUrl": ""}
                                    for platform in validation.PLATFORMS}
        }
        self.assertEqual(validation.validate_service_control_request(payload, 0)["control"]["message"], payload["message"])
        payload["message"]["zz-XA"] = "Future"
        self.assertEqual(validation.validate_service_control_request(payload, 0)["control"]["message"]["zz-XA"], "Future")

    def test_legacy_mail_accepts_future_tags_without_catalog_updates(self):
        sys.path.insert(0, str(ROOT / "admin-api/src"))
        import mail
        common = mail._localized("Shared reward", "title", 100, {"en": "Default"})
        self.assertEqual(set(common), {"ko", "en", "ja"})
        self.assertEqual(set(common.values()), {"Shared reward"})
        translated = mail._localized({"zz-XA": "Future"}, "title", 100, {"en": "Default"})
        self.assertEqual(translated["zz-XA"], "Future")


if __name__ == "__main__":
    unittest.main()
