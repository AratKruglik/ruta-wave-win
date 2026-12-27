#!/usr/bin/env python3
"""Generates Windows app icon deliverables from the macOS SVG layers in assets/icon/.

    python3 scripts/generate-app-icon.py                  write all icon assets
    python3 scripts/generate-app-icon.py --check          verify committed assets match
    python3 scripts/generate-app-icon.py --preview <dir>  render dark/light inspection sheets
"""

from __future__ import annotations

import argparse
import io
import json
import re
import struct
import sys
import tempfile
import xml.etree.ElementTree as ET
from dataclasses import dataclass
from pathlib import Path

from PIL import Image, ImageDraw

REPO_ROOT = Path(__file__).resolve().parent.parent
ASSET_DIR = REPO_ROOT / "assets" / "icon"

BASE_SIZE = 1024
CORNER_RADIUS = 230
SUPERSAMPLE = 4
BEZIER_SAMPLES = 24

ICO_SIZES = [16, 20, 24, 32, 40, 48, 64, 256]
PNG_SIZES = [44, 150, 256]
TRAY_SIZES = [16, 32]

TOKEN_RE = re.compile(r"[MCLZ]|[-+]?(?:\d*\.\d+|\d+)(?:[eE][-+]?\d+)?")


@dataclass(frozen=True)
class PathShape:
    points: list[tuple[float, float]]
    closed: bool
    fill: str
    fill_opacity: float
    stroke: str
    stroke_width: float
    stroke_opacity: float


def parse_srgb(spec: str) -> tuple[float, float, float]:
    if not spec.startswith("srgb:"):
        raise ValueError(f"Unsupported color spec: {spec}")
    parts = [float(x) for x in spec[5:].split(",")]
    if len(parts) < 3:
        raise ValueError(f"Invalid srgb color spec: {spec}")
    return (parts[0] * 255.0, parts[1] * 255.0, parts[2] * 255.0)


def parse_svg_color(color: str) -> tuple[int, int, int]:
    c = color.strip().lower()
    if c == "#fff" or c == "#ffffff":
        return (255, 255, 255)
    if c.startswith("#") and len(c) == 7:
        return (int(c[1:3], 16), int(c[3:5], 16), int(c[5:7], 16))
    raise ValueError(f"Unsupported SVG color: {color}")


def parse_path_data(d_attr: str, scale: float) -> tuple[list[tuple[float, float]], bool]:
    tokens = TOKEN_RE.findall(d_attr)
    idx = 0
    cmd = ""
    cur = (0.0, 0.0)
    points: list[tuple[float, float]] = []
    closed = False

    def next_float() -> float:
        nonlocal idx
        val = float(tokens[idx]) * scale
        idx += 1
        return val

    while idx < len(tokens):
        tok = tokens[idx]
        if tok in ("M", "C", "L", "Z"):
            cmd = tok
            idx += 1
            if cmd == "Z":
                closed = True
                continue
        if cmd == "M":
            cur = (next_float(), next_float())
            points.append(cur)
            cmd = "L"
        elif cmd == "L":
            cur = (next_float(), next_float())
            points.append(cur)
        elif cmd == "C":
            p0 = cur
            p1 = (next_float(), next_float())
            p2 = (next_float(), next_float())
            p3 = (next_float(), next_float())
            for step in range(1, BEZIER_SAMPLES + 1):
                t = step / BEZIER_SAMPLES
                mt = 1.0 - t
                x = (
                    (mt ** 3) * p0[0]
                    + 3.0 * (mt ** 2) * t * p1[0]
                    + 3.0 * mt * (t ** 2) * p2[0]
                    + (t ** 3) * p3[0]
                )
                y = (
                    (mt ** 3) * p0[1]
                    + 3.0 * (mt ** 2) * t * p1[1]
                    + 3.0 * mt * (t ** 2) * p2[1]
                    + (t ** 3) * p3[1]
                )
                points.append((x, y))
            cur = p3
        else:
            raise ValueError(f"Unsupported SVG path command: {cmd!r}")

    return points, closed


