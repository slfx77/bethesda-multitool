#!/usr/bin/env python3
"""Turn a capture into review media: a screenshot PNG into a JPEG (quality 90, as every earlier review picture), a
small PNG (a sprite, a game image, a chart) kept as it is, a WAV into an MP3 (192 kbit/s, as the earlier music clips).
Never overwrites a file.

Run with the media environment (Pillow pinned in requirements-media.txt; ffmpeg on PATH for MP3):

    TestOutput/owner-review-venv/Scripts/python.exe -I -B tools/owner_review/media_post.py jpeg --in a.png --out b.jpg
    TestOutput/owner-review-venv/Scripts/python.exe -I -B tools/owner_review/media_post.py mp3 --in a.wav --out b.mp3
    TestOutput/owner-review-venv/Scripts/python.exe -I -B tools/owner_review/media_post.py copy --in a.png --out b.png
"""

from __future__ import annotations

import argparse
import shutil
import subprocess
import sys
from pathlib import Path


def to_jpeg(source: Path, target: Path, quality: int = 90):
    from PIL import Image  # the pinned media environment provides Pillow

    if target.exists():
        raise SystemExit(f"{target} exists")
    with Image.open(source) as image:
        image.convert("RGB").save(target, "JPEG", quality=quality, optimize=False, progressive=False,
                                  subsampling=0 if quality >= 90 else 2)


def to_mp3(source: Path, target: Path, bitrate: str = "192k"):
    if target.exists():
        raise SystemExit(f"{target} exists")
    ffmpeg = shutil.which("ffmpeg")
    if ffmpeg is None:
        raise SystemExit("ffmpeg is not on PATH")
    command = [ffmpeg, "-nostdin", "-hide_banner", "-loglevel", "error", "-n", "-i", str(source), "-map_metadata",
               "-1", "-fflags", "+bitexact", "-flags:a", "+bitexact", "-codec:a", "libmp3lame", "-b:a", bitrate,
               str(target)]
    result = subprocess.run(command, capture_output=True)
    if result.returncode != 0:
        raise SystemExit(result.stderr.decode("utf-8", "replace"))


def copy(source: Path, target: Path):
    if target.exists():
        raise SystemExit(f"{target} exists")
    shutil.copyfile(source, target)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("op", choices=("jpeg", "mp3", "copy"))
    parser.add_argument("--in", dest="source", required=True)
    parser.add_argument("--out", dest="target", required=True)
    parser.add_argument("--quality", type=int, default=90)
    parser.add_argument("--bitrate", default="192k")
    args = parser.parse_args(argv)
    source, target = Path(args.source), Path(args.target)
    target.parent.mkdir(parents=True, exist_ok=True)
    if args.op == "jpeg":
        to_jpeg(source, target, args.quality)
    elif args.op == "copy":
        copy(source, target)
    else:
        to_mp3(source, target, args.bitrate)
    print(target)
    return 0


if __name__ == "__main__":
    sys.exit(main())
