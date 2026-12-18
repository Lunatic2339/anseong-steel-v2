#include <Arduino.h>
#include <Wire.h>
#include <WiFi.h>
#include <Preferences.h>
#include <esp_random.h>
#include <esp_system.h>
#include <esp_sleep.h>
#include <esp_phy_init.h>
#include <driver/gpio.h>
#include "Motion.h"
#include "Drive.h"
// 착용판 9.0P. 빌드는 Build.ps1이 손(왼쪽·오른쪽)을 정해 앞에 붙인다.
#ifdef R7_CHECK_RIGHT
constexpr char benchHand='R';
#else
constexpr char benchHand='L';
#endif
play::Motion<Drive> motion(motor,benchHand);
RTC_NOINIT_ATTR uint32_t wifiRestart;   // 위 16비트 표시 + 와이파이에 못 붙어 연달아 스스로 다시 켠 횟수(다시 켜져도 남는다)
static uint32_t wifiFails() { return (wifiRestart>>16)==0x5749u ? (wifiRestart&0xFFFFu) : 0; }
auto* controller=&motion;
struct Sensor {
    bool bus=false;
    uint32_t sequence=0,sent=0,good=0,bad=0;
    int raw=-1,status=-1,ack=-1;
    void read() {
        raw=status=ack=-1;
        if (!bus) return;
        Wire.beginTransmission(0x36);
        Wire.write(0x0B);
        ack=Wire.endTransmission(false);
        if (ack || Wire.requestFrom((uint8_t)0x36,(size_t)3)!=3) return;
        int s=Wire.read(),a=Wire.read(),b=Wire.read();
        if (s<0 || a<0 || b<0) return;
        status=s;
        // 자석이 잡히기만 하면 각도를 쓴다. 세다·약하다 표시는 축이 도는 동안 깜빡일 수 있다.
        if (status&0x20) raw=((a&15)<<8)|b;
    }
} diagnostics;
#include "StationOta.h"

// 와이파이가 끊긴 까닭을 남긴다(스스로 다시 켜져도 남는다). 상태 줄 맨 끝 두 글자:
//  b 공유기 신호(비컨)를 못 들음, n 공유기를 못 찾음, a 인증 시간 초과, f 인증 거부, h 암호 교환 시간 초과,
//  s 연결 유지 시간 초과, t 연결 거부, k 공유기가 끊음(연결 안 된 기기로 취급), d 공유기가 내보냄, l 보드가 스스로 끊음, x 그 밖
RTC_NOINIT_ATTR uint32_t linkLog;       // 위 16비트 표시 + 붙어 있다가 끊긴 까닭 + 가장 최근에 못 붙은 까닭
static volatile bool linked=false;
// 전원을 뺐다 꽂아도 남는 기록(플래시): 켜진 횟수와, 와이파이에 못 붙어 스스로 다시 켠 마지막 일.
// 전원이 새로 들어왔을 때 바로 앞의 켜짐이 그렇게 끝났으면 상태 줄의 켜진 까닭이 소문자 p가 되고,
// 뒤의 글자들이 그때의 끊긴 까닭과 다시 켠 횟수다. 대문자 P에 --0이면 그동안 펌웨어가 돌지 않았다는 뜻이다
// (전원이 꺼져 있었거나 보드가 멈춰 있었다).
struct Kept { uint32_t boots=0,failedAt=0,log=0; uint16_t fails=0; };
static Kept kept;
static bool recalled=false;
static void keep() {
    Preferences p;
    if (p.begin("log1",false)) { p.putBytes("k",&kept,sizeof kept); p.end(); }
}
static char linkWhy(uint8_t r) {
    switch (r) {
        case 0: return '-';
        case 200: return 'b';
        case 201: return 'n';
        case 2: return 'a';
        case 202: return 'f';
        case 15: case 204: return 'h';
        case 4: return 's';
        case 203: case 5: return 't';
        case 6: case 7: return 'k';
        case 1: case 3: return 'd';
        case 8: return 'l';
        default: return 'x';
    }
}
static void onLink(arduino_event_id_t event,arduino_event_info_t info) {
    if (event==ARDUINO_EVENT_WIFI_STA_GOT_IP) linked=true;
    else if (event==ARDUINO_EVENT_WIFI_STA_DISCONNECTED) {
        const uint32_t r=info.wifi_sta_disconnected.reason&255u;
        const bool was=linked;
        linked=false;
        // 붙지 못한 채 보드가 스스로 그만둔 것(다시 켜기 직전)은 적지 않는다: 못 붙은 진짜 까닭을 덮어쓴다.
        if (r==8 && !was) return;
        uint32_t v=(linkLog>>16)==0x574Cu ? linkLog : 0x574C0000u;
        if (was) v=(v&0xFFFF00FFu)|(r<<8);
        linkLog=(v&0xFFFFFF00u)|r;
    }
}

