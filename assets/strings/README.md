# RutaWave Strings

## Provenance

`Localizable.xcstrings` is copied byte-for-byte from the macOS repository:

- **Repository:** <https://github.com/AratKruglik/ruta-wave>
- **Commit:** `d267d5cfb6a0cdecd87904efbd2851ae6d127832`
- **Source path:** `App/Localizable.xcstrings`
- **Git blob SHA-1:** `81c9e9ec8403fc34cc27ffeadf4569fccb240a49`

## Windows decisions (`windows-overrides.json`)

- `overrides`: catalog keys whose text differs on Windows.
- `additions`: strings that exist only on Windows, keyed by their English text.
- `unused`: catalog keys Windows does not ship (debug windows and the Dock setting).
- `names`: explicit resource names for keys that would collide with another key.

## Regeneration & Verification

```bash
# Writes both Resources.resw files and StringKeys.cs
python3 scripts/strings/generate.py

# Fails when the committed files are stale
python3 -B -m unittest discover -s scripts/strings
```