def load_svg_shapes(svg_path: Path, scale: float) -> list[PathShape]:
    tree = ET.parse(svg_path)
    root = tree.getroot()
    shapes: list[PathShape] = []
    for elem in root.iter():
        tag = elem.tag.rsplit("}", 1)[-1]
        if tag != "path":
            continue
        d_attr = elem.attrib["d"]
        points, closed = parse_path_data(d_attr, scale)
        shapes.append(
            PathShape(
                points=points,
                closed=closed,
                fill=elem.attrib.get("fill", "none"),
                fill_opacity=float(elem.attrib.get("fill-opacity", "1")),
                stroke=elem.attrib.get("stroke", "none"),
                stroke_width=float(elem.attrib.get("stroke-width", "0")) * scale,
                stroke_opacity=float(elem.attrib.get("stroke-opacity", "1")),
            )
        )
    return shapes


def load_manifest(asset_dir: Path) -> tuple[tuple[float, float, float], tuple[float, float, float], list[str]]:
    manifest = json.loads((asset_dir / "icon.json").read_text(encoding="utf-8"))
    stops = manifest["fill"]["linear-gradient"]
    if len(stops) != 2:
        raise ValueError(f"Expected 2 linear-gradient stops, got {len(stops)}")
    top_rgb = parse_srgb(stops[0])
    bottom_rgb = parse_srgb(stops[1])

    # icon.json lists groups/layers top-to-bottom; reverse for bottom-to-top compositing.
    layers_bottom_to_top: list[str] = []
    for group in reversed(manifest["groups"]):
        for layer in reversed(group["layers"]):
            layers_bottom_to_top.append(layer["image-name"])
    return top_rgb, bottom_rgb, layers_bottom_to_top


def render_master(asset_dir: Path, exclude_layers: set[str] | None = None) -> Image.Image:
    width = BASE_SIZE * SUPERSAMPLE
    height = BASE_SIZE * SUPERSAMPLE
    top_rgb, bottom_rgb, layers = load_manifest(asset_dir)
    if exclude_layers:
        layers = [name for name in layers if name not in exclude_layers]

    col = Image.new("RGBA", (1, height))
    col_pixels = []
    for y in range(height):
        t = y / (height - 1)
        r = round(top_rgb[0] + (bottom_rgb[0] - top_rgb[0]) * t)
        g = round(top_rgb[1] + (bottom_rgb[1] - top_rgb[1]) * t)
        b = round(top_rgb[2] + (bottom_rgb[2] - top_rgb[2]) * t)
        col_pixels.append((r, g, b, 255))
    col.putdata(col_pixels)
    canvas = col.resize((width, height), Image.Resampling.NEAREST)

    for layer_name in layers:
        shapes = load_svg_shapes(asset_dir / layer_name, float(SUPERSAMPLE))
        for shape in shapes:
            mask = Image.new("L", (width, height), 0)
            draw = ImageDraw.Draw(mask)
            opacity = 1.0
            color_str = "#fff"

            if shape.fill != "none" and shape.points:
                draw.polygon(shape.points, fill=255)
                opacity = shape.fill_opacity
                color_str = shape.fill

            if shape.stroke != "none" and shape.stroke_width > 0 and len(shape.points) >= 2:
                pts = list(shape.points)
                if shape.closed and pts[-1] != pts[0]:
                    pts.append(pts[0])
                radius = shape.stroke_width / 2.0
                for idx in range(len(pts) - 1):
                    x1, y1 = pts[idx]
                    x2, y2 = pts[idx + 1]
                    dx, dy = x2 - x1, y2 - y1
                    seg_len = (dx * dx + dy * dy) ** 0.5
                    if seg_len > 1e-6:
                        nx = -dy / seg_len * radius
                        ny = dx / seg_len * radius
                        draw.polygon(
                            [
                                (x1 + nx, y1 + ny),
                                (x2 + nx, y2 + ny),
                                (x2 - nx, y2 - ny),
                                (x1 - nx, y1 - ny),
                            ],
                            fill=255,
                        )
                    draw.ellipse((x1 - radius, y1 - radius, x1 + radius, y1 + radius), fill=255)
                if not shape.closed:
                    lx, ly = pts[-1]
                    draw.ellipse((lx - radius, ly - radius, lx + radius, ly + radius), fill=255)
                opacity = shape.stroke_opacity if shape.fill == "none" else shape.fill_opacity
                color_str = shape.stroke

            if opacity < 1.0:
                mask = mask.point(lambda p, op=opacity: round(p * op))

            fill_rgb = parse_svg_color(color_str)
            solid = Image.new("RGBA", (width, height), (*fill_rgb, 255))
            canvas = Image.composite(solid, canvas, mask)

    rounded_mask = Image.new("L", (width, height), 0)
    ImageDraw.Draw(rounded_mask).rounded_rectangle(
        (0, 0, width - 1, height - 1),
        radius=CORNER_RADIUS * SUPERSAMPLE,
        fill=255,
    )
    canvas.putalpha(rounded_mask)
    return canvas


