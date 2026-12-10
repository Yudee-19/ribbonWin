"""Builds the Microsoft Store screenshots (Store listings > Screenshots > Desktop) for RibbonWin.

Each screenshot is 1920 x 1080: the brand's night-navy gradient, a caption and a short line under it, and one
capture of the app framed below. Captures live in packaging/store-screens/src/; a missing capture is skipped with a
note, so the set can be built in parts.

Run:  python packaging/make-store-screenshots.py
Out:  packaging/store-screens/01-strip.png ... (upload them in this order; the first is the one people see first)
"""
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = Path(__file__).parent
SRC = HERE / "store-screens" / "src"
OUT = HERE / "store-screens"
W, H = 1920, 1080

NAVY_TOP = (0x26, 0x30, 0x5E)
NAVY_BOTTOM = (0x0E, 0x14, 0x30)
YELLOW = (0xFF, 0xC2, 0x33)
SOFT = (0xC9, 0xD0, 0xF0)
FONTS = Path("C:/Windows/Fonts")

# (output name, capture file in src/, caption, line under it[, crop box in capture pixels])
SHOTS = [
    ("01-strip", "strip.png", "All your windows in one scrolling strip",
     "New windows line up side by side. Nothing gets squeezed into a grid."),
    ("02-swipe", "swipe.png", "Swipe three fingers to glide through them",
     "The strip follows your fingers and settles on the window you want."),
    ("03-layouts", "layout.png", "Side by side, three in a row, or a grid",
     "One shortcut or one click in the tray. Back to the strip just as easily."),
    ("04-stacks", "stack.png", "Stack two windows in one column",
     "Keep a chat under your browser, or notes under your editor."),
    ("05-tray", "tray.png", "Everything one click away in the tray",
     "Pause, layouts and settings, right next to the clock."),
    ("06-settings", "settings.png", "Simple settings that follow your Windows theme",
     "Light or dark, your accent colour, and every shortcut in one place.", (0, 0, 1234, 515)),
    ("07-welcome", "welcome.png", "A short tour gets you started",
     "Learn the swipes and shortcuts in under a minute."),
]


def font(name: str, size: int) -> ImageFont.FreeTypeFont:
    return ImageFont.truetype(str(FONTS / name), size)


def background() -> Image.Image:
    img = Image.new("RGB", (W, H))
    px = ImageDraw.Draw(img)
    for y in range(H):
        t = y / (H - 1)
        c = tuple(round(a + (b - a) * t) for a, b in zip(NAVY_TOP, NAVY_BOTTOM))
        px.line([(0, y), (W, y)], fill=c)
    return img


def rounded(img: Image.Image, r: int) -> Image.Image:
    mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, img.width - 1, img.height - 1], r, fill=255)
    out = img.convert("RGBA")
    out.putalpha(mask)
    return out


def compose(capture: Path, caption: str, line: str, crop=None) -> Image.Image:
    canvas = background().convert("RGBA")
    d = ImageDraw.Draw(canvas)

    title_font = font("seguisb.ttf", 64)
    line_font = font("segoeui.ttf", 32)
    tw = d.textlength(caption, font=title_font)
    d.text(((W - tw) / 2, 64), caption, font=title_font, fill="white")
    lw = d.textlength(line, font=line_font)
    d.text(((W - lw) / 2, 158), line, font=line_font, fill=SOFT)
    d.rounded_rectangle([(W - 72) / 2, 222, (W + 72) / 2, 228], 3, fill=YELLOW)

    # The capture, scaled to fit the area under the caption, never enlarged past 1.4x.
    box_w, box_h, top = 1680, 790, 262
    shot = Image.open(capture).convert("RGB")
    if crop:
        shot = shot.crop(crop)
    scale = min(box_w / shot.width, box_h / shot.height, 1.4)
    shot = shot.resize((round(shot.width * scale), round(shot.height * scale)), Image.LANCZOS)
    shot = rounded(shot, 14)
    x = (W - shot.width) // 2
    y = top + (box_h - shot.height) // 2

    shadow = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle(
        [x, y + 12, x + shot.width, y + shot.height + 12], 18, fill=(0, 0, 0, 150))
    canvas = Image.alpha_composite(canvas, shadow.filter(ImageFilter.GaussianBlur(24)))
    canvas.alpha_composite(shot, (x, y))
    return canvas.convert("RGB")


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    for name, src, caption, line, *crop in SHOTS:
        capture = SRC / src
        if not capture.exists():
            print(f"skipped {name}: put a capture at {capture}")
            continue
        compose(capture, caption, line, crop[0] if crop else None).save(OUT / f"{name}.png", optimize=True)
        print(f"wrote {OUT / (name + '.png')}")


if __name__ == "__main__":
    main()
