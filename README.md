# SD2-PC-DASHBOARD

把 SD2 小屏变成 PC 硬件仪表盘。Windows 托盘程序采集 CPU、GPU、内存和显存数据，SD2 每秒通过 Wi-Fi 刷新一次。电脑和小屏在同一个局域网即可，日常使用无需 USB 数据连接。

[下载完整发布包](https://github.com/WatchMeCc/SD2-PC-DASHBOARD/releases/latest/download/SD2-PC-DASHBOARD.zip) · [查看版本和校验文件](https://github.com/WatchMeCc/SD2-PC-DASHBOARD/releases)

![SD2 屏幕预览，使用模拟数据展示温度、频率、功耗、使用率和容量](docs/preview.png)

> **处理器**目前仅支持 AMD。
>
> **独立显卡**支持 NVIDIA（N 卡）和 AMD Radeon（A 卡）。已有 NVIDIA 显卡实测可用。温度、频率、功耗等指标的可用性取决于显卡型号和驱动。
>
> **运行 PC 服务端前，必须先安装 [PawnIO 官方签名版](https://pawnio.eu/)**，并根据显卡品牌安装 NVIDIA 或 AMD 显卡驱动。服务端仅支持 Windows x64，需要管理员权限。macOS 可以刷写 SD2。

## 先核对 SD2 硬件

仅适用于下表对应的 SD2 版本。同名产品可能使用不同的主控或屏幕，**请勿向 ESP32、其他分辨率或不同接线的设备刷写**。

| 部件 | 支持的规格 |
| --- | --- |
| 主控与闪存 | ESP8266EX，4 MiB Flash，DIO 40 MHz，CPU 80 MHz |
| 屏幕 | ST7789，240 × 240，硬件 SPI，旋转 0 |
| 引脚 | SCLK 14、MOSI 13、CS 15、DC 0、RST 2、背光 5（均为 GPIO 编号） |
| USB 串口 | CH340，USB 标识 `1A86:7523`，支持自动进入下载模式 |
| 网络 | 2.4 GHz Wi-Fi，SD2 能访问 Windows PC 的局域网 IPv4 地址 |

使用能传数据的 USB 线。若没有出现串口，请安装沁恒 WCH 的 CH340 驱动（[Windows](https://www.wch.cn/downloads/CH341SER_EXE.html) · [macOS](https://www.wch.cn/downloads/CH341SER_MAC_ZIP.html)），重新插拔后再试。向导能检查串口、芯片、闪存大小和引导扇区，无法自动识别屏幕接线。

## 1. 运行 Windows 托盘服务端

1. 下载并完整解压发布包 `SD2-PC-DASHBOARD.zip`。若下载的是源码，请先按[构建说明](docs/development.md)生成 Windows 程序。发布包已包含 .NET 运行时。
2. 安装 PawnIO。关闭旧版 SD2 托盘程序或旧的 MetricsBridge 服务，以免占用同一端口。
3. 双击 `server/Sd2MetricsTray.exe`，同意 Windows 的管理员权限提示。保持同目录下的 `settings.json` 与程序放在一起。启动后只显示通知区域图标，右键可选「重启」或「关闭」。
4. 在本机打开 [http://127.0.0.1:5487/metrics](http://127.0.0.1:5487/metrics)。看到 JSON 数据后，运行 `ipconfig`，记下连接家庭网络的网卡的 **IPv4 地址**。建议在路由器上为这台 PC 保留该地址。
5. 仅在可信的专用网络中允许该程序接收入站 TCP 连接。可用同一局域网的手机访问 `http://<PC的IPv4地址>:5487/metrics` 复查。请勿开放公网端口。

## 2. 从 macOS 或 Windows 刷写

刷写电脑需安装 [Python 3.10 或更高版本](https://www.python.org/downloads/)，建议使用 3.12 或更新版本。Windows 安装时勾选将 Python 加入 PATH。首次运行会联网安装 [esptool 5.7.0](https://pypi.org/project/esptool/5.7.0/) 和串口依赖，使用独立环境。包内已有通用固件，无需安装 Arduino IDE。

| 系统 | 在解压后的项目根目录启动 | 只演练输入、不连接设备 |
| --- | --- | --- |
| macOS | 双击 `Flash.command`，或在终端运行 `sh Flash.command` | `sh Flash.command --dry-run` |
| Windows | 双击 `Flash.cmd` | 在 PowerShell 运行 `.\Flash.cmd --dry-run` |

接好 SD2，关闭其他串口工具。选择对应的串口后，依次填写以下六项。有默认值的项目可按回车接受。

| 提问 | 输入说明 | 默认值 |
| --- | --- | --- |
| Wi-Fi 名称 | 2.4 GHz 网络名，区分大小写，最多 32 个 UTF-8 字节 | 必填 |
| Wi-Fi 密码 | 输入时不回显。支持 8–63 个可打印 ASCII 字符或 64 位十六进制 PSK | 开放网络可留空 |
| PC 的 IPv4 地址 | 填运行托盘端的 Windows 电脑地址。用 Mac 刷写时也填 Windows 的地址 | 必填 |
| PC 服务端口 | 与服务端 `Port` 一致，范围 1–65535 | `5487` |
| 内存总容量 | 物理内存，单位 GiB，填整数 | `32` |
| 显存总容量 | 独显的专用显存，单位 GiB，不计共享内存 | `24` |

**容量由用户设置。** 服务端只发送已用量。小屏用刷写时填写的总容量显示分母和计算进度条。例如，装有 64 GiB 内存、12 GiB 显存就填 `64` 和 `12`。日后更换硬件、网络或 PC 地址，再运行向导即可。

核对串口和参数后输入 `FLASH`。其他输入会取消。向导先备份并校验全部 4 MiB 闪存，再更新应用和配置，完成后核对整片闪存并重启。**过程可能需要几分钟，切勿拔线或断电。** 如果固件已相同，只更新有变动的配置扇区。不要单独烧录通用 `.bin`，它不含联网配置。

## 3. 查看屏幕

左右两列依次显示 CPU 和 GPU 的温度（°C）、频率（MHz）、功耗（W）和使用率，最后一行显示内存与显存。缺失功耗显示 `-- W`，断开数据源约 5 秒后清空过期读数。连接恢复后自动刷新。

| 遇到的问题 | 检查方法 |
| --- | --- |
| 找不到串口 | 检查 CH340 驱动、USB 数据线和串口占用。Windows 查看设备管理器中的「端口」，macOS 查看 `/dev/cu.*`。 |
| 引导扇区不匹配 | 向导会停止写入。重新核对设备版本，保留原厂固件，勿绕过检查。 |
| 屏幕一直显示 `--` | 检查 2.4 GHz 网络、密码、PC 地址与端口、来宾网络隔离和 Windows 防火墙。确认其他局域网设备能打开接口。 |
| 有使用率但没有功耗 | 核对 PawnIO、对应品牌的显卡驱动、管理员权限和 `EnableHardwareSensors`。查看 `%LOCALAPPDATA%\Sd2MetricsTray\app.log`。 |
| 内存或显存条不准 | 检查刷写时填写的两项总容量。进度条上限为 100%。 |

## 服务端配置

用 UTF-8 编辑 EXE 同目录的 [settings.json](server/settings.json)，保存后右键托盘选择「重启」。键名区分大小写。兼容旧版中文键，同一项不能中英文重复填写。

| 英文键名 | 默认值 | 用途 |
| --- | --- | --- |
| `ListenAddress` | `0.0.0.0` | 监听所有 IPv4 网卡。可指定本机局域网地址。设为 `127.0.0.1` 后只有本机可访问。 |
| `Port` | `5487` | HTTP 端口，修改后同步更新小屏并检查防火墙。 |
| `EnableHardwareSensors` | `true` | 采集硬件温度、频率、功耗及显卡数据。 |
| `EnableNetworkMetrics` | `false` | 可选网速采集。本版小屏不显示网速，关闭不影响局域网访问。 |
| `DefaultInterface` | `以太网` | 开启网速时使用的 Windows 网卡名称。按系统实际名称填写。 |
| `SampleIntervalMs` | `1000` | 正常采样间隔，250–60000 毫秒。 |
| `IdleIntervalMs` | `5000` | 30 秒无访问后生效，不能小于正常间隔或高于 60000 毫秒。 |

## 隐私与备份

- 服务端提供**未加密、无身份验证**的只读 HTTP 接口。只在可信局域网内使用，限制防火墙来源，不要做公网端口映射。程序不会自动修改防火墙、注册服务或加入开机启动。
- 刷写向导在内存中组装参数，不把新密码写回源码、通用固件或命令行。**设备闪存和整片备份可能含明文 Wi-Fi 密码**。备份留在刷写电脑的用户主目录 `.sd2-pc-dashboard/backups/`，每次使用新目录，路径会显示在终端。
- 请妥善保管首次备份及同目录的 `SHA256SUMS`。不要上传备份、日志、串口输出或带个人参数的截图。恢复前应核对设备和备份，详见[开发与恢复说明](docs/development.md)。

[项目结构与构建](docs/development.md) · [第三方组件与许可](THIRD_PARTY.md)
