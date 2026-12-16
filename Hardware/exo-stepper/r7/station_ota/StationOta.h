#pragma once
// Included after the USB bench types. Only the authenticated Arduino OTA
// listener goes on the network. The USB command parser stays local.
#include <WiFi.h>
#include <Preferences.h>
#include <ArduinoOTA.h>
#include <esp_ota_ops.h>
#if defined(R7_SENSOR_STATUS)
#if defined(R8_GAME)
#include "GameStatus.h"
#else
#include "SensorStatus.h"
#endif
#endif

namespace stationota {
#if defined(R8_GAME)
constexpr char version[]="8.1G";
#elif defined(R8_LOCKED)
constexpr char version[]="8.0L";
#elif defined(R7_SENSOR_STATUS)
constexpr char version[]="7.4";
#else
constexpr char version[]="7.3";
#endif
constexpr const char* host=benchHand=='L' ? "n17-left" : "n17-right";
constexpr uint16_t port=3232;
struct Config {
    char ssid[33], key[65], digest[65];
};
static_assert(sizeof(Config)==163,"NVS layout");
static bool locked=false, configured=false, listening=false;
static uint32_t lastReport=0, lastJoin=0;
static IPAddress bound;

static int nibble(char c) {
    if(c>='0' && c<='9') return c-'0';
    if(c>='A' && c<='F') return c-'A'+10;
    if(c>='a' && c<='f') return c-'a'+10;
    return -1;
}
static bool decode(char* dest,size_t capacity,const char* src,size_t size) {
    if(!size || size%2 || size/2>=capacity) return false;
    for(size_t i=0;i<size;i+=2) {
        int a=nibble(src[i]), b=nibble(src[i+1]);
        if(a<0 || b<0 || (a==0 && b==0)) return false;
        dest[i/2]=char(a*16+b);
    }
    dest[size/2]=0;
    return true;
}
static bool valid(const Config& c) {
    if(!c.ssid[0] || c.ssid[32] || c.key[64] || strlen(c.key)<8 || c.digest[64]) return false;
    for(int i=0;i<64;++i) if(nibble(c.digest[i])<0) return false;
    return true;
}
static bool save(char* packet) {
    // USB only. No echo. Neither the build nor OTA image contains a network key.
    if(strncmp(packet,"!N17",4) || packet[4]!=benchHand || packet[5]!=',') return false;
    char* ssid=packet+6;
    char* split=strchr(ssid,',');
    if(!split) return false;
    char* pass=split+1;
    char* end=strchr(pass,',');
    if(!end || strlen(end+1)!=64) return false;
    Config c{};
    if(!decode(c.ssid,sizeof c.ssid,ssid,split-ssid) ||
       !decode(c.key,sizeof c.key,pass,end-pass)) return false;
    memcpy(c.digest,end+1,64);
    if(!valid(c)) return false;
    Preferences nvs;
    if(!nvs.begin(host,false)) return false;
    bool ok=nvs.putBytes("net1",&c,sizeof c)==sizeof c;
    nvs.end();
    memset(&c,0,sizeof c);
    return ok;
}

static bool consume(char c) {
    static char line[276];
    static size_t used=0;
    static bool reject=false;
    if(!used && !reject && c!='!') return false;
    if(controller->active() || locked || c==0) reject=true;
    if(c=='\n') {
        line[used]=0;
        bool ok=!reject && save(line);
        memset(line,0,sizeof line);
        used=0; reject=false;
        if(ok) {
            locked=true;
            motor.drive(0);
            Serial.printf("OTAGT,%c,SAVED\n",benchHand);
            Serial.flush();
            ESP.restart();
        } else Serial.printf("OTAGT,%c,REJECT\n",benchHand);
    } else if(c!='\r') {
        if(used<sizeof line-1) line[used++]=c;
        else reject=true;
    }
    return true;
}

static void begin() {
    Config c{};
    Preferences nvs;
    if(!nvs.begin(host,true)) return;
    bool ok=nvs.getBytes("net1",&c,sizeof c)==sizeof c;
    nvs.end();
    if(!ok || !valid(c) || !esp_ota_get_next_update_partition(nullptr)) return;
    WiFi.persistent(false);
    WiFi.mode(WIFI_STA);
#if defined(R8_LOCKED) || defined(R8_GAME)
    WiFi.setSleep(false);
#endif
    WiFi.setHostname(host);
    WiFi.setAutoReconnect(true);
    ArduinoOTA.setPort(port);
    ArduinoOTA.setHostname(host);
    ArduinoOTA.setPasswordHash(c.digest);
#if defined(R7_SENSOR_STATUS)
    bool statusOk=sensorstatus::init(c.digest);
    if(!statusOk) return;
#endif
    ArduinoOTA.onStart([](){
        locked=true;
        motor.drive(0);
        Serial.printf("OTAGT,%c,UPDATING\n",benchHand);
    });
    ArduinoOTA.onError([](ota_error_t e){
        motor.drive(0);
        Serial.printf("OTAGT,%c,ERROR,%u\n",benchHand,unsigned(e));
        // Never resume an interrupted write or replay queued bench commands.
        if(locked) { Serial.flush(); ESP.restart(); }
    });
    WiFi.begin(c.ssid,c.key);
    memset(&c,0,sizeof c);
    lastJoin=millis();
    configured=true;
}

static void idle() {
    uint32_t now=millis();
    bool up=configured && WiFi.status()==WL_CONNECTED && uint32_t(WiFi.localIP());
    if(listening && (!up || WiFi.localIP()!=bound)) {
#if defined(R7_SENSOR_STATUS)
        sensorstatus::end();
#endif
        ArduinoOTA.end();
        listening=false;
    }
    if(up) {
        if(!listening) {
            ArduinoOTA.begin();
            bound=WiFi.localIP();
            listening=true;
        }
        ArduinoOTA.handle();
#if defined(R7_SENSOR_STATUS)
        if(!locked) sensorstatus::poll();
#endif
    } else if(configured && now-lastJoin>15000) {
        lastJoin=now;
        WiFi.reconnect();
    }
    if(now-lastReport>=1500 && Serial.availableForWrite()>96) {
        lastReport=now;
        Serial.printf("OTAGT,%c,%s,%s,%s,%d,%d\n",benchHand,version,listening?"READY":configured?"JOIN":"SETUP",
                      listening?bound.toString().c_str():"0.0.0.0",
                      configured?int(WiFi.status()):-1,listening?WiFi.RSSI():0);
    }
}
} // namespace stationota
