#pragma once
#include <cstdint>
#include <cstddef>
#include <cstring>

namespace sd2 {
// Last sector of the first 512 KiB. Keep this layout in sync with flasher/flash.py.
// This area is separate from the sketch, LittleFS, EEPROM and Wi-Fi SDK sectors.
constexpr uint32_t ConfigAddress = 0x7f000;
struct alignas(4) DeviceConfig {
    char magic[8];
    uint16_t port, ramGiB, vramGiB;
    char ssid[33], password[65], host[16];
    uint32_t crc;

    bool valid() const {
        if (std::memcmp(magic, "SD2CFG01", 8) || !port ||
            !ramGiB || ramGiB > 9999 || !vramGiB || vramGiB > 9999 ||
            !ssid[0] || ssid[32] || password[64] || !host[0] || host[15]) return false;
        const auto *bytes = reinterpret_cast<const uint8_t *>(this);
        uint32_t sum = 0xffffffffU;
        for (size_t i=0; i<offsetof(DeviceConfig,crc); ++i) {
            sum ^= bytes[i];
            for (int bit=0; bit<8; ++bit)
                sum = (sum>>1) ^ ((sum&1) ? 0xedb88320U : 0);
        }
        return ~sum == crc;
    }
};
static_assert(sizeof(DeviceConfig)==132 && offsetof(DeviceConfig,crc)==128, "Unexpected config layout");
}
