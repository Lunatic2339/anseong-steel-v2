#pragma once
#include <WiFiUdp.h>
#include <mbedtls/md.h>

// USB diagnostics, sampled independently of the network. No command forwarding.
// An idle station answers only authenticated, fixed-length status requests.
namespace sensorstatus {
static WiFiUDP udp;
static bool bound=false;
static uint32_t good=0,bad=0,lastPacket=0,boot=0;
static uint8_t key[32];
static constexpr uint16_t port=3234;

static bool hmac(const uint8_t* secret,size_t size,const uint8_t* p,size_t len,uint8_t* mac) {
    const auto* info=mbedtls_md_info_from_type(MBEDTLS_MD_SHA256);
    return info && mbedtls_md_hmac(info,secret,size,p,len,mac)==0;
}
static bool init(const char* digest) {
    boot=esp_random();
    constexpr char context[]="N17.sensor.read.v1";
    return hmac((const uint8_t*)digest,64,(const uint8_t*)context,sizeof context-1,key);
}
static void sample() {
    if(diagnostics.status>=0 && (diagnostics.status&0x38)==0x20) ++good;
    else ++bad;
}
static void end() { udp.stop(); bound=false; }
static void poll() {
    if(!bound) { bound=udp.begin(port)!=0; return; }
    // The request consists of NS1, side byte, 16 random bytes, 32-byte HMAC.
    uint32_t now=millis();
    if(now-lastPacket<50) return;
    int n=udp.parsePacket();
    if(!n) return;
    lastPacket=now;
    const IPAddress peer=udp.remoteIP();
    const uint16_t remote=udp.remotePort();
    uint8_t packet[52],check[32];
    bool exact=n==sizeof packet && udp.read(packet,sizeof packet)==sizeof packet;
    udp.clear();
    if(!exact || memcmp(packet,"NS1",3) || packet[3]!=benchHand ||
       !hmac(key,sizeof key,packet,20,check)) return;
    uint8_t mismatch=0;
    for(size_t i=0;i<32;++i) mismatch|=packet[20+i]^check[i];
    if(mismatch || !diagnostics.sequence) return;
    // Echo the nonce with a distinct response prefix. No credential, bench
    // ticket or untrusted text is ever transmitted.
    uint8_t msg[224];
    memcpy(msg,packet,20);
    msg[1]='R';
    int size=snprintf((char*)msg+20,sizeof msg-52,
        "7.4,%08lx,%lu,%lu,%lu,%lu,%lu,%d,%d,%d,%d,%s,%d,%d",
        (unsigned long)boot,(unsigned long)now,(unsigned long)diagnostics.sequence,
        (unsigned long)(now-diagnostics.sent),(unsigned long)good,(unsigned long)bad,
        diagnostics.khz,diagnostics.ack,diagnostics.status,diagnostics.raw,
        diagnostics.reason,WiFi.RSSI(),motor.duty);
    if(size<0 || size>=int(sizeof msg-52)) return;
    if(!hmac(key,sizeof key,msg,20+size,msg+20+size)) return;
    if(udp.beginPacket(peer,remote)) {
        udp.write(msg,52+size);
        udp.endPacket();
    }
}
} // namespace sensorstatus
