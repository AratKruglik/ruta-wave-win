# RutaWave App Icon Assets

## Provenance

The source artwork in this directory is copied byte-for-byte from the macOS repository:

- **Repository:** <https://github.com/AratKruglik/ruta-wave>
- **Commit:** `d267d5cfb6a0cdecd87904efbd2851ae6d127832` (2026-12-26)

| Local Path | macOS Source Path (`@d267d5c`) | Git Blob SHA-1 |
|---|---|---|
| `assets/icon/icon.json` | `App/AppIcon.icon/icon.json` | `953f5f616663b8d751d801b8946d7953be87c462` |
| `assets/icon/play.svg` | `App/AppIcon.icon/Assets/play.svg` | `dfa9719bc7bc675833bdbd76ac6a8ab2b193a2cd` |
| `assets/icon/ring-inner.svg` | `App/AppIcon.icon/Assets/ring-inner.svg` | `a1d751184d6de76bc385e9472da99f66f2508c13` |
| `assets/icon/ring-middle.svg` | `App/AppIcon.icon/Assets/ring-middle.svg` | `71c8ea71a84d2a76a9179338ef2618673ac1478b` |
| `assets/icon/ring-outer.svg` | `App/AppIcon.icon/Assets/ring-outer.svg` | `0b21438b3b4c7a05196420a9a153f6f3df9b0c86` |

## Windows Adaptation Notes

- **Rounded-square mask (`rx=230`):** macOS applies the squircle icon mask at the OS / `actool` level; Windows does not mask app icons automatically. [`scripts/generate-app-icon.py`](../../scripts/generate-app-icon.py) bakes a rounded-square alpha mask (`rx=230` on the `1024×1024` reference canvas, matching [`docs/assets/banner.svg`](../../docs/assets/banner.svg)) directly into every rendered PNG and ICO frame so corners are transparent (`alpha == 0`).
- **Generated deliverables:**
  - `assets/icon/RutaWave.ico` — 8-frame Windows icon (`16, 20, 24, 32, 40, 48, 64, 256` px). Frames `16–64` px are written as uncompressed 32-bit BGRA DIBs with zeroed 1-bpp AND masks; `256` px is embedded as a lossless RGBA PNG.
  - `assets/icon/RutaWave-44.png`, `RutaWave-150.png`, `RutaWave-256.png` — RGBA PNGs for notifications and installer assets.
  - `assets/icon/RutaWave-tray.ico` — 2-frame notification-area icon (`16, 32` px) using the full-colour red gradient (`#E8253F → #9E0E24`) rounded-square mark so it stays legible against both dark (`#1C1C1C`) and light (`#F3F3F3`) Windows 11 taskbars.

## Regeneration & Verification

```bash
# Regenerate all .ico and .png deliverables from icon.json and *.svg
python3 scripts/generate-app-icon.py

# Verify generated files match the committed bytes and geometry invariants
python3 scripts/generate-app-icon.py --check
```

### Reproducibility Scope

Frames `16–64` px in `RutaWave.ico` and `RutaWave-tray.ico` are raw uncompressed 32-bit BGRA DIBs and are byte-identical across platforms. The `256` px PNG-in-ICO frame and `RutaWave-{44,150,256}.png` use `zlib` deflate (`compress_level=9`, stripped metadata); `--check` byte-identity targets CPython 3.12 + `Pillow==13.0.0` (matching the `neutral` CI job). Minor deflate-stream differences may occur on systems using a different `zlib` library version.
