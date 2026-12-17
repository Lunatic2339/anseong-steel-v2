#pragma once
#include <WiFiUdp.h>
#include <mbedtls/md.h>

// 게임과 주고받는 서명된 UDP(3234). 묶음 형식은 8.2G와 같고 판 이름만 9.0P다.
// NS1: 상태만 읽기. NG1: 게임의 보정·손 거리·맞은 사건.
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
        // 손 거리·맞은 사건은 0.2초 안의 것까지 받는다(와이파이가 잠깐 밀려도 버리지 않는다).
        const uint32_t window=((kind>=4 && kind<=8) || kind==10) ? 200u : 1250u;
        bool fresh=challenge && proof==challenge && now-issued<=window;
        // 상태만 묻는 묶음(kind 0)의 둘째 칸: 0xB1이면 엔코더를 못 읽는 팔을 스텝 수로 돌려도 된다,
        // 0xB2면 감는 방향도 반대로. 예전 게임은 늘 0을 보내니, 그 게임에서는 엔코더를 못 읽는 팔이 가만히 있는다.
        if (kind==0) { rotate(now); motion.permit(duration==0xB1 || duration==0xB2,duration==0xB2,now); }
        else if (!fresh) {
            accept=false;
            if (!challenge || now-issued>window) rotate(now);
        } else {
            rotate(now);
            accept=motion.receive(kind,duration,mm,id,now);
        }
    }
    char note[24];
    motion.note(note,sizeof note);
    uint8_t reply[224];
    memcpy(reply,packet,header);
    reply[1]=game?'V':'R';
    int room=int(sizeof reply)-int(header)-32;
    // 숫자들이 길어져 자리가 모자라면 상태 한 칸을 줄여서라도 답한다(답이 없으면 게임이 보드를 놓친다).
    int bytes=0;
    for (int pass=0;pass<2;++pass) {
        bytes=snprintf((char*)reply+header,room,
            "9.0P,%08lx,%lu,%lu,%lu,%lu,%lu,400,%d,%d,%d,%s,%d,%d,%s,%s,BENCH,%lld",
            (unsigned long)boot,(unsigned long)now,(unsigned long)diagnostics.sequence,
            (unsigned long)(now-diagnostics.sent),(unsigned long)diagnostics.good,(unsigned long)diagnostics.bad,
            diagnostics.ack,diagnostics.status,diagnostics.raw,diagnostics.raw>=0?"MAG_OK":"FAULT",
            WiFi.RSSI(),motor.duty,motion.mode(),pass?"-":note,(long long)motion.count());
        if (bytes>0 && bytes<room-28) break;
    }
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
