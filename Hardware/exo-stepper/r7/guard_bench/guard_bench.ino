#include <Arduino.h>
#include <Wire.h>
#include <esp_random.h>
#include "Guard.h"

// R7 left ESP32 only. No OTA, Wi-Fi, free-running motor command or manual jog.
struct LeftPort : guardbench::IO {
    const int pins[4]={25,26,27,14};
    int phase=0;
    uint8_t duty=0;
    bool ready=false;
    void begin() {
        pinMode(32,OUTPUT); pinMode(33,OUTPUT);
        drive(0);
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
        duty=pwm;
        if (!duty || !ready) {
            digitalWrite(32,LOW); digitalWrite(33,LOW);
            if (ready) for (int pin : pins) ledcWrite(pin,0);
            return;
        }
        apply();
        digitalWrite(32,HIGH); digitalWrite(33,HIGH);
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

guardbench::Guard *controller;
void setup() {
    motor.begin();
    Serial.begin(115200);
    if (!Wire.begin(21,22,400000)) motor.ready=false;
    Wire.setTimeOut(5);
#if defined(R7_UNLOADED_QUARTER) && defined(R7_GUARDED_FIXTURE_80)
#error "Select a single bench profile"
#elif defined(R7_UNLOADED_QUARTER)
    static guardbench::Guard unit(motor,esp_random(),guardbench::Guard::Quarter);
#elif defined(R7_GUARDED_FIXTURE_80)
    static guardbench::Guard unit(motor,esp_random(),true);
#else
    static guardbench::Guard unit(motor,esp_random());
#endif
    controller=&unit;
}
void loop() {
    static uint32_t last=0;
    if (millis()-last>=3) {
        int value=motor.readAngle();
        last=millis();
        controller->sample(value,last);
    }
    for (int i=0;i<64 && Serial.available();++i) controller->receive(Serial.read(),millis());
    controller->tick(millis());
    delay(1);
}
