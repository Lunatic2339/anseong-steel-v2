#pragma once
#include <WiFiUdp.h>
#include <mbedtls/md.h>

// NS1 is a read-only request. NG1 has a different key, a one-time board
// challenge and a short lifetime; it carries game inputs, not motor settings.
namespace sensorstatus {
static WiFiUDP udp;
static bool bound=false;
static uint8_t readKey[32],gameKey[32];
static uint32_t boot=0,issued=0;
static uint64_t challenge=0;
static bool mac(const uint8_t* secret,size_t len,const uint8_t* p,size_t size,uint8_t* out) {
    auto info=mbedtls_md_info_from_type(MBEDTLS_MD_SHA256);
    return info && !mbedtls_md_hmac(info,secret,len,p,size,out);
}
static void rotate(uint32_t now) {
    do { esp_fill_random(&challenge,sizeof challenge); } while (!challenge);
    issued=now;
}
static bool init(const char* digest) {
    boot=esp_random();
    const char read[]="N17.sensor.read.v1",game[]="ATLAS.game.unloaded.v3";
    return mac((const uint8_t*)digest,64,(const uint8_t*)read,sizeof read-1,readKey)
        && mac((const uint8_t*)digest,64,(const uint8_t*)game,sizeof game-1,gameKey);
}
static void end() {
    motion.disconnect(millis());
    udp.stop(); bound=false; challenge=0;
}
static void poll() {
    if (!bound) { bound=udp.begin(3234)!=0; return; }
    int n=udp.parsePacket();
    if (!n) return;
    const IPAddress peer=udp.remoteIP();
    const uint16_t port=udp.remotePort();
    uint8_t packet[72],tag[32];
    bool game=n==72;
    unsigned header=game?40:20;
    bool exact=(game || n==52) && udp.read(packet,n)==n;
    udp.clear();
    if (!exact || memcmp(packet,game?"NG1":"NS1",3) || packet[3]!=benchHand) return;
    const auto key=game?gameKey:readKey;
    if (!mac(key,32,packet,header,tag)) return;
    int mismatch=0;
    for (int i=0;i<32;i++) mismatch|=tag[i]^packet[header+i];
    if (mismatch || !diagnostics.sequence) return;
    bool accept=true;
    uint32_t now=millis();
    if (game) {
        uint64_t proof=0;
        memcpy(&proof,packet+32,8);
        int kind=packet[20], duration=packet[21], mm=packet[22]+256*packet[23];
        uint32_t id=0;
        memcpy(&id,packet+24,4);
        bool fresh=challenge && proof==challenge && now-issued<=(((kind>=4 && kind<=8) || kind==10)?65u:1250u);
        if (kind==0) {
            // Bootstrap or re-sync a lost reply. This never energizes or feeds a motor.
            rotate(now);
        } else if (!fresh) {
            accept=false;
            if (!challenge || now-issued>65) rotate(now);
        } else {
            rotate(now);
            accept=motion.receive(kind,duration,mm,id,now);
            if (accept && motion.active()) motor.feed();
        }
    }
    uint8_t reply[224];
    memcpy(reply,packet,header);
    reply[1]=game?'V':'R';
    int room=int(sizeof reply)-int(header)-32;
    int bytes=snprintf((char*)reply+header,room,
        "8.2G,%08lx,%lu,%lu,%lu,%lu,%lu,400,%d,%d,%d,%s,%d,%d,%s,%s,BENCH,%lld",
        (unsigned long)boot,(unsigned long)now,(unsigned long)diagnostics.sequence,
        (unsigned long)(now-diagnostics.sent),(unsigned long)diagnostics.good,(unsigned long)diagnostics.bad,
        diagnostics.ack,diagnostics.status,diagnostics.raw,diagnostics.raw>=0?"MAG_OK":"FAULT",
        WiFi.RSSI(),motor.duty,motor.good()?motion.mode():"FAULT",game?motion.percent():motion.diagnostic(),(long long)motion.count());
    if (bytes<0 || bytes>=room) return;
    if (game) {
        int extra=snprintf((char*)reply+header+bytes,room-bytes,",%llu,%s",
                           (unsigned long long)challenge,accept?"OK":"DROP");
        if (extra<0 || extra>=room-bytes) return;
        bytes+=extra;
    }
    if (!mac(key,32,reply,header+bytes,reply+header+bytes)) return;
    if (udp.beginPacket(peer,port)) {
        udp.write(reply,header+bytes+32);
        udp.endPacket();
    }
}
}
