#!/usr/bin/env python3
"""Generates the .resw files and StringKeys.cs from the macOS String Catalog."""

import json
import re
import sys
from pathlib import Path
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[2]
CATALOG = ROOT / "assets/strings/Localizable.xcstrings"
OVERRIDES = ROOT / "assets/strings/windows-overrides.json"
RESW = {"en": "en-US", "uk": "uk-UA"}
CONSTANTS = ROOT / "src/RutaWave.Presentation/Localization/StringKeys.cs"
FORMS = ("one", "few", "many", "other")

SPECIFIER = re.compile(r"%(?:(\d+)\$)?(lld|@)|%%|%arg|%#@\w+@|%|[{}]")
NAME_TOKENS = (
    (r"%(?:\d+\$)?lld", "Count"), (r"%(?:\d+\$)?@", "Value"), ("%%", "Percent"),
    ("…", "Ellipsis"), ("⌘", "Command"), ("⌥", "Option"), ("⇧", "Shift"), ("⌃", "Control"),
)

RESHEADERS = {
    "resmimetype": "text/microsoft-resx",
    "version": "2.0",
    "reader": "System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089",
    "writer": "System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089",
}


class GenerationError(Exception):
    pass


def convert(key, text, total=None, form=None):
    """Apple format specifiers to composite format; `total` is the catalog substitution."""
    position = 0

    def replace(match):
        nonlocal position
        token = match[0]
        if match[2]:
            index = int(match[1]) - 1 if match[1] else position
            position += 1
            return f"{{{index}:N0}}" if match[2] == "lld" else f"{{{index}}}"
        if token == "%%":
            return "%"
        if token.startswith("%#@") and total:
            arg = f"{{{total['argNum'] - 1}:N0}}"
            return convert(key, unit(key, total["variations"]["plural"][form]).replace("%arg", "\0")).replace("\0", arg)
        raise GenerationError(f"{key!r}: unsupported {token!r} in {text!r}")

    return SPECIFIER.sub(replace, text)


def unit(key, node):
    value = (node or {}).get("stringUnit", {}).get("value")
    if not value:
        raise GenerationError(f"{key!r}: missing or empty translation")
    return value


def forms(key, language, localization):
    """Converted text of each plural form."""
    substitutions = localization.get("substitutions")
    variations = localization.get("variations", {}).get("plural")
    required = FORMS if language == "uk" else ("one", "other")
    plural = substitutions["total"]["variations"]["plural"] if substitutions else variations
    if plural is None:
        # English "Removed %lld from history" has one text for every count.
        return dict.fromkeys(FORMS, convert(key, unit(key, localization)))
    if any(form not in plural for form in required):
        raise GenerationError(f"{key!r}: incomplete {language} plural forms")

    result = {}
    for form in FORMS:
        source = form if form in required else "other"
        if substitutions:
            result[form] = convert(key, unit(key, localization), substitutions["total"], source)
        else:
            result[form] = convert(key, unit(key, plural[source]))
    return result


def resource_name(key):
    name = re.sub("['’]", "", key)
    for pattern, word in NAME_TOKENS:
        name = re.sub(pattern, f" {word} ", name)
    name = "".join(word[0].upper() + word[1:] for word in re.findall(r"[^\W_]+", name))
    if not name.isidentifier():
        raise GenerationError(f"{key!r}: {name!r} is not an identifier, add it to `names`")
    return name


def pair(key, entry):
    if not all(entry.get(language) for language in RESW):
        raise GenerationError(f"{key!r}: needs non-empty `en` and `uk`")
    return {language: convert(key, entry[language]) for language in RESW}


def entries():
    """(name, catalog key, {language: text or {form: text}}) for every shipped string."""
    catalog = json.loads(CATALOG.read_text(encoding="utf-8"))["strings"]
    windows = json.loads(OVERRIDES.read_text(encoding="utf-8"))
    overrides, additions = windows["overrides"], windows["additions"]
    unused, names = set(windows["unused"]), windows["names"]

    for section in ("overrides", "unused", "names"):
        for key in windows[section]:
            if key not in catalog:
                raise GenerationError(f"{key!r} in `{section}` is not a catalog key")
    for key in unused & overrides.keys():
        raise GenerationError(f"{key!r} is in both `overrides` and `unused`")
    for key in additions.keys() & catalog.keys():
        raise GenerationError(f"addition {key!r} is already a catalog key")

    shipped = []
    for key, entry in catalog.items():
        if key in unused:
            continue
        localizations = entry.get("localizations", {})
        uk = localizations.get("uk", {})
        if "variations" in uk or "substitutions" in uk:
            if key in overrides:
                raise GenerationError(f"{key!r}: a plural key cannot be overridden")
            en = localizations.get("en") or {"stringUnit": {"value": key}}
            texts = {"en": forms(key, "en", en), "uk": forms(key, "uk", uk)}
        elif key in overrides:
            texts = pair(key, overrides[key])
        else:
            en = unit(key, localizations["en"]) if "en" in localizations else key
            texts = {"en": convert(key, en), "uk": convert(key, unit(key, uk))}
        shipped.append((names.get(key) or resource_name(key), key, texts))
    shipped += [(resource_name(key), key, pair(key, entry)) for key, entry in additions.items()]

    taken = {}
    for name, key, _ in shipped:
        # MRT resource names ignore case.
        other = taken.setdefault(name.lower(), key)
        if other != key:
            raise GenerationError(f"{other!r} and {key!r} are both named {name!r}, add one to `names`")
    return sorted(shipped, key=lambda item: item[0])


def resw(shipped, language):
    lines = ['<?xml version="1.0" encoding="utf-8"?>', "<root>"]
    for header, value in RESHEADERS.items():
        lines += [f'  <resheader name="{header}">', f"    <value>{value}</value>", "  </resheader>"]
    for name, key, texts in shipped:
        text = texts[language]
        rows = [(f"{name}.{form}", text[form]) for form in FORMS] if isinstance(text, dict) else [(name, text)]
        for row, value in rows:
            lines += [
                f'  <data name="{row}" xml:space="preserve">',
                f"    <value>{escape(value)}</value>",
                f"    <comment>{escape(key)}</comment>",
                "  </data>",
            ]
    return "\n".join(lines + ["</root>", ""])


def constants(shipped):
    lines = [
        "// <auto-generated/>",
        "// scripts/strings/generate.py",
        "namespace RutaWave.Presentation.Localization;",
        "",
        "public static class StringKeys",
        "{",
    ]
    for name, _, texts in shipped:
        english = texts["en"]["other"] if isinstance(texts["en"], dict) else texts["en"]
        lines += [
            f"    /// <summary>{escape(' '.join(english.split()))}</summary>",
            f'    public const string {name} = "{name}";',
        ]
    return "\n".join(lines + ["}", ""])


def main():
    try:
        shipped = entries()
    except GenerationError as error:
        sys.exit(f"error: {error}")

    outputs = {ROOT / "src/RutaWave.App/Strings" / folder / "Resources.resw": resw(shipped, language)
               for language, folder in RESW.items()}
    outputs[CONSTANTS] = constants(shipped)
    for path, content in outputs.items():
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(content, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
