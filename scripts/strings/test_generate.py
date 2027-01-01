import json
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
GENERATOR = "scripts/strings/generate.py"
CATALOG = "assets/strings/Localizable.xcstrings"
OVERRIDES = "assets/strings/windows-overrides.json"
OUTPUTS = (
    "src/RutaWave.App/Strings/en-US/Resources.resw",
    "src/RutaWave.App/Strings/uk-UA/Resources.resw",
    "src/RutaWave.Presentation/Localization/StringKeys.cs",
)


def text(path: Path) -> str:
    # Universal newlines: a Windows checkout may convert the committed files to CRLF.
    return path.read_text(encoding="utf-8-sig")


class GenerateTests(unittest.TestCase):
    def setUp(self):
        self.root = self.copy_repo()

    def copy_repo(self) -> Path:
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        root = Path(temp.name)
        for name in (GENERATOR, CATALOG, OVERRIDES, *OUTPUTS):
            (root / name).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(REPO_ROOT / name, root / name)
        return root

    def run_generator(self) -> subprocess.CompletedProcess:
        return subprocess.run(
            [sys.executable, "-B", str(self.root / GENERATOR)],
            cwd=self.root, capture_output=True, text=True, encoding="utf-8", errors="replace",
        )

    def edit(self, name: str, change) -> None:
        path = self.root / name
        data = json.loads(text(path))
        change(data)
        path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")

    def stale_files(self) -> list[str]:
        return [name for name in OUTPUTS if text(self.root / name) != text(REPO_ROOT / name)]

    def assert_rejected(self, *mentions: str) -> None:
        for name in OUTPUTS:
            (self.root / name).write_text("untouched", encoding="utf-8")

        result = self.run_generator()

        output = result.stdout + result.stderr
        self.assertNotEqual(0, result.returncode, output)
        for mention in mentions:
            self.assertIn(mention, output)
        for name in OUTPUTS:
            self.assertEqual("untouched", text(self.root / name), name)

    # AC1.1
    def test_committed_files_match_a_fresh_generation(self):
        for name in OUTPUTS:
            (self.root / name).write_text("untouched", encoding="utf-8")

        result = self.run_generator()

        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        self.assertEqual([], self.stale_files(), "stale files, run python3 scripts/strings/generate.py")

    # AC1.2
    def test_override_change_without_regeneration_is_reported_by_ci(self):
        def change(data):
            data["overrides"]["Quit RutaWave"]["uk"] = "Змінений текст"

        self.edit(OVERRIDES, change)

        result = self.run_generator()

        self.assertEqual(0, result.returncode, result.stdout + result.stderr)
        self.assertEqual(["src/RutaWave.App/Strings/uk-UA/Resources.resw"], self.stale_files())
        self.assertIn("unittest discover -s scripts/strings", text(REPO_ROOT / ".github/workflows/ci.yml"))

    # AC1.3
    def test_override_for_an_unknown_key_is_rejected(self):
        self.edit(OVERRIDES, lambda data: data["overrides"].update({"No such catalog key": {"en": "a", "uk": "б"}}))

        self.assert_rejected("No such catalog key")

    # AC1.4
    def test_addition_missing_a_language_is_rejected(self):
        for language in ("en", "uk"):
            with self.subTest(missing=language):
                self.root = self.copy_repo()

                def change(data, language=language):
                    additions = data["additions"]
                    entry = next(iter(additions.values() if isinstance(additions, dict) else additions))
                    del entry[language]

                self.edit(OVERRIDES, change)

                self.assert_rejected()

    # AC1.5
    def test_colliding_names_are_rejected_with_both_keys(self):
        cases = {
            "letter case": ("Sign IN", "Sign in"),
            "plain name against a plural name": ("Count songs", "%lld songs"),
        }
        for case, (added, existing) in cases.items():
            with self.subTest(case):
                self.root = self.copy_repo()
                unit = {"stringUnit": {"state": "translated", "value": "Текст"}}
                self.edit(CATALOG, lambda data: data["strings"].update({added: {"localizations": {"uk": unit}}}))

                self.assert_rejected(added, existing)

    def test_invalid_input_is_rejected_without_writing(self):
        def text_of(value):
            return {"stringUnit": {"state": "translated", "value": value}}

        def catalog(key, localizations):
            return CATALOG, lambda data: data["strings"].update({key: {"localizations": localizations}})

        def override(change):
            return OVERRIDES, change

        pair = {"en": "a", "uk": "b"}
        cases = {
            "override and unused": ("is in both", override(
                lambda data: data["overrides"].update({data["unused"][0]: pair}))),
            "unknown unused key": ("is not a catalog key", override(
                lambda data: data["unused"].append("No such key"))),
            "unknown named key": ("is not a catalog key", override(
                lambda data: data["names"].update({"No such key": "Name"}))),
            "addition already in the catalog": ("is already a catalog key", override(
                lambda data: data["additions"].update({"Quit RutaWave": pair}))),
            "overridden plural": ("cannot be overridden", override(
                lambda data: data["overrides"].update({"%lld songs": pair}))),
            "no Ukrainian": ("missing or empty translation", catalog("New key", {})),
            "empty Ukrainian": ("missing or empty translation", catalog("New key", {"uk": text_of("")})),
            "missing plural form": ("incomplete uk plural forms", catalog("%lld new keys", {
                "uk": {"variations": {"plural": {"one": text_of("%lld"), "other": text_of("%lld")}}}})),
            "unsupported specifier": ("unsupported", catalog("New key", {"uk": text_of("%d")})),
            "literal brace": ("unsupported", catalog("New key", {"uk": text_of("{")})),
            "no identifier": ("is not an identifier", catalog("1 new key", {"uk": text_of("a")})),
        }
        for case, (message, edit) in cases.items():
            with self.subTest(case):
                self.root = self.copy_repo()
                self.edit(*edit)

                self.assert_rejected(message)


if __name__ == "__main__":
    unittest.main()
