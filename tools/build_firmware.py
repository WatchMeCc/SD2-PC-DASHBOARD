"""Build only the generic SD2 image. No port, network credentials or backup required."""
import argparse
import hashlib
from pathlib import Path
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[1]
FIRMWARE = ROOT / "firmware"
FQBN = "esp8266:esp8266:generic:eesz=4M2M,FlashMode=dio,FlashFreq=40,xtal=80"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cli", default="arduino-cli")
    parser.add_argument("--config-file", type=Path)
    args = parser.parse_args()
    cmd = [args.cli]
    if args.config_file:
        cmd.extend(["--config-file", str(args.config_file)])
    with tempfile.TemporaryDirectory() as tmp:
        build = Path(tmp)
        subprocess.run(cmd + ["compile", "--fqbn", FQBN, "--jobs", "6", "--build-path",
                              str(build), str(FIRMWARE / "Sd2Display")], check=True)
        data = (build / "Sd2Display.ino.bin").read_bytes()
    if not (0x1000 < len(data) <= 0x7f000 and data[:4] == bytes.fromhex("e9020240")
            and data[0x1000] == 0xe9 and b"SD2-PC-DASHBOARD boot" in data):
        raise SystemExit("Unexpected SD2 image or overlap with configuration sector")
    if any(token in data for token in [b"/Users/", b"/home/", b"\\Users\\", b"PrivateNetwork.h"]):
        raise SystemExit("Local path or private header in firmware. Check build flags.")
    out = FIRMWARE / "SD2-PC-DASHBOARD.bin"
    out.write_bytes(data)
    digest = hashlib.sha256(data).hexdigest()
    out.with_suffix(".sha256").write_text(f"{digest}  {out.name}\n", encoding="ascii", newline="\n")
    print(f"{out.name}: {len(data)} bytes, SHA-256 {digest}")


if __name__ == "__main__":
    main()
