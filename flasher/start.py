"""Install the pinned serial tools once, outside the project and the system Python."""
from pathlib import Path
import os
import subprocess
import sys
import venv

HERE = Path(__file__).resolve().parent


def main():
    if sys.version_info < (3, 10):
        sys.exit("需要 Python 3.10 或更高版本，请从 https://www.python.org/downloads/ 安装。")
    python = Path(sys.executable)
    # The input rehearsal and help need only Python's standard library.
    if not sys.argv[1:]:
        env = Path.home() / ".sd2-pc-dashboard" / f"venv-{sys.version_info.major}.{sys.version_info.minor}"
        python = env / ("Scripts/python.exe" if os.name == "nt" else "bin/python")
        if not python.is_file():
            print("正在准备独立的刷写环境…", flush=True)
            venv.create(env, with_pip=True)
        requirements = HERE / "requirements.txt"
        check = """
from importlib.metadata import version
from pathlib import Path
import esptool, serial, sys
for line in Path(sys.argv[1]).read_text(encoding="ascii").splitlines():
    name, pinned = line.split("==")
    if version(name) != pinned:
        sys.exit(1)
"""
        installed = subprocess.run([python, "-I", "-c", check, requirements], stderr=subprocess.DEVNULL)
        if installed.returncode:
            print("首次运行需要联网下载 esptool 和串口依赖…", flush=True)
            subprocess.run([python, "-I", "-m", "pip", "install", "--disable-pip-version-check",
                            "-r", requirements], check=True)
    return subprocess.call([python, "-I", "-X", "utf8", HERE / "flash.py", *sys.argv[1:]])


if __name__ == "__main__":
    try:
        sys.exit(main())
    except KeyboardInterrupt:
        sys.exit(130)
    except (OSError, subprocess.CalledProcessError, RuntimeError) as exc:
        sys.exit(f"无法启动刷写工具，请检查 Python、网络和用户目录权限。{exc}")
