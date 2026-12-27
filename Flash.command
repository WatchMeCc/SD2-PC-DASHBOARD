#!/bin/sh
cd "$(dirname "$0")" || exit 1
if command -v python3 >/dev/null 2>&1; then
    python3 -I -X utf8 flasher/start.py "$@"
    result=$?
else
    echo "请先从 https://www.python.org/downloads/ 安装 Python 3.10 或更高版本。"
    result=1
fi
if [ -t 0 ]; then
    printf '\n按回车退出…'
    read -r reply
fi
exit "$result"
