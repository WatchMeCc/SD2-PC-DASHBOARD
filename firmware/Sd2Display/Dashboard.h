#pragma once
#include "Readings.h"
#ifdef ARDUINO
#include <pgmspace.h>
#else
#define PROGMEM
#define memcpy_P std::memcpy
#define pgm_read_byte(p) (*(p))
#endif

namespace sd2 {
#include "Glyphs.h"

// SD2 两列五行，每边留 6 像素。
constexpr int Width=112, Height=44;
constexpr int left(int i) { return 6 + (i%2)*116; }
constexpr int top(int i) { return 6 + (i/2)*46; }
constexpr uint16_t rgb565(unsigned rgb) {
    return uint16_t(((((rgb >> 16) & 255)*31+127)/255 << 11) |
                    ((((rgb >> 8) & 255)*63+127)/255 << 5) | (((rgb & 255)*31+127)/255));
}
constexpr uint16_t Background=rgb565(0x0e1633), Card=rgb565(0x152045), Edge=rgb565(0x29365e);
constexpr uint16_t Caption=rgb565(0xa7bce4), White=rgb565(0xf7f9ff), Track=rgb565(0x243665);
constexpr uint16_t Bar[] = {rgb565(0x57bdf9), rgb565(0x3988fd), rgb565(0x50dfad), rgb565(0xff8e7c)};
constexpr const char *titles[Count] = {
    "CPU Temp.", "GPU Temp.", "CPU Freq.", "GPU Freq.", "CPU Power", "GPU Power",
    "CPU Usage", "GPU Usage", "MEM", "V-RAM"
};
static_assert(left(9)+Width==234 && top(9)+Height==234, "Display bounds");

class Painter {
    static uint16_t blend(uint16_t fg, uint16_t bg, int a) {
        if (a==15) return fg;
        const int b=15-a;
        const int r=((fg>>11)*a+(bg>>11)*b+7)/15;
        const int g=(((fg>>5)&63)*a+((bg>>5)&63)*b+7)/15;
        const int blue=((fg&31)*a+(bg&31)*b+7)/15;
        return uint16_t((r<<11)|(g<<5)|blue);
    }

    void rectangle(int x,int y,int w,int h,int radius,uint16_t color) {
        for(int v=0;v<h;v++) {
            const int edge = v<h/2 ? v : h-1-v;
            const int cut = radius==4 ? (edge==0 ? 3 : edge==1 ? 1 : 0)
                          : radius==3 ? (edge==0 ? 2 : edge==1 ? 1 : 0) : 0;
            for(int u=cut;u<w-cut;u++) pixels[(y+v)*Width+x+u]=color;
            if(radius==1 && w>1 && edge==0) {
                auto row=pixels+(y+v)*Width+x;
                row[0]=row[w-1]=blend(color,Card,12);
            }
        }
    }

    int text(int x,int y,const char *str,bool big,uint16_t color,bool paint) {
        int start=x;
        for(; *str; ++str) {
            unsigned char c=*str;
            if(c<32 || c>127) continue;
            Glyph g;
            memcpy_P(&g,&glyphs[(big ? 96 : 0)+c-32],sizeof g);
            if(paint) {
                for(int v=0;v<g.h;v++) for(int u=0;u<g.w;u++) {
                    int p=v*g.w+u, col=x+g.x+u, row=y+g.y+v;
                    if(col<1 || col>=Width-1 || row<1 || row>=Height-1) continue;
                    int pair=pgm_read_byte(&masks[g.offset+p/2]);
                    int alpha=(p&1)?(pair&15):(pair>>4);
                    if(alpha) {
                        auto &dst=pixels[row*Width+col];
                        dst=blend(color,dst,alpha);
                    }
                }
            }
            x+=g.advance;
            for(unsigned j=0;j<g.count;j++) {
                Adjustment k;
                memcpy_P(&k,&pairs[g.kern+j],sizeof k);
                if(k.next==str[1]) { x+=k.pixels; break; }
            }
        }
        return x-start;
    }
public:
    // 整张卡片缓冲只占 9856 字节，避免反复清屏和堆分配。
    uint16_t pixels[Width*Height];
    int measure(const char *s,bool big) { return text(0,0,s,big,White,false); }

    void draw(int i, const Tile &tile) {
        rectangle(0,0,Width,Height,0,Background);
        rectangle(0,0,Width,Height,4,Edge);
        rectangle(1,1,Width-2,Height-2,3,Card);
        text(5,2,titles[i],false,Caption,true);
        const bool large = i<6 && measure(tile.text,true)<=102;
        text(6, i>=6 ? 16 : large ? 19 : 21, tile.text, large, White, true);
        if(i>=6) {
            rectangle(5,33,102,7,1,Track);
            if(tile.fill) rectangle(5,33,tile.fill,7,1,Bar[i-6]);
        }
    }
};
}
