#pragma once
#include <WiFiUdp.h>
#include <mbedtls/md.h>
#if defined(R8_LOCKED)
#include "Contact.h"
#endif

// USB diagnostics, sampled independently of the network. No command forwarding.
// An idle station answers only authenticated, fixed-length status requests.
namespace sensorstatus {
#if defined(R8_LOCKED)
static atlas::Model model(benchHand);
#endif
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
#if defined(R8_LOCKED)
    if(now-lastPacket<2) return;
#else
    if(now-lastPacket<50) return;
#endif
    int n=udp.parsePacket();
    if(!n) return;
    lastPacket=now;
    const IPAddress peer=udp.remoteIP();
    const uint16_t remote=udp.remotePort();
    uint8_t packet[64],check[32];
    int header=20;
    const char* version="7.4";
#if defined(R8_LOCKED)
    version="8.0L";
    if(n==64) header=32;
#endif
    bool exact=n==header+32 && udp.read(packet,n)==n;
    udp.clear();
    if(!exact || memcmp(packet,header==20?"NS1":"NA1",3) || packet[3]!=benchHand ||
       !hmac(key,sizeof key,packet,header,check)) return;
    uint8_t mismatch=0;
    for(size_t i=0;i<32;++i) mismatch|=packet[header+i]^check[i];
    if(mismatch || !diagnostics.sequence) return;
#if defined(R8_LOCKED)
    if(header==32 && !model.receive(packet+20,now)) return;
#endif
    // Echo the nonce with a distinct response prefix. No credential, bench
    // ticket or untrusted text is ever transmitted.
    uint8_t msg[224];
    memcpy(msg,packet,header);
    msg[1]=header==20?'R':'T';
    int size=snprintf((char*)msg+header,sizeof msg-header-32,
        "%s,%08lx,%lu,%lu,%lu,%lu,%lu,%d,%d,%d,%d,%s,%d,%d",
        version,(unsigned long)boot,(unsigned long)now,(unsigned long)diagnostics.sequence,
        (unsigned long)(now-diagnostics.sent),(unsigned long)good,(unsigned long)bad,
        diagnostics.khz,diagnostics.ack,diagnostics.status,diagnostics.raw,
        diagnostics.reason,WiFi.RSSI(),motor.duty);
    if(size<0 || size>=int(sizeof msg-header-32)) return;
#if defined(R8_LOCKED)
    int room=int(sizeof msg)-header-size-32;
    int tail=snprintf((char*)msg+header+size,room,",%s,%s,LOCKED,%lld",
        model.state,model.request,(long long)model.measured.count());
    if(tail<0 || tail>=room) return;
    size+=tail;
#endif
    if(!hmac(key,sizeof key,msg,header+size,msg+header+size)) return;
    if(udp.beginPacket(peer,remote)) {
        udp.write(msg,header+32+size);
        udp.endPacket();
    }
}
} // namespace sensorstatus
