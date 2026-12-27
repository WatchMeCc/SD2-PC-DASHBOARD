#pragma once
// ESP8266 Arduino Core 会将此文件同时包含到草图和 TFT_eSPI 中。
// 原机使用硬件 CS (GPIO15)。不要定义 TFT_CS，库会启用 spi.setHwCs(1)。
#define USER_SETUP_LOADED 1
#define ST7789_DRIVER 1
#define TFT_WIDTH 240
#define TFT_HEIGHT 240
#define TFT_DC 0
#define TFT_RST 2
#define TFT_MOSI 13
#define TFT_SCLK 14
#define TFT_RGB_ORDER 0
#define SPI_FREQUENCY 40000000
#define DISABLE_ALL_LIBRARY_WARNINGS
