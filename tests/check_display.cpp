#include <algorithm>
#include "Dashboard.h"
#include "DeviceConfig.h"
#include <cassert>
#include <fstream>
#include <iostream>
#include <string>
#include <sstream>
using namespace sd2;
static Painter panel;
Tile formatSample(int i,double v) { return sd2::format(i,v,32,24); }
static uint16_t screen[240*240];
static std::string reading = R"({"cpu_usage":10.6,"cpu_freq_mhz":5480,"cpu_temp":40.25,"gpu_usage":52,"gpu_freq_mhz":1912,"gpu_temp":39.54,"mem_used_gb":8.4,"vram_used_gb":2,"net_up_Bps":0,"net_down_Bps":0)";
bool parse(const std::string &payload, Readings &r) {
    std::istringstream response(payload);
    return parseMetrics(response,r);
}
int main(int argc,char **argv) {
    assert(argc==3 || argc==4);
    DeviceConfig cfg;
    std::ifstream binary(argv[2],std::ios::binary);
    assert(binary.read(reinterpret_cast<char *>(&cfg),sizeof cfg) && cfg.valid());
    assert(cfg.port==6000 && cfg.ramGiB==64 && cfg.vramGiB==12);
    assert(std::string(cfg.ssid)=="测试 Lab" && std::string(cfg.host)=="192.0.2.8");
    assert(std::strlen(cfg.password)==12);
    assert(format(8,16,cfg.ramGiB,cfg.vramGiB).fill==26);
    assert(format(9,6,cfg.ramGiB,cfg.vramGiB).fill==51);
    assert(std::string(format(8,16,cfg.ramGiB,cfg.vramGiB).text)=="16.0/64G");
    assert(std::string(format(9,6,cfg.ramGiB,cfg.vramGiB).text)=="6.0/12G");
    cfg.ramGiB ^= 1;
    assert(!cfg.valid());
    Readings sample;
    assert(!parse("{}",sample));
    assert(!parse("{",sample));
    assert(parse(reading+"}",sample));
    assert(std::isnan(sample.value[4]) && std::isnan(sample.value[5]) && sample.value[1]==39.54);
    assert(parse(reading+R"(,"cpu_power_w":null,"gpu_power_w":0})",sample));
    assert(std::string(formatSample(4,sample.value[4]).text)=="-- W");
    assert(std::string(formatSample(5,sample.value[5]).text)=="0.0 W");
    assert(std::string(formatSample(5,12.35).text)=="12.4 W");
    assert(std::string(formatSample(4,23.94).text)=="23.9 W");
    assert(formatSample(7,100).fill==102 && formatSample(8,16).fill==51 && formatSample(9,32).fill==102);
    assert(!parse(reading+R"(,"cpu_power_w":"error"})",sample));
    assert(!parse(reading+R"(,"gpu_power_w":-35})",sample));
    assert(parse(reading+R"(,"cpu_power_w":68.4,"gpu_power_w":172.6})",sample));
    assert(std::string(formatSample(5,sample.value[5]).text)=="172.6 W");
    if(argc==4) {
        std::ifstream f(argv[3]); assert(f && parseMetrics(f,sample));
        std::printf("From HTTP: %.17g %.17g\n",sample.value[4],sample.value[5]);
        assert(std::string(formatSample(4,sample.value[4]).text)=="68.4 W" && std::string(formatSample(5,sample.value[5]).text)=="172.6 W");
    }
    std::fill(screen,screen+240*240,Background);
    for (int i=0;i<Count;i++) {
        auto tile=formatSample(i,sample.value[i]);
        assert(left(i)>=6 && top(i)>=6 && left(i)+Width<=234 && top(i)+Height<=234);
        assert(panel.measure(titles[i],false)<=102 && panel.measure(tile.text,i<6)<=102);
        for (auto c : std::string(titles[i])+tile.text)
            assert(glyphs[int(c)-32].advance>0);
        if (i<6) for (auto c : std::string(tile.text))
            assert(glyphs[96+int(c)-32].advance>0);
        panel.draw(i,tile);
        for (int y=0;y<Height;y++)
            std::copy_n(panel.pixels+y*Width,Width,screen+(top(i)+y)*240+left(i));
    }
    for (auto s : {"100.00\x7f", "999.9 W", "-- W", "0.0 W", "1000.0 W"})
        assert(panel.measure(s,true)>0 && panel.measure(s,true)<=102);
    assert(panel.measure("9999.0/9999G",false)<=102);
    std::ofstream file(argv[1],std::ios::binary);
    file<<"P6\n240 240\n255\n";
    for(auto c:screen){
        file.put(((c>>11)&31)*255/31); file.put(((c>>5)&63)*255/63); file.put((c&31)*255/31);
    }
    assert(file.good());
    std::cout<<"PASS original and new metrics, missing sensors, zero, decimal rounding, card bounds, label widths, RGB565 render\n";
}
