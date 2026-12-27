"""Create source and ready-to-run archives from an explicit, reviewable file list."""
from hashlib import sha256
import json
from pathlib import Path
import zipfile

ROOT = Path(__file__).resolve().parents[1]
NAME = "SD2-PC-DASHBOARD"
RELEASE = ROOT / "release"
FILES = """
.gitattributes .gitignore Flash.cmd Flash.command README.md THIRD_PARTY.md
docs/development.md docs/preview.png
firmware/SD2-PC-DASHBOARD.bin firmware/SD2-PC-DASHBOARD.sha256
firmware/Sd2Display/Dashboard.h firmware/Sd2Display/DeviceConfig.h
firmware/Sd2Display/Glyphs.h firmware/Sd2Display/Readings.h
firmware/Sd2Display/Sd2Display.ino firmware/Sd2Display/Sd2Display.ino.globals.h
flasher/flash.py flasher/requirements.txt flasher/start.py
licenses/ArduinoJson.md licenses/Montserrat.txt licenses/LVGL.txt licenses/ESP8266.txt licenses/TFT_eSPI.txt
licenses/windows/HidSharp.txt licenses/windows/MPL-2.0.txt licenses/windows/aspnetcore-notices.txt
licenses/windows/dotnet-notices.txt licenses/windows/dotnet.txt licenses/windows/system-notices.txt
server/AppLog.cs server/Monitoring/HardwareReader.cs server/Monitoring/Metrics.cs
server/Monitoring/NetworkReader.cs server/Monitoring/PowerReadings.cs
server/Monitoring/Sampler.cs server/Monitoring/WindowsMetrics.cs server/Program.cs
server/Sd2MetricsTray.csproj server/Settings.cs server/TrayContext.cs server/Web/MetricsServer.cs
server/app.manifest server/build.cmd server/settings.json server/tests/Checks.csproj
server/tests/Program.cs server/tests/SensorHistory.cs server/tray.ico server/watch-memory.ps1
tests/check_display.cpp tests/test_flash.py
tools/build_firmware.py tools/check_display.py tools/make_glyphs.py tools/package.py
""".split()


def main():
    exe = RELEASE / "server/Sd2MetricsTray.exe"
    if not exe.is_file() or b'requireAdministrator' not in exe.read_bytes():
        raise SystemExit("Build the x64 administrator tray app first.")
    template = json.loads((ROOT / "server/settings.json").read_text(encoding="utf-8"))
    if template != {"ListenAddress": "0.0.0.0", "Port": 5487, "EnableHardwareSensors": True,
                    "EnableNetworkMetrics": False, "DefaultInterface": "以太网",
                    "SampleIntervalMs": 1000, "IdleIntervalMs": 5000}:
        raise SystemExit("Restore the public server/settings.json defaults before packaging.")
    image = ROOT / f"firmware/{NAME}.bin"
    if sha256(image.read_bytes()).hexdigest() != image.with_suffix(".sha256").read_text().split()[0]:
        raise SystemExit("Rebuild firmware and checksum together.")
    checksums = []
    for source in (True, False):
        out = RELEASE / (NAME + ("-source.zip" if source else ".zip"))
        paths = {name: ROOT / name for name in FILES}
        if not source:
            paths["server/Sd2MetricsTray.exe"] = exe
        with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
            for name, path in sorted(paths.items()):
                if path.resolve() != path or not path.is_file():
                    raise SystemExit(f"Missing or linked file: {name}")
                info = zipfile.ZipInfo(f"{NAME}/{name}")
                info.create_system = 3
                info.external_attr = (0o100755 if name == "Flash.command" else 0o100644) << 16
                archive.writestr(info, path.read_bytes(), compress_type=zipfile.ZIP_DEFLATED)
        with zipfile.ZipFile(out) as archive:
            if archive.testzip() or len(archive.namelist()) != len(paths):
                raise SystemExit(f"Archive verification failed: {out.name}")
        digest = sha256(out.read_bytes()).hexdigest()
        checksums.append(f"{digest}  {out.name}\n")
        print(out.name, len(paths), "files")
    (RELEASE / "SHA256SUMS").write_text("".join(checksums), encoding="ascii", newline="\n")


if __name__ == "__main__":
    main()
