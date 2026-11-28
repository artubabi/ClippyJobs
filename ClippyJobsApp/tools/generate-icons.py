"""Generate favicon.ico (16, 32, 48 px) and apple-touch-icon.png (180 px) from favicon.svg.

Not a build step: run it by hand after changing public/favicon.svg and commit the results.
Requirements: Python 3 with Pillow (tested with 9.2), and Playwright's headless Chromium
(chrome-headless-shell, revision 1255) in ~/.cache/ms-playwright (installed by `npx playwright install`).
Usage, from the repository root:
    python3 ClippyJobsApp/tools/generate-icons.py ClippyJobsApp/public
With the same Chromium and Pillow versions the output is byte-identical to the committed files.
"""

import pathlib
import subprocess
import sys
import tempfile

from PIL import Image

CHROME = (
    pathlib.Path.home()
    / ".cache/ms-playwright/chromium_headless_shell-1255/chrome-headless-shell-linux64/chrome-headless-shell"
)


def render(svg, canvas, icon, background, out):
    with tempfile.TemporaryDirectory() as tmp:
        page = pathlib.Path(tmp, "page.html")
        inset = (canvas - icon) // 2
        page.write_text(
            f'<!doctype html><body style="margin:0;background:{background}">'
            f'<img src="{svg.resolve().as_uri()}" width="{icon}" height="{icon}" '
            f'style="display:block;margin:{inset}px"></body>'
        )
        subprocess.run(
            [
                str(CHROME),
                "--headless",
                "--no-sandbox",
                "--hide-scrollbars",
                "--force-device-scale-factor=1",
                "--allow-file-access-from-files",
                "--default-background-color=00000000",
                f"--window-size={canvas},{canvas}",
                f"--screenshot={out}",
                page.as_uri(),
            ],
            check=True,
            capture_output=True,
        )
    return Image.open(out).convert("RGBA")


public = pathlib.Path(sys.argv[1])
svg = public / "favicon.svg"
with tempfile.TemporaryDirectory() as tmp:
    sizes = [render(svg, s, s, "transparent", pathlib.Path(tmp, f"{s}.png")) for s in (48, 32, 16)]
    sizes[0].save(
        public / "favicon.ico", format="ICO", sizes=[(48, 48), (32, 32), (16, 16)], append_images=sizes[1:]
    )
    # Home-screen icons must be opaque (iOS fills transparency with black) and get their own rounded mask:
    # white page, clip inset.
    touch = render(svg, 180, 140, "#ffffff", pathlib.Path(tmp, "180.png"))
    touch.convert("RGB").save(public / "apple-touch-icon.png", optimize=True)
