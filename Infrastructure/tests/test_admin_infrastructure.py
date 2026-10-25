#!/usr/bin/env python3

import pathlib
import unittest


ROOT = pathlib.Path(__file__).resolve().parents[2]
ADMIN_TEMPLATE = ROOT / "Infrastructure/cloudformation/project-s-admin-portal.yml"
DEV_ADMIN_TEMPLATE = ROOT / "Infrastructure/cloudformation/project-s-dev-admin-portal.yml"
GAME_TEMPLATE = ROOT / "Infrastructure/cloudformation/project-s-dev-guest-crud.yml"


class AdminInfrastructureTests(unittest.TestCase):
    def test_admin_player_state_statement_is_read_only(self):
        template = ADMIN_TEMPLATE.read_text(encoding="utf-8")
        start = template.index("- Sid: ReadPlayerStateByEnvironment")
        end = template.index("- Sid: WritePlayerStateForAdministrativeAdjustments", start)
        statement = template[start:end]
        self.assertIn("dynamodb:GetItem", statement)
        self.assertIn("dynamodb:BatchGetItem", statement)
        self.assertIn("dynamodb:Query", statement)
        self.assertIn("!Ref DevPlayerStateTableArn", statement)
        self.assertIn("!Ref LivePlayerStateTableArn", statement)
        for forbidden in ("PutItem", "UpdateItem", "DeleteItem", "TransactWriteItems"):
            self.assertNotIn(forbidden, statement)

    def test_admin_adjustment_write_statement_has_no_delete_or_generic_update(self):
        template = ADMIN_TEMPLATE.read_text(encoding="utf-8")
        start = template.index("- Sid: WritePlayerStateForAdministrativeAdjustments")
        end = template.index("- Sid: RemoveBossRankingRows", start)
        statement = template[start:end]
        for action in ("dynamodb:PutItem", "dynamodb:ConditionCheckItem"):
            self.assertIn(action, statement)
        self.assertNotIn("dynamodb:DeleteItem", statement)
        self.assertNotIn("dynamodb:UpdateItem", statement)
        self.assertIn("!Ref DevPlayerStateTableArn", statement)
        self.assertIn("!Ref LivePlayerStateTableArn", statement)

        dev_template = DEV_ADMIN_TEMPLATE.read_text(encoding="utf-8")
        dev_start = dev_template.index("- Sid: WritePlayerStateForAdministrativeAdjustments")
        dev_end = dev_template.index("- Sid: RemoveBossRankingRows", dev_start)
        dev_statement = dev_template[dev_start:dev_end]
        for action in ("dynamodb:PutItem", "dynamodb:ConditionCheckItem"):
            self.assertIn(action, dev_statement)
        self.assertIn("Resource: !Ref PlayerStateTableArn", dev_statement)
        self.assertNotIn("dynamodb:DeleteItem", dev_statement)
        self.assertNotIn("dynamodb:UpdateItem", dev_statement)

    def test_directory_profile_writes_are_separate_and_do_not_include_indexes(self):
        for path, resources in (
            (ADMIN_TEMPLATE, ("!Ref DevUserDirectoryTableArn", "!Ref LiveUserDirectoryTableArn")),
            (DEV_ADMIN_TEMPLATE, ("!Ref UserDirectoryTableArn",)),
        ):
            template = path.read_text(encoding="utf-8")
            start = template.index("- Sid: WriteExistingUserDirectoryProfiles")
            end = template.index("- Sid: ManageServiceControl", start)
            statement = template[start:end]
            self.assertIn("dynamodb:PutItem", statement)
            for resource in resources:
                self.assertIn(resource, statement)
            for forbidden in ("UpdateItem", "DeleteItem", "Scan", "index/*", "PlayerStateTableArn"):
                self.assertNotIn(forbidden, statement)

    def test_boss_ranking_delete_has_separate_iam_statement(self):
        for path, next_sid in ((ADMIN_TEMPLATE, "ReadUserDirectoryByEnvironment"),
                               (DEV_ADMIN_TEMPLATE, "ReadUserDirectoryOnly")):
            template = path.read_text(encoding="utf-8")
            start = template.index("- Sid: RemoveBossRankingRows")
            end = template.index(f"- Sid: {next_sid}", start)
            statement = template[start:end]
            self.assertIn("dynamodb:DeleteItem", statement)
            self.assertNotIn("dynamodb:UpdateItem", statement)

    def test_game_service_control_statement_is_get_only(self):
        template = GAME_TEMPLATE.read_text(encoding="utf-8")
        marker = "Resource: !Ref ServiceControlTableArn"
        end = template.index(marker)
        statement = template[template.rfind("- Effect: Allow", 0, end):end]
        self.assertIn("dynamodb:GetItem", statement)
        for forbidden in ("PutItem", "UpdateItem", "DeleteItem", "TransactWriteItems"):
            self.assertNotIn(forbidden, statement)

    def test_admin_portal_bucket_is_private_and_cloudfront_uses_waf(self):
        template = ADMIN_TEMPLATE.read_text(encoding="utf-8")
        for setting in (
            "BlockPublicAcls: true",
            "BlockPublicPolicy: true",
            "IgnorePublicAcls: true",
            "RestrictPublicBuckets: true",
        ):
            self.assertIn(setting, template)
        self.assertIn("WebACLId: !Ref AdminWebAclArn", template)
        self.assertIn("ViewerProtocolPolicy: redirect-to-https", template)

    def test_admin_api_cors_has_no_wildcard_origin(self):
        for path in (ADMIN_TEMPLATE, DEV_ADMIN_TEMPLATE):
            template = path.read_text(encoding="utf-8")
            start = template.index("CorsConfiguration:")
            end = template.index("AdminJwtAuthorizer:", start)
            cors = template[start:end]
            self.assertIn("https://${AdminPortalDistribution.DomainName}", cors)
            self.assertNotIn("- '*'", cors)
            self.assertIn("- POST", cors)
            self.assertIn("- PUT", cors)


if __name__ == "__main__":
    unittest.main()
