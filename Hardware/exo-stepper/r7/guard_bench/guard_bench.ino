#include <Arduino.h>
#include <Wire.h>
#include <esp_random.h>
#include "Guard.h"

// Revised R7 bench. Both boards use L298N + 17HS3430. No STEP/DIR or wireless commands.
#if defined(R7_CHECK_RIGHT)
#ifndef R7_CHECK_STATION
#error "Right requires the R7 L298N station profile"
#endif
constexpr auto benchProfile=guardbench::Guard::RightStation;
constexpr char benchHand='R';
#else
constexpr auto benchProfile=guardbench::Guard::Station;
constexpr char benchHand='L';
#endif
struct BenchPort : guardbench::IO {
    const int pins[4]={25,26,27,14};
    int phase=0;
    uint8_t duty=0;
    bool ready=false;
    bool driveReady() const override { return ready; }
    void begin() {
        pinMode(32,OUTPUT); pinMode(33,OUTPUT);
        drive(0);
#if defined(R8_LOCKED)
        for(int pin : pins) { pinMode(pin,OUTPUT); digitalWrite(pin,LOW); }
        return;
#endif
        for (int pin : pins) {
            if (!ledcAttach(pin,20000,8)) return;
            ledcWrite(pin,0);
        }
        ready=true;
    }
    void apply() {
        const uint8_t pattern[8]={5,4,6,2,10,8,9,1};
        for (int i=0;i<4;++i) ledcWrite(pins[i],pattern[phase]&(1<<i) ? duty : 0);
    }
    void drive(uint8_t pwm) override {
#if defined(R8_LOCKED)
        // Hardware output lock, independent of all preview states.
        duty=0;
        digitalWrite(32,LOW); digitalWrite(33,LOW);
        return;
#else
        duty=pwm;
        if (!duty || !ready) {
            digitalWrite(32,LOW); digitalWrite(33,LOW);
            if (ready) for (int pin : pins) ledcWrite(pin,0);
            return;
        }
        apply();
        digitalWrite(32,HIGH); digitalWrite(33,HIGH);
#endif
    }
    void step(int dir) override {
        phase=(phase+dir+8)%8;
        apply();
    }
    void send(const char *s) override {
        if (Serial.availableForWrite()>(int)strlen(s)+2) Serial.println(s);
    }
    int readAngle() {
        if (!ready) return -1;
        Wire.beginTransmission(0x36);
        Wire.write(0x0B);
        if (Wire.endTransmission(false) || Wire.requestFrom((uint8_t)0x36,(size_t)3)!=3) return -1;
        int status=Wire.read(), hi=Wire.read(), lo=Wire.read();
        return (status&0x38)==0x20 ? ((hi&15)<<8)|lo : -1;
    }
} motor;

