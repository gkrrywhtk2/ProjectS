"""Package-scoped queues and receipts keep legacy refund recovery independent."""
import json
import os
from pathlib import Path
import subprocess
import sys
import unittest

SOURCE = str(Path(__file__).resolve().parents[1] / "python")
OLD = "com.ninedragonsgames.shootshoothero"
NEW = "com.komopirates.shootshoothero"


def inspect_package(package):
    env = dict(os.environ, PYTHONPATH=SOURCE, PROJECT_S_GOOGLE_LIVE_PACKAGE=package)
    code = ("import json; import project_s_google_live_iap as x; "
            "print(json.dumps([x.LIVE_PACKAGE,x._purchase_key('a'*64,'receipt'),"
            "x._test_void_key('a'*64),x._consume_queue_key('a'*64,1),"
            "x._token_encryption_context('a'*64)]))")
    return subprocess.run([sys.executable, "-c", code], env=env, text=True, capture_output=True)


class LiveGooglePackageSelectionTests(unittest.TestCase):
    def test_old_and_new_packages_have_distinct_purchase_and_recovery_namespaces(self):
        old = json.loads(inspect_package(OLD).stdout)
        new = json.loads(inspect_package(NEW).stdout)
        self.assertEqual(old[0], OLD)
        self.assertEqual(new[0], NEW)
        self.assertEqual(old[3]["pk"], "google-iap#live#consume-queue#a")
        for index in (1, 2, 3, 4):
            self.assertNotEqual(old[index], new[index])

    def test_unknown_package_fails_closed(self):
        result = inspect_package("com.example.unapproved")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("GOOGLE_LIVE_PACKAGE_INVALID", result.stderr)


if __name__ == "__main__":
    unittest.main()
