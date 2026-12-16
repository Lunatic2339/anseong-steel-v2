#include <Arduino.h>
#include <Wire.h>
#include <esp_random.h>
#include "Motion.h"
#include "Drive.h"
#if !defined(R8_GAME) || !defined(R7_SENSOR_STATUS) || defined(R8_LOCKED)
#error Select the dedicated game profile
#endif
#ifdef R7_CHECK_RIGHT
constexpr char benchHand='R';
#else
constexpr char benchHand='L';
#endif
game8::Motion<Drive> motion(motor,benchHand);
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
        if ((status&0x38)==0x20) raw=((a&15)<<8)|b;
    }
} diagnostics;
#include "StationOta.h"

void setup() {
    motor.begin();
    Serial.begin(115200);
    diagnostics.bus=Wire.begin(21,22,400000);
    Wire.setTimeOut(5);
    stationota::begin();
}
void loop() {
    if (stationota::locked) { motor.off(); delay(10); return; }
    if (!diagnostics.sequence || millis()-diagnostics.sent>=3) {
        diagnostics.read();
        diagnostics.sent=millis();
        ++diagnostics.sequence;
        if (diagnostics.raw<0) ++diagnostics.bad; else ++diagnostics.good;
        motion.sample(diagnostics.raw,diagnostics.sent);
    }
    // Do not run the OTA handler during active game tracking. Wi-Fi loss
    // invalidates the calibration. No USB motor or configuration command.
    if (motion.live()) {
        if (WiFi.status()!=WL_CONNECTED || !uint32_t(WiFi.localIP())) motion.disconnect(millis());
        else sensorstatus::poll();
    } else stationota::idle();
    motion.pulse(micros(),millis());
    static uint32_t yielded=0;
    if (!motion.active() || millis()-yielded>=20) { yielded=millis(); delay(1); }
    else delayMicroseconds(40);
}