def downsample_frame(master: Image.Image, size: int) -> Image.Image:
    resized = master.resize((size, size), Image.Resampling.LANCZOS, reducing_gap=None)
    # Clamp outer corner pixels to fully transparent after Lanczos to avoid sub-pixel ringing,
    # and normalize fully transparent pixels to (0, 0, 0, 0) for clean determinism.
    pixels = list(resized.get_flattened_data())
    corner_indices = {0, size - 1, size * (size - 1), size * size - 1}
    cleaned = [
        (0, 0, 0, 0) if (idx in corner_indices or px[3] == 0) else px
        for idx, px in enumerate(pixels)
    ]
    out = Image.new("RGBA", (size, size))
    out.putdata(cleaned)
    return out


def encode_png(im: Image.Image) -> bytes:
    buf = io.BytesIO()
    im.save(buf, format="PNG", optimize=False, compress_level=9)
    return buf.getvalue()


def encode_dib(im: Image.Image) -> bytes:
    w, h = im.size
    rgba = im.tobytes("raw", "RGBA")
    # Convert top-down RGBA to bottom-up BGRA for Windows 32-bit DIB XOR mask.
    row_bytes = w * 4
    xor_rows = bytearray()
    for y in range(h - 1, -1, -1):
        row = rgba[y * row_bytes : (y + 1) * row_bytes]
        for x in range(0, row_bytes, 4):
            r, g, b, a = row[x], row[x + 1], row[x + 2], row[x + 3]
            xor_rows.extend((b, g, r, a))

    and_row_stride = ((w + 31) // 32) * 4
    and_mask = b"\x00" * (and_row_stride * h)

    header = struct.pack(
        "<IiiHHIIiiII",
        40,  # biSize
        w,  # biWidth
        h * 2,  # biHeight (XOR + AND)
        1,  # biPlanes
        32,  # biBitCount
        0,  # biCompression (BI_RGB)
        len(xor_rows) + len(and_mask),  # biSizeImage
        0,  # biXPelsPerMeter
        0,  # biYPelsPerMeter
        0,  # biClrUsed
        0,  # biClrImportant
    )
    return header + bytes(xor_rows) + and_mask


def encode_ico(frames: list[tuple[int, Image.Image]]) -> bytes:
    payloads: list[tuple[int, bytes]] = []
    for size, im in frames:
        payload = encode_png(im) if size == 256 else encode_dib(im)
        payloads.append((size, payload))

    header = struct.pack("<HHH", 0, 1, len(payloads))
    offset = 6 + 16 * len(payloads)
    entries = bytearray()
    body = bytearray()

    for size, payload in payloads:
        dim = 0 if size == 256 else size
        entries.extend(
            struct.pack(
                "<BBBBHHII",
                dim,  # bWidth
                dim,  # bHeight
                0,  # bColorCount
                0,  # bReserved
                1,  # wPlanes
                32,  # wBitCount
                len(payload),  # dwBytesInRes
                offset,  # dwImageOffset
            )
        )
        body.extend(payload)
        offset += len(payload)

    return header + bytes(entries) + bytes(body)


def generate_all(asset_dir: Path, out_dir: Path) -> list[Path]:
    out_dir.mkdir(parents=True, exist_ok=True)
    master = render_master(asset_dir)

    frames_by_size: dict[int, Image.Image] = {}
    all_sizes = sorted(set(ICO_SIZES) | set(PNG_SIZES) | set(TRAY_SIZES))
    for size in all_sizes:
        frames_by_size[size] = downsample_frame(master, size)

    written: list[Path] = []

    ico_path = out_dir / "RutaWave.ico"
    ico_path.write_bytes(encode_ico([(sz, frames_by_size[sz]) for sz in ICO_SIZES]))
    written.append(ico_path)

    tray_path = out_dir / "RutaWave-tray.ico"
    tray_path.write_bytes(encode_ico([(sz, frames_by_size[sz]) for sz in TRAY_SIZES]))
    written.append(tray_path)

    for sz in PNG_SIZES:
        png_path = out_dir / f"RutaWave-{sz}.png"
        png_path.write_bytes(encode_png(frames_by_size[sz]))
        written.append(png_path)

    return written


def verify_png_bytes(data: bytes, expected_size: int) -> None:
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise AssertionError("Invalid PNG signature")
    ihdr_len, ihdr_type = struct.unpack(">I4s", data[8:16])
    if ihdr_type != b"IHDR" or ihdr_len != 13:
        raise AssertionError(f"Unexpected PNG IHDR: {ihdr_type!r} len={ihdr_len}")
    w, h, bit_depth, color_type = struct.unpack(">IIBB", data[16:26])
    if (w, h, bit_depth, color_type) != (expected_size, expected_size, 8, 6):
        raise AssertionError(
            f"PNG header mismatch: got {(w, h, bit_depth, color_type)}, expected {(expected_size, expected_size, 8, 6)}"
        )
    im = Image.open(io.BytesIO(data))
    im.load()
    if im.mode != "RGBA" or im.size != (expected_size, expected_size):
        raise AssertionError(f"Decoded PNG mismatch: mode={im.mode} size={im.size}")
    for cx, cy in ((0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1)):
        if im.getpixel((cx, cy))[3] != 0:
            raise AssertionError(f"PNG corner ({cx},{cy}) alpha is non-zero: {im.getpixel((cx, cy))}")


def verify_ico_bytes(data: bytes, expected_sizes: list[int]) -> None:
    reserved, img_type, count = struct.unpack("<HHH", data[:6])
    if (reserved, img_type, count) != (0, 1, len(expected_sizes)):
        raise AssertionError(f"ICO header mismatch: {(reserved, img_type, count)}")
    pos = 6
    for expected in expected_sizes:
        bw, bh, colors, resv, planes, bpp, byte_len, offset = struct.unpack(
            "<BBBBHHII", data[pos : pos + 16]
        )
        pos += 16
        actual_dim = 256 if bw == 0 else bw
        actual_h = 256 if bh == 0 else bh
        if (actual_dim, actual_h, colors, resv, planes, bpp) != (expected, expected, 0, 0, 1, 32):
            raise AssertionError(
                f"ICO entry mismatch for {expected}: {(actual_dim, actual_h, colors, resv, planes, bpp)}"
            )
        payload = data[offset : offset + byte_len]
        if len(payload) != byte_len:
            raise AssertionError(f"Truncated ICO frame for {expected}")
        if expected == 256:
            verify_png_bytes(payload, 256)
        else:
            bi_size, bi_w, bi_h, bi_planes, bi_bpp, bi_comp, bi_img = struct.unpack(
                "<IiiHHII", payload[:24]
            )
            if (bi_size, bi_w, bi_h, bi_planes, bi_bpp, bi_comp) != (
                40,
                expected,
                expected * 2,
                1,
                32,
                0,
            ):
                raise AssertionError(
                    f"DIB header mismatch for {expected}: {(bi_size, bi_w, bi_h, bi_planes, bi_bpp, bi_comp)}"
                )
            and_stride = ((expected + 31) // 32) * 4
            expected_img_len = expected * expected * 4 + and_stride * expected
            if bi_img != expected_img_len or len(payload) != 40 + expected_img_len:
                raise AssertionError(f"DIB payload size mismatch for {expected}")
            # Verify corner pixels in bottom-up BGRA XOR data have alpha == 0.
            xor_offset = 40
            row_stride = expected * 4
            corners = [
                xor_offset + 3,
                xor_offset + (expected - 1) * 4 + 3,
                xor_offset + (expected - 1) * row_stride + 3,
                xor_offset + (expected - 1) * row_stride + (expected - 1) * 4 + 3,
            ]
            for c_idx in corners:
                if payload[c_idx] != 0:
                    raise AssertionError(f"ICO {expected}px corner alpha != 0")


def check_all(asset_dir: Path) -> None:
    expected_files = [
        "RutaWave.ico",
        "RutaWave-tray.ico",
        *(f"RutaWave-{sz}.png" for sz in PNG_SIZES),
    ]
    with tempfile.TemporaryDirectory() as tmp:
        tmp_dir = Path(tmp)
        generate_all(asset_dir, tmp_dir)
        for name in expected_files:
            committed = asset_dir / name
            generated = tmp_dir / name
            if not committed.exists():
                raise AssertionError(f"Missing committed asset: {committed}")
            c_bytes = committed.read_bytes()
            g_bytes = generated.read_bytes()
            if c_bytes != g_bytes:
                raise AssertionError(f"{name} differs from regenerated output; rerun generate-app-icon.py")

        verify_ico_bytes((asset_dir / "RutaWave.ico").read_bytes(), ICO_SIZES)
        verify_ico_bytes((asset_dir / "RutaWave-tray.ico").read_bytes(), TRAY_SIZES)
        for sz in PNG_SIZES:
            verify_png_bytes((asset_dir / f"RutaWave-{sz}.png").read_bytes(), sz)


def render_preview(asset_dir: Path, preview_dir: Path) -> None:
    preview_dir.mkdir(parents=True, exist_ok=True)
    master_full = render_master(asset_dir)
    master_no_outer = render_master(asset_dir, exclude_layers={"ring-outer.svg"})

    strip_sizes = [16, 20, 24, 32, 44, 150, 256]
    pad = 16
    total_w = sum(strip_sizes) + pad * (len(strip_sizes) + 1)
    total_h = 256 + pad * 2

    for bg_name, bg_rgb in (("dark", (0x1C, 0x1C, 0x1C)), ("light", (0xF3, 0xF3, 0xF3))):
        sheet = Image.new("RGBA", (total_w, total_h), (*bg_rgb, 255))
        x = pad
        for sz in strip_sizes:
            icon = downsample_frame(master_full, sz)
            y = (total_h - sz) // 2
            sheet.alpha_composite(icon, (x, y))
            x += sz + pad
        sheet.save(preview_dir / f"strip-{bg_name}.png")

    # Zoomed 4x side-by-side comparison at 16, 20, 24 px: full 3 rings (left) vs without ring-outer (right).
    small_sizes = [16, 20, 24]
    zoom = 4
    cols = 2
    comp_w = pad + (24 * zoom + pad) * cols
    comp_h = pad + sum(sz * zoom + pad for sz in small_sizes)
    for bg_name, bg_rgb in (("dark", (0x1C, 0x1C, 0x1C)), ("light", (0xF3, 0xF3, 0xF3))):
        comp = Image.new("RGBA", (comp_w, comp_h), (*bg_rgb, 255))
        y = pad
        for sz in small_sizes:
            with_outer = downsample_frame(master_full, sz).resize(
                (sz * zoom, sz * zoom), Image.Resampling.NEAREST
            )
            no_outer = downsample_frame(master_no_outer, sz).resize(
                (sz * zoom, sz * zoom), Image.Resampling.NEAREST
            )
            comp.alpha_composite(with_outer, (pad, y))
            comp.alpha_composite(no_outer, (pad * 2 + 24 * zoom, y))
            y += sz * zoom + pad
        comp.save(preview_dir / f"compare-small-4x-{bg_name}.png")


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description="Generate RutaWave Windows icon assets.")
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--check", action="store_true", help="Verify committed assets are up to date.")
    group.add_argument("--preview", type=Path, metavar="DIR", help="Render dark/light preview strips.")
    args = parser.parse_args(argv)

    if args.check:
        check_all(ASSET_DIR)
        print("OK: all icon assets match generator output and pass structural checks.")
    elif args.preview is not None:
        render_preview(ASSET_DIR, args.preview)
        print(f"Wrote preview contact sheets to {args.preview}")
    else:
        written = generate_all(ASSET_DIR, ASSET_DIR)
        for p in written:
            print(f"Generated {p.relative_to(REPO_ROOT)} ({p.stat().st_size} bytes)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
