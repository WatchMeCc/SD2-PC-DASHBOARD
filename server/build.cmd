@echo off
setlocal
chcp 65001 >nul
pushd "%~dp0" || exit /b 1
where dotnet >nul 2>&1
if errorlevel 1 (
  echo 请安装 .NET 10 SDK，再重新打开终端。
  popd
  exit /b 1
)
dotnet publish Sd2MetricsTray.csproj -c Release -r win-x64 --self-contained true -o "dist\single"
if errorlevel 1 goto failed
if not exist "..\release\server" mkdir "..\release\server"
copy /y "dist\single\Sd2MetricsTray.exe" "..\release\server\" >nul || goto failed
if not exist "..\release\server\settings.json" copy "dist\single\settings.json" "..\release\server\" >nul || goto failed
echo 发布完成，请查看上一级目录的 release\server 文件夹。已有配置将保留。
popd
exit /b 0
:failed
echo 发布失败，请检查 SDK、网络和程序占用情况。
popd
exit /b 1
