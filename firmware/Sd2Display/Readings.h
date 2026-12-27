#pragma once
#include <ArduinoJson.h>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>

namespace sd2 {
constexpr int Count = 10;
constexpr const char *fields[Count] = {
    "cpu_temp", "gpu_temp", "cpu_freq_mhz", "gpu_freq_mhz", "cpu_power_w", "gpu_power_w",
    "cpu_usage", "gpu_usage", "mem_used_gb", "vram_used_gb"
};

struct Readings {
    double value[Count];
    Readings() { for (auto &v : value) v = NAN; }
};

// 兼容旧托盘程序，缺少功耗时保留其它读数。仅接受有效的完整指标快照。
template<class Input>
bool parseMetrics(Input &input, Readings &result) {
    StaticJsonDocument<1024> doc;
    if (deserializeJson(doc, input, DeserializationOption::NestingLimit(2)) || !doc.is<JsonObject>()) return false;
    Readings sample;
    for (int i=0; i<Count; ++i) {
        JsonVariantConst field = doc[fields[i]];
        if (field.isNull() && (i==4 || i==5)) continue;
        if (!field.is<double>()) return false;
        double v = field.as<double>();
        if (!std::isfinite(v) || v < 0) return false;
        if ((i<2 && v>999) || (i>=2 && i<4 && v>99999) ||
            ((i==6 || i==7) && v>100) || (i>=8 && v>9999)) return false;
        if ((i==4 || i==5) && v >= 9999.95) continue;
        sample.value[i]=v;
    }
    result=sample;
    return true;
}

struct Tile {
    char text[24] = {};
    uint8_t fill = 0;
    bool operator==(const Tile &other) const {
        return fill == other.fill && std::strcmp(text,other.text)==0;
    }
};

inline Tile format(int i, double v, int ramGiB, int vramGiB) {
    Tile out;
    if (!std::isfinite(v)) {
        std::strcpy(out.text, (i==4||i==5) ? "-- W" : "--");
        return out;
    }
    if (i<2) std::snprintf(out.text,sizeof(out.text),"%.2f\x7f",v);
    else if (i<4) std::snprintf(out.text,sizeof(out.text),"%.0f",v);
    else if (i<6) {
        // 非负瓦数先转为十分之一瓦，避免 printf 将 0.05 舍到偶数。
        const unsigned tenths = unsigned(std::floor(v*10.0 + 0.5000001));
        std::snprintf(out.text,sizeof(out.text),"%u.%u W",tenths/10,tenths%10);
    } else {
        double fraction;
        if (i<8) {
            std::snprintf(out.text,sizeof(out.text),"%.1f%%",v);
            fraction=v/100.0;
        } else {
            const int capacity = i==8 ? ramGiB : vramGiB;
            if (capacity<=0) { std::strcpy(out.text,"--"); return out; }
            std::snprintf(out.text,sizeof(out.text),"%.1f/%dG",v,capacity);
            fraction=v/capacity;
        }
        out.fill=uint8_t(std::round((fraction>1 ? 1 : fraction)*102.0));
    }
    return out;
}
}
