#include <Arduino.h>
#include <ESP8266WiFi.h>
#include <ESP8266HTTPClient.h>
#include <TFT_eSPI.h>
#include "Dashboard.h"
#include "DeviceConfig.h"

namespace {
TFT_eSPI lcd;
sd2::DeviceConfig config{};
bool configured=false;
sd2::Painter painter;
sd2::Tile previous[sd2::Count];
constexpr uint8_t backlight=5;
constexpr uint32_t intervalMs=1000, staleMs=5000;
uint32_t lastRequest, lastValid, lastJoin;
bool haveData=false;
int lastStatus=-1;

void redraw(const sd2::Readings &readings, bool force=false) {
    for(int i=0; i<sd2::Count; ++i) {
        const sd2::Tile tile=sd2::format(i,readings.value[i],config.ramGiB,config.vramGiB);
        if(!force && tile==previous[i]) continue;
        painter.draw(i,tile);
        lcd.startWrite();
        lcd.setAddrWindow(sd2::left(i),sd2::top(i),sd2::Width,sd2::Height);
        lcd.pushColors(painter.pixels,sd2::Width*sd2::Height,true);
        lcd.endWrite();
        previous[i]=tile;
        yield();
    }
}

bool fetchReadings(sd2::Readings &sample) {
    WiFiClient client;
    client.setTimeout(1250);
    HTTPClient http;
    http.setReuse(false);
    http.setTimeout(1250);
    if(!http.begin(client,config.host,config.port,"/metrics")) return false;
    int code=http.GET();
    // The tray sets Content-Length and returns one uncompressed JSON object.
    const int bytes=http.getSize();
    bool ok=code==HTTP_CODE_OK && bytes>0 && bytes<=1536 &&
            sd2::parseMetrics(http.getStream(),sample);
    http.end();
    return ok;
}

void joinNetwork() {
    lastJoin=millis();
    WiFi.begin(config.ssid,config.password);
}
}

void setup() {
    Serial.begin(115200);
    Serial.println();
    Serial.println(F("SD2-PC-DASHBOARD boot"));
    digitalWrite(backlight,HIGH);
    pinMode(backlight,OUTPUT);
    lcd.init();
    lcd.setRotation(0);
    lcd.fillScreen(sd2::Background);
    redraw(sd2::Readings{},true);
    analogWriteRange(255);
    analogWrite(backlight,220);
    Serial.println(F("SD2 display ready"));
    WiFi.persistent(false);
    configured = ESP.flashRead(sd2::ConfigAddress, reinterpret_cast<uint32_t *>(&config),
                               sizeof(config)) && config.valid();
    if (!configured) {
        WiFi.mode(WIFI_OFF);
        Serial.println(F("SD2 invalid config; run the flash wizard again"));
        return;
    }
    WiFi.mode(WIFI_STA);
    WiFi.setAutoReconnect(true);
    joinNetwork();
    lastRequest=millis()-intervalMs;
}

void loop() {
    if (!configured) { delay(500); return; }
    const uint32_t now=millis();
    if(now-lastRequest<intervalMs) { delay(10); return; }
    lastRequest=now;
    int status=0;
    if(WiFi.status()==WL_CONNECTED) {
        status=1;
        sd2::Readings sample;
        if(fetchReadings(sample)) {
            redraw(sample);
            lastValid=millis();
            haveData=true;
            status=2 + (std::isfinite(sample.value[4])?1:0) + (std::isfinite(sample.value[5])?2:0);
        }
    } else if(now-lastJoin>=20000) joinNetwork();
    if(haveData && millis()-lastValid>=staleMs) {
        redraw(sd2::Readings{});
        haveData=false;
    }
    if(status!=lastStatus) {
        lastStatus=status;
        if(status==0) Serial.println(F("SD2 waiting for WiFi"));
        else if(status==1) Serial.println(F("SD2 WiFi OK; waiting for PC"));
        else Serial.printf("SD2 metrics OK; CPU watts=%s GPU watts=%s\n",
            ((status-2)&1)?"yes":"missing",((status-2)&2)?"yes":"missing");
    }
    delay(5);
}
