# 第三方组件

下列说明适用于相应的第三方组件。驱动由用户自行从官方渠道安装。

## 小屏与刷写

- [ESP8266 Arduino Core 3.1.2](https://github.com/esp8266/Arduino/tree/3.1.2)，见 [LGPL 2.1](licenses/ESP8266.txt)。固件源代码及重新编译步骤见[开发说明](docs/development.md)。
- [TFT_eSPI 2.5.43](https://github.com/Bodmer/TFT_eSPI) 和 [ArduinoJson 6.20.0](https://github.com/bblanchon/ArduinoJson/tree/v6.20.0)，见 [TFT_eSPI 声明](licenses/TFT_eSPI.txt)和 [ArduinoJson 许可](licenses/ArduinoJson.md)。
- 屏幕标题和小号读数使用 [LVGL 8.3.11 的 Montserrat Medium 14 px 点阵](https://github.com/lvgl/lvgl/blob/v8.3.11/src/font/lv_font_montserrat_14.c)中的部分字符，见 [Montserrat 许可](licenses/Montserrat.txt)和 [LVGL 许可](licenses/LVGL.txt)。大号斜体数字、℃ 和 W 在本项目的 `tools/make_glyphs.py` 中用几何轮廓绘制。未分发原厂字库或设备备份。
- [esptool](https://pypi.org/project/esptool/5.7.0/) 与 [pySerial](https://pypi.org/project/pyserial/3.5/) 按需安装，未捆绑安装包。

## Windows 托盘端

下列依赖以未修改的形式通过 NuGet 引用。对应版本的源代码可从各链接获取。

| 组件 | 版本 | 许可 |
| --- | --- | --- |
| [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/3d331e3370efb858411f19511373eff65a218701) | 0.9.6 | [MPL 2.0](licenses/windows/MPL-2.0.txt) |
| [BlackSharp.Core](https://github.com/Blacktempel/BlackSharp/tree/c70b735c6cec123ee8a046ac4a0bc6c606f52cf0) | 1.0.7 | MPL 2.0 |
| [DiskInfoToolkit](https://github.com/Blacktempel/DiskInfoToolkit/tree/25319eae5781e75bcf141e844ceab2afe94d40ea) | 1.1.2 | MPL 2.0 |
| [RAMSPDToolkit-NDD](https://github.com/Blacktempel/RAMSPDToolkit/tree/3b47b960e0830fef344624ad5e389675d5f0a1ce) | 1.4.2 | MPL 2.0 |
| [HidSharp](https://software.seekye.com/hidsharp) | 2.6.4 | [HidSharp 许可](licenses/windows/HidSharp.txt) |
| [Mono.Posix.NETStandard](https://www.nuget.org/packages/Mono.Posix.NETStandard/1.0.0) | 1.0.0 | [Microsoft 许可](https://go.microsoft.com/fwlink/?linkid=869050) |

自包含的 Windows 包使用 .NET 10、Windows Desktop、ASP.NET Core 及相关 System 库。参见 [.NET 许可](licenses/windows/dotnet.txt)、[运行时声明](licenses/windows/dotnet-notices.txt)、[ASP.NET Core 声明](licenses/windows/aspnetcore-notices.txt)和 [System 库声明](licenses/windows/system-notices.txt)。
