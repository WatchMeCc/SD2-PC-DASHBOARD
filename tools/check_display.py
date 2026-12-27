"""Exercise the real firmware parser and renderer on a C++17 host."""
import argparse
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from flasher.flash import Settings


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("arduinojson", type=Path, help="ArduinoJson 6.20.0 src directory")
    parser.add_argument("--sample", type=Path, help="JSON exported by the tray test suite")
    parser.add_argument("--preview", action="store_true", help="write docs/preview.png (Pillow)")
    args = parser.parse_args()
    work = ROOT / ".build"
    work.mkdir(exist_ok=True)
    test = work / "check_display"
    screen = work / "screen.ppm"
    config = work / "synthetic.bin"
    config.write_bytes(Settings("测试 Lab", "*" * 12, "192.0.2.8", 6000, 64, 12).encode())
    subprocess.run(["c++", "-std=c++17", "-Wall", "-Wextra", "-Werror", "-I", args.arduinojson,
                    "-I", ROOT / "firmware/Sd2Display", ROOT / "tests/check_display.cpp",
                    "-o", test], check=True)
    subprocess.run([test, screen, config] + ([args.sample] if args.sample else []), check=True)
    if args.preview:
        from PIL import Image
        with Image.open(screen) as frame:
            frame.resize((480, 480), Image.Resampling.NEAREST).save(ROOT / "docs/preview.png")


if __name__ == "__main__":
    main()
