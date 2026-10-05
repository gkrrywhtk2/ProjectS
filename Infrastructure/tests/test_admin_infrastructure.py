#!/usr/bin/env python3

import pathlib
import unittest


ROOT = pathlib.Path(__file__).resolve().parents[2]
ADMIN_TEMPLATE = ROOT / "Infrastructure/cloudformation/project-s-admin-portal.yml"
GAME_TEMPLATE = ROOT / "Infrastructure/cloudformation/project-s-dev-guest-crud.yml"


class AdminInfrastructureTests(unittest.TestCase):
    def test_admin_player_state_statement_is_read_only(self):
        template = ADMIN_TEMPLATE.read_text(encoding="utf-8")
        start = template.index("- Sid: ReadPlayerStateByEnvironment")
        end = template.index("- Sid: ReadUserDirectoryByEnvironment", start)
        statement = template[start:end]
        self.assertIn("dynamodb:GetItem", statement)
        self.assertIn("dynamodb:BatchGetItem", statement)
        self.assertIn("dynamodb:Query", statement)
        self.assertIn("!Ref DevPlayerStateTableArn", statement)
        self.assertIn("!Ref LivePlayerStateTableArn", statement)
        for forbidden in ("PutItem", "UpdateItem", "DeleteItem", "TransactWriteItems"):
            self.assertNotIn(forbidden, statement)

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
        template = ADMIN_TEMPLATE.read_text(encoding="utf-8")
        start = template.index("CorsConfiguration:")
        end = template.index("AdminJwtAuthorizer:", start)
        cors = template[start:end]
        self.assertIn("https://${AdminPortalDistribution.DomainName}", cors)
        self.assertNotIn("- '*'", cors)


if __name__ == "__main__":
    unittest.main()
