# 构建、测试与恢复

[返回使用说明](../README.md)

| 路径 | 内容 |
| --- | --- |
| `Flash.command`、`Flash.cmd` | macOS 和 Windows 启动入口 |
| `flasher/` | 独立 Python 环境、交互配置、串口检测、备份和写入 |
| `firmware/Sd2Display/` | ESP8266 草图、屏幕绘制、配置解析和点阵 |
| `firmware/SD2-PC-DASHBOARD.bin`、`.sha256` | 不含用户配置的通用镜像及其校验值 |
| `server/` | Windows x64 管理员托盘程序、默认配置和测试 |
| `tools/`、`tests/` | 构建脚本、刷写模拟和屏幕渲染检查 |
| `release/` | 本地生成的 Windows 程序与 ZIP，Git 忽略此目录 |

## Windows 托盘程序

安装 [.NET 10 SDK](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0)，在 Windows 上执行 `server\build.cmd`。结果在 `release\server\`，请将 `Sd2MetricsTray.exe` 和 `settings.json` 一起使用。再次执行会保留输出目录已有的配置。

在 macOS 上也可以交叉编译 Windows 程序。下列命令会用模板覆盖输出配置，请在新的输出目录构建，或先保存已有配置。

```sh
dotnet publish server/Sd2MetricsTray.csproj -c Release -r win-x64 --self-contained true -o release/server
```

程序通过 `app.manifest` 请求管理员权限。不会注册为 Windows 服务。要检查长期运行时的内存和句柄数，可在 Windows 运行 `server\watch-memory.ps1 -Minutes 120 -IntervalSeconds 15 -Poll`，脚本在临时目录生成 CSV。

### 数据接口

小屏每秒请求一次 `GET /metrics`。服务端提供带 `Content-Length` 的 JSON。功耗取设备级读数，优先选择封装或整卡功耗，缺失时尝试 PPT 或 GPU Power。多个同级读数取最大值，避免将分项相加。

| 字段 | 单位及含义 |
| --- | --- |
| `cpu_temp`、`gpu_temp` | 温度，°C |
| `cpu_freq_mhz`、`gpu_freq_mhz` | 核心频率，MHz |
| `cpu_power_w`、`gpu_power_w` | 功耗，W，保留一位小数，缺失为 `null`，有效的 0 保留 |
| `cpu_usage`、`gpu_usage` | 使用率，0–100 |
| `mem_used_gb`、`vram_used_gb` | 已用内存和显存，GiB。总容量存放在 SD2 配置中 |
| `net_up_Bps`、`net_down_Bps` | 上传和下载速率，字节/秒。默认关闭并返回 0 |

开启网速后可通过 `GET /metrics?iface=WLAN` 指定网卡。用 PowerShell 的 `Get-NetAdapter` 确认名称。中文名称需进行 URL 编码。网速需要两次采样才能计算。

## 固件

普通刷写直接使用仓库中的通用固件。修改固件时，安装 [Arduino CLI](https://arduino.github.io/arduino-cli/latest/installation/) 和 [ESP8266 Arduino Core](https://arduino-esp8266.readthedocs.io/en/3.1.2/installing.html)。以下从项目根目录执行，Windows 可将 `python3` 换成 `py -3`。

```sh
arduino-cli core update-index --additional-urls https://arduino.esp8266.com/stable/package_esp8266com_index.json
arduino-cli core install esp8266:esp8266@3.1.2 --additional-urls https://arduino.esp8266.com/stable/package_esp8266com_index.json
arduino-cli lib install TFT_eSPI@2.5.43 ArduinoJson@6.20.0
python3 tools/build_firmware.py
```

脚本选择 Generic ESP8266 Module、4M2M、DIO、40 MHz Flash 和 80 MHz CPU。屏幕参数由 `Sd2Display.ino.globals.h` 统一传给 TFT_eSPI。构建只更新通用镜像和 SHA-256 文件，无需串口或私有头文件。字形已包含在源码中。如需更新，执行 `python3 tools/make_glyphs.py` 生成小号 Montserrat 字形和大号斜体数字后重新构建。脚本下载并校验 LVGL 8.3.11 的点阵文件，也可在命令末尾指定本地 `lv_font_montserrat_14.c` 路径。

### 刷写布局

| 物理地址 | 用途 |
| --- | --- |
| `0x000000–0x000FFF` | 保留引导扇区，必须与通用固件一致 |
| `0x001000–0x07EFFF` | 应用，剩余字节填充为 `0xFF`，避免旧应用残留 |
| `0x07F000–0x07FFFF` | 4 KiB 配置扇区。前 132 字节为标识、端口、两项容量、SSID、密码、IPv4 字符串和 CRC32 |
| `0x080000–0x3FFFFF` | 保留原数据，包含 LittleFS、EEPROM 和 SDK 区域 |

配置布局由 `flasher/flash.py` 和 `firmware/Sd2Display/DeviceConfig.h` 共同约定。配置无效时小屏不尝试联网。串口调试速率为 115200。CRC 和镜像校验用于发现数据错误，配置以明文存放，不应公开设备镜像。

### 备份与恢复

首次刷写前的备份是回到刷写前状态的依据。后续备份包含当时的配置。请将首次备份单独保管，记录对应设备，不要混用其他 SD2 的镜像。

1. 找到用户主目录下 `.sd2-pc-dashboard/backups/` 中对应的时间目录。确认 `sd2-backup.bin` 大小为 4,194,304 字节，且 SHA-256 与同目录 `SHA256SUMS` 一致。macOS 在备份目录运行 `shasum -a 256 -c SHA256SUMS`，Windows 使用 `Get-FileHash .\sd2-backup.bin -Algorithm SHA256` 比对。
2. 若只是变更网络、容量或端口，重新运行刷写向导即可。若确需回退，确认是原设备且供电稳定，关闭全部串口监视器。**整片恢复会覆盖设备当前的程序、文件系统和网络配置。**
3. 使用安装了 esptool 5.7.0 的 Python，在备份目录运行下列命令。把 `PORT` 替换为实际串口。向导使用的 Python 位于用户主目录 `.sd2-pc-dashboard/venv-主版本.次版本/` 下的 `bin/python`（macOS）或 `Scripts\python.exe`（Windows）。

```sh
python -m esptool --chip esp8266 --port PORT write-flash 0x0 sd2-backup.bin
```

## 测试与分发

```sh
python3 -m unittest discover -s tests -v
dotnet run --project server/tests/Checks.csproj -c Release -- --export sample-metrics.json
python3 tools/check_display.py /path/to/ArduinoJson/src --sample sample-metrics.json
python3 tools/package.py
```

- 第一项在内存中模拟设备，不打开串口。第二项用回环地址和临时端口运行接口测试，传感器历史记录测试仅在 Windows 上运行。
- 第三项需要 C++17 编译器，请将路径换成 ArduinoJson 6.20.0 的 `src` 目录。它用向导生成的虚拟参数和托盘测试样本验证显示。加 `--preview` 可用 Pillow 将 240 × 240 屏幕帧按整数倍放大为 README 的 480 × 480 预览图。
- 打包前先构建 Windows 程序。脚本只收录清单内的文件，使用仓库的默认 `server/settings.json`，不会复制本地使用中的发布配置。生成的 `release/SD2-PC-DASHBOARD-source.zip` 对应源码目录，`release/SD2-PC-DASHBOARD.zip` 另含管理员托盘 EXE。两者的校验值见 `release/SHA256SUMS`。
- 发布前检查 Git 文件列表与配置差异。仅提交本项目的源码、通用固件和文档，用户包可作为 GitHub Release 附件。不要提交个人备份、网络参数、编译缓存、调试日志或测试输出。