#if defined(R7_CHECK_STATION)
// Auxiliary I2C reads and speed changes happen only with both bridges off.
struct Diagnostics {
    uint32_t sequence=0, sent=0, goodSince=0;
    bool bus=false, clockOk=false, stable=false;
    int khz=0, status=-1, raw=-1, ack=-1, dataHigh=0, clockHigh=0;
    const char *reason="BUS_INIT";
    bool read(uint8_t reg,uint8_t *bytes) {
        Wire.beginTransmission(0x36);
        Wire.write(reg);
        if (Wire.endTransmission(false) || Wire.requestFrom((uint8_t)0x36,(size_t)3)!=3) return false;
        for (int i=0;i<3;++i) {
            int n=Wire.read();
            if (n<0) return false;
            bytes[i]=(uint8_t)n;
        }
        return true;
    }
    void measure(bool active,bool report) {
        const int want=active || (sequence/20)%2 ? 400 : 100;
        if (bus && (want!=khz || !clockOk)) {
            khz=want;
            clockOk=Wire.setClock(khz*1000);
        }
        raw=status=ack=-1;
        reason="BUS_INIT";
        if (!clockOk) return;
        dataHigh=digitalRead(21); clockHigh=digitalRead(22);
        if (!active && report) {
            Wire.beginTransmission(0x36);
            ack=Wire.endTransmission(true);
            if (ack) {
                reason=ack==2 ? "NO_ACK" : ack==5 ? "TIMEOUT" : "BUS_ERROR";
                return;
            }
        }
        uint8_t bytes[3];
        if (!read(0x0B,bytes)) { reason="READ_ERROR"; return; }
        ack=0;
        status=bytes[0];
        raw=((bytes[1]&15)<<8)|bytes[2];
        reason=(status&0x18)==0x18 ? "STATUS_INVALID" :
            status&0x10 ? "FIELD_WEAK" : status&0x08 ? "FIELD_STRONG" :
            status&0x20 ? "MAG_OK" : "NO_MAGNET";
    }
    int usable(uint32_t now) {
        if (status<0 || (status&0x38)!=0x20 || !motor.ready) { stable=false; return -1; }
        if (!stable) { stable=true; goodSince=now; }
        return now-goodSince>=500 ? raw : -1;
    }
    void publish(bool active) {
        uint8_t bytes[3];
        int agc=-1, mag=-1;
        if (!active && status>=0 && read(0x1A,bytes)) {
            agc=bytes[0]; mag=((bytes[1]&15)<<8)|bytes[2];
        }
        char row[96];
        snprintf(row,sizeof row,"ASGT,%c,%lu,%d,%d,%d,%d,%d,%d,%d,%d,%s,%d",
            benchHand,(unsigned long)sequence++,khz,dataHigh,clockHigh,ack,status,raw,agc,mag,reason,motor.ready?1:0);
        motor.send(row);
        sent=millis();
    }
} diagnostics;
#endif

guardbench::Guard *controller;
#if defined(R7_STATION_OTA)
#if !defined(R7_CHECK_STATION)
#error "OTA maintenance uses only the L298N USB station"
#endif
#include "StationOta.h"
#endif
void setup() {
    motor.begin();
#if defined(R7_CHECK_STATION)
    Serial.setTxBufferSize(512);
#endif
    Serial.begin(115200);
    bool bus=Wire.begin(21,22,400000);
    if (!bus) motor.ready=false;
    Wire.setTimeOut(5);
#if (defined(R7_UNLOADED_QUARTER) + defined(R7_GUARDED_FIXTURE_80) + defined(R7_CHECK_STATION)) > 1
#error "Select a single bench profile"
#elif defined(R7_CHECK_STATION)
    diagnostics.bus=bus;
    static guardbench::Guard unit(motor,esp_random(),benchProfile);
#elif defined(R7_UNLOADED_QUARTER)
    static guardbench::Guard unit(motor,esp_random(),guardbench::Guard::Quarter);
#elif defined(R7_GUARDED_FIXTURE_80)
    static guardbench::Guard unit(motor,esp_random(),true);
#else
    static guardbench::Guard unit(motor,esp_random());
#endif
    controller=&unit;
#if defined(R7_STATION_OTA)
    stationota::begin();
#endif
}
void loop() {
#if defined(R7_STATION_OTA)
    if (stationota::locked) {
        motor.drive(0);
        delay(10);
        return;
    }
#endif
    static uint32_t last=0;
    if (millis()-last>=3) {
#if defined(R7_CHECK_STATION)
        bool report=millis()-diagnostics.sent>=100;
        diagnostics.measure(controller->active(),report);
        last=millis();
#if defined(R8_LOCKED)
        sensorstatus::model.observe(last,diagnostics.raw,diagnostics.ack==0 &&
            diagnostics.status>=0 && (diagnostics.status&0x38)==0x20);
#else
        controller->sample(diagnostics.usable(last),last);
#endif
        if (report) {
            diagnostics.publish(controller->active());
#if defined(R7_SENSOR_STATUS)
            sensorstatus::sample();
#endif
        }
#else
        int value=motor.readAngle();
        last=millis();
        controller->sample(value,last);
#endif
    }
    for (int i=0;i<64 && Serial.available();++i) {
        char c=Serial.read();
#if defined(R7_STATION_OTA)
        if (stationota::consume(c)) continue;
#endif
#if !defined(R8_LOCKED)
        controller->receive(c,millis());
#endif
    }
    controller->tick(millis());
#if defined(R7_STATION_OTA)
    if (!controller->active()) stationota::idle();
#endif
    delay(1);
}
