import hashlib
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZipFile

from check_release import PACKAGE, check_archive, version, check_approval


class ReleaseTests(unittest.TestCase):
    def test_versions(self):
        for suffix in ("", "-alpha.0", "-beta.2", "-rc.13"):
            self.assertEqual("1.20.0" + suffix, version("v1.20.0" + suffix))

    def test_reject_invalid_tags(self):
        for tag in ("1.0.0", "v1.2", "v1.2.3.4", "v01.2.3", "v1.2.3+meta", "v1.2.3-rc.01",
                    "v1.0.0-rc", "v1.2.3\n", "v1.0.0/other", "v1.0.0-unknown.1"):
            with self.subTest(tag=tag), self.assertRaises(ValueError):
                version(tag)

    def test_approval(self):
        rule = {"type": "required_reviewers", "reviewers": [{"type": "Team"}]}
        check_approval({"name": "nuget", "protection_rules": [rule]})
        for environment in ({}, {"name": "other", "protection_rules": [rule]},
                            {"name": "nuget", "protection_rules": [{"type": "wait_timer"}]},
                            {"name": "nuget", "protection_rules": [dict(rule, reviewers=[])]}):
            with self.subTest(environment=environment), self.assertRaises(ValueError):
                check_approval(environment)


    def test_archive(self):
        commit = "1234567890" * 4
        with TemporaryDirectory() as folder:
            path = Path(folder) / f"{PACKAGE}.1.2.3.nupkg"
            with ZipFile(path, "w") as package:
                package.writestr(PACKAGE + ".nuspec", f"""<package><metadata>
                    <id>{PACKAGE}</id><version>1.2.3</version><license>MIT</license>
                    <readme>README.md</readme><repository commit="{commit}"/>
                    </metadata></package>""")
                for name in ("README.md", "LICENSE", "THIRD-PARTY-NOTICES.txt", f"build/{PACKAGE}.targets"):
                    package.writestr(name, "fixture")
                for component in ("Core", "Generator", "Analyzers"):
                    package.writestr(f"analyzers/dotnet/cs/{PACKAGE}.{component}.dll", "fixture")
            self.assertEqual(hashlib.sha256(path.read_bytes()).hexdigest(), check_archive(path, "v1.2.3", commit))
            with self.assertRaisesRegex(ValueError, "commit"):
                check_archive(path, "v1.2.3", "0" * 40)
            renamed = path.rename(Path(folder) / f"{PACKAGE}.1.2.4.nupkg")
            with self.assertRaisesRegex(ValueError, "identity"):
                check_archive(renamed, "v1.2.4", commit)
            renamed.rename(path)
            with ZipFile(path, "a") as package:
                package.writestr("lib/net11.0/unexpected.dll", "fixture")
            with self.assertRaisesRegex(ValueError, "runtime"):
                check_archive(path, "v1.2.3", commit)


if __name__ == "__main__":
    unittest.main()
