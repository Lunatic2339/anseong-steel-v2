#include <Arduino.h>
#include <Wire.h>
#include <Preferences.h>
#include <esp_random.h>
#include "Motion.h"
#include "Drive.h"
// 착용판 9.0P. 빌드는 Build.ps1이 손(왼쪽·오른쪽)을 정해 앞에 붙인다.
#ifdef R7_CHECK_RIGHT
constexpr char benchHand='R';
#else
constexpr char benchHand='L';
#endif
play::Motion<Drive> motion(motor,benchHand);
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

void setup() {
    motor.begin();
    Serial.begin(115200);
    {
        // 감는 방향: 오른쪽은 왼쪽과 거울로 달려 있어 반대로 돌려야 감긴다(12-17 실물에서 확인).
        motor.setReversed(benchHand=='R');
    }
    diagnostics.bus=Wire.begin(21,22,400000);
    Wire.setTimeOut(5);
    stationota::begin();
}
void loop() {
    if (stationota::locked) { motor.off(); delay(10); return; }
    // 와이파이가 20초 넘게 안 붙으면 보드를 다시 켠다: 끊긴 채 전원을 다시 넣을 때까지 못 돌아온 일이 있었다.
    static uint32_t online=0;
    if (WiFi.status()==WL_CONNECTED && uint32_t(WiFi.localIP())) online=millis();
    else if (stationota::configured && !motion.active() && millis()-online>20000) {
        motor.off();
        delay(50);
        ESP.restart();
    }
    if (!diagnostics.sequence || millis()-diagnostics.sent>=3) {
        diagnostics.read();
        diagnostics.sent=millis();
        ++diagnostics.sequence;
        if (diagnostics.raw<0) ++diagnostics.bad; else ++diagnostics.good;
        motion.sample(diagnostics.raw,diagnostics.sent);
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