void setup() {
    // 깊이 재웠다 깨운 뒤라면 모터 켜는 핀을 잡아 둔 것을 푼다.
    gpio_hold_dis(GPIO_NUM_32); gpio_hold_dis(GPIO_NUM_33); gpio_deep_sleep_hold_dis();
    motor.begin();
    Serial.begin(115200);
    {
        const esp_reset_reason_t why=esp_reset_reason();
        motion.boot=why==ESP_RST_POWERON ? 'P' : why==ESP_RST_BROWNOUT ? 'B' : why==ESP_RST_PANIC ? 'C' :
            (why==ESP_RST_INT_WDT || why==ESP_RST_TASK_WDT || why==ESP_RST_WDT) ? 'W' :
            why==ESP_RST_DEEPSLEEP ? 'D' : why==ESP_RST_SW ? (wifiFails() ? 'N' : 'S') : '?';
        if (why!=ESP_RST_SW && why!=ESP_RST_DEEPSLEEP) wifiRestart=0;
        motion.fails=wifiFails()>9 ? 9 : int(wifiFails());
    }
    {
        // 감는 방향: 오른쪽은 왼쪽과 거울로 달려 있어 반대로 돌려야 감긴다(12-17 실물에서 확인).
        // 엔코더 없이 도는 팔은 감는 방향을 스스로 못 찾는다: 이 방향이 틀리면 게임이 반대로 돌리라고 알려 준다(Motion.h의 permit).
        motor.setReversed(benchHand=='R');
    }
    diagnostics.bus=Wire.begin(21,22,400000);
    Wire.setTimeOut(5);
    if ((linkLog>>16)!=0x574Cu) linkLog=0x574C0000u;
    {
        Preferences p;
        if (p.begin("log1",true)) {
            if (p.getBytesLength("k")==sizeof kept) p.getBytes("k",&kept,sizeof kept);
            p.end();
        }
        ++kept.boots;
        if (esp_reset_reason()==ESP_RST_POWERON && kept.failedAt && kept.failedAt+1==kept.boots &&
            (kept.log>>16)==0x574Cu) {
            recalled=true;
            motion.boot='p';
            motion.drop=linkWhy((kept.log>>8)&255u);
            motion.stuck=linkWhy(kept.log&255u);
            motion.fails=kept.fails>9 ? 9 : int(kept.fails);
        }
        keep();
    }
    WiFi.onEvent(onLink);
    stationota::begin();
    // 송신 세기를 조금 낮춘다: 신호는 충분히 세고(-30~-50dBm), 세게 쏠 때의 전류 튐이 보드 전원을 흔들 수 있다.
    WiFi.setTxPower(WIFI_POWER_13dBm);
}
void loop() {
    if (stationota::locked) { motor.off(); delay(10); return; }
    // 와이파이가 12초 넘게 안 붙으면 보드를 다시 켠다: 끊긴 채 전원을 다시 넣을 때까지 못 돌아온 일이 있었다.
    static uint32_t online=0;
    if (WiFi.status()==WL_CONNECTED && uint32_t(WiFi.localIP())) { online=millis(); wifiRestart=0; }
    else if (stationota::configured && !motion.active() && millis()-online>12000) {
        motor.off();
        const uint32_t n=wifiFails()+1;
        wifiRestart=0x57490000u|(n>0xFFFFu ? 0xFFFFu : n);
        kept.failedAt=kept.boots; kept.log=linkLog; kept.fails=uint16_t(n>0xFFFFu ? 0xFFFFu : n);
        keep();
        delay(50);
        if (n>=2) {
            // 다시 켜도 못 붙는다(전원을 뺐다 꽂아야 돌아온 일이 있었다): 무선 보정값을 지우고,
            // 모터 켜는 핀을 꺼 둔 채 깊이 재웠다 깨운다. 전원을 뺐다 꽂은 것에 가장 가깝다.
            esp_phy_erase_cal_data_in_nvs();
            gpio_set_level(GPIO_NUM_32,0); gpio_set_level(GPIO_NUM_33,0);
            gpio_hold_en(GPIO_NUM_32); gpio_hold_en(GPIO_NUM_33); gpio_deep_sleep_hold_en();
            esp_sleep_enable_timer_wakeup(1500000ULL);
            esp_deep_sleep_start();
        }
        ESP.restart();
    }
    if (!diagnostics.sequence || millis()-diagnostics.sent>=3) {
        // 오래 못 읽는 엔코더는 가끔만 읽어 본다(Motion.h의 probe: 읽을 때마다 5ms씩 서서 스텝이 밀린다).
        // 읽지 않은 차례는 못 읽은 것으로 넘긴다.
        if (motion.probe(millis())) diagnostics.read();
        else diagnostics.raw=diagnostics.status=-1;
        diagnostics.sent=millis();
        ++diagnostics.sequence;
        if (diagnostics.raw<0) ++diagnostics.bad; else ++diagnostics.good;
        motion.sample(diagnostics.raw,diagnostics.sent);
        // 엔코더 없이 도는 중이면 스텝 수로 셈한 각도를 알린다. 상태 값 0xA0(자석 잡힘 + 맨 위 비트)이 그 표시다.
        // 못 읽은 횟수는 위에서 그대로 셌다.
        if (motion.ghosting()) { diagnostics.raw=int(motion.count()&4095); diagnostics.status=0xA0; diagnostics.ack=0; }
        if (!recalled) {
            motion.drop=linkWhy((linkLog>>8)&255u);
            motion.stuck=linkWhy(linkLog&255u);
        }
    }
    if (motion.live()) {
        if (WiFi.status()!=WL_CONNECTED || !uint32_t(WiFi.localIP())) motion.disconnect(millis());
        else sensorstatus::poll();
    } else {
        stationota::idle();
    }
    motion.pulse(micros(),millis());
    static uint32_t yielded=0;
    if (!motion.active() || millis()-yielded>=20) { yielded=millis(); delay(1); }
    else delayMicroseconds(40);
}
