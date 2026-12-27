@echo off
setlocal
chcp 65001 >nul
pushd "%~dp0" || exit /b 1
where py >nul 2>&1
if errorlevel 1 goto python
py -3 -I -X utf8 flasher\start.py %*
goto done
:python
where python >nul 2>&1
if errorlevel 1 goto missing
python -I -X utf8 flasher\start.py %*
goto done
:missing
echo 请先从 https://www.python.org/downloads/ 安装 Python 3.10 或更高版本，勾选 Add Python to PATH。
popd
pause
exit /b 1
:done
set "result=%errorlevel%"
popd
pause
exit /b %result%
