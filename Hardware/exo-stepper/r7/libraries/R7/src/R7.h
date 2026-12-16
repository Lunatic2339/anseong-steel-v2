#pragma once
#include <Arduino.h>
#include <ArduinoOTA.h>
#include <WiFi.h>
#include <Wire.h>
#include <lwip/sockets.h>
#include <driver/gpio.h>
#include "Local.h" // Build.ps1 creates the ignored, per-installation keys
#include "Controller.h"

#ifndef R7_LEFT_ONLY
#define R7_LEFT_ONLY 0
#endif
namespace r7 {
static_assert(!(R7_RIGHT && R7_LEFT_ONLY), "standalone demo uses the left driver only");
constexpr bool accessPoint = R7_RIGHT || R7_LEFT_ONLY;
static_assert(R7_WIND >= -1 && R7_WIND <= 1, "invalid direction");
constexpr int SDA_PIN = 21, SCL_PIN = 22;
constexpr int ENA = 32, ENB = 33, INPUTS[] = {25, 26, 27, 14};
constexpr int STEP_PIN = 18, DIR_PIN = 19, ENABLE_PIN = 23;
constexpr int PORT = 3333;
constexpr const char *hostName = R7_LEFT_ONLY ? "n17-left-demo" : R7_RIGHT ? "n17-right" : "n17-left";
WiFiServer listener(PORT);
WiFiClient peer;
bool online = false, connected = false, broken = false, otaBusy = false;
uint32_t lastRx = 0, lastReport = 0, lastRead = 0, lastNet = 0;
int sensorError = 1, rawAngle = 0;

// Load the GPIO output latch before enabling the output. External default-off bias is still required at reset.
void initPin(int pin, bool high) {
    gpio_set_level((gpio_num_t)pin, high);
    pinMode(pin, OUTPUT); // register as GPIO with Arduino-ESP32 3.x before digitalWrite()
    digitalWrite(pin, high ? HIGH : LOW);
}

struct Hardware : Port {
    int phase = 0, pwm = 0;
    bool ready = false;
    void begin() {
#if R7_RIGHT
        initPin(ENABLE_PIN, true);
        initPin(STEP_PIN, false);
        initPin(DIR_PIN, false);
#else
        initPin(ENA, false); initPin(ENB, false);
        for (int pin : INPUTS) {
            if (!ledcAttach(pin, 20000, 8)) return;
            ledcWrite(pin, 0);
        }
#endif
        ready = true;
    }
    void drive(int pct) override {
#if R7_RIGHT
        digitalWrite(ENABLE_PIN, ready && R7_WIND && pct > 0 ? LOW : HIGH);
#else
        bool on = ready && R7_WIND && pct != 0;
        if (!on) { digitalWrite(ENA, LOW); digitalWrite(ENB, LOW); }
        pwm = pct > 0 ? pct * 255 / 100 : 0;
        if (ready) writePhase();
        if (on) { digitalWrite(ENA, HIGH); digitalWrite(ENB, HIGH); }
#endif
    }
    void writePhase() {
#if !R7_RIGHT
        // bit 0 = IN1. With all IN low and EN high the bridge brakes passively.
        constexpr uint8_t sequence[8] = {5,4,6,2,10,8,9,1};
        for (int i = 0; i < 4; i++) ledcWrite(INPUTS[i], sequence[phase] & (1 << i) ? pwm : 0);
#endif
    }
    void step(int direction) override {
        if (!ready || !R7_WIND) return;
#if R7_RIGHT
        digitalWrite(DIR_PIN, direction * R7_WIND > 0 ? HIGH : LOW);
        delayMicroseconds(2);
        digitalWrite(STEP_PIN, HIGH); delayMicroseconds(2);
        digitalWrite(STEP_PIN, LOW); delayMicroseconds(2);
#else
        phase = (phase + direction * R7_WIND + 8) % 8;
        writePhase();
#endif
    }
    void align(int steps) override {
#if R7_RIGHT
        // EN high disables the power outputs but the translator still accepts STEP.
        digitalWrite(ENABLE_PIN, HIGH);
        for (int i = 0; i < abs(steps % 32); i++) step(steps < 0 ? -1 : 1);
#else
        phase = (phase + (steps % 8) * R7_WIND + 8) % 8;
#endif
    }
    void line(const char *msg) override {
        if (Serial.availableForWrite() > (int)strlen(msg) + 2) Serial.println(msg);
        if (!connected || broken) return;
        char buf[96];
        int n = snprintf(buf, sizeof buf, "%s\n", msg);
        // Never wait for a slow PC with a coil energized. A partial line closes the session.
        if (n <= 0 || n >= (int)sizeof buf || send(peer.fd(), buf, n, MSG_DONTWAIT) != n) broken = true;
    }
} hardware;
Controller controller(hardware, R7_RIGHT, R7_WIND != 0);

void sampleEncoder() {
    // AS5600 STATUS and 12-bit RAW ANGLE. Do not write OTP or depend on stored angle settings.
    constexpr uint8_t addr = 0x36;
    Wire.beginTransmission(addr); Wire.write(0x0B);
    if (!hardware.ready || Wire.endTransmission(false) || Wire.requestFrom(addr, (size_t)3) != 3) {
        sensorError = 1;
    } else {
        sensorError = (Wire.read() & 0x38) == 0x20 ? 0 : 2;
        int hi = Wire.read();
        rawAngle = ((hi & 15) << 8) | Wire.read();
    }
    controller.sample(rawAngle, sensorError, millis());
}
void closeSession() {
    connected = false;
    controller.disconnect(); hardware.drive(0);
    peer.stop(); broken = false;
}
void startNetwork() {
    WiFi.setHostname(hostName);
    const IPAddress base(192,168,R7_LEFT_ONLY ? 7 : 4,1);
    const IPAddress netmask(255,255,255,0);
#if R7_RIGHT || R7_LEFT_ONLY
    WiFi.mode(WIFI_AP);
    if (!WiFi.softAPConfig(base, base, netmask) ||
        !WiFi.softAP(R7_LEFT_ONLY ? "N17-LEFT" : R7_SSID, R7_WIFI, 1, false, R7_LEFT_ONLY ? 1 : 2)) {
        WiFi.mode(WIFI_OFF);
        return;
    }
#else
    WiFi.mode(WIFI_STA);
    WiFi.config(IPAddress(192,168,4,200), base, netmask);
    WiFi.setAutoReconnect(true);
    WiFi.begin(R7_SSID, R7_WIFI);
#endif
    WiFi.setSleep(false);
    ArduinoOTA.setHostname(hostName);
    ArduinoOTA.setPassword(R7_OTA);
    ArduinoOTA.onStart([]() { otaBusy = true; closeSession(); });
    ArduinoOTA.onError([](ota_error_t) { closeSession(); otaBusy = false; });
}
void serviceNetwork(uint32_t now) {
    bool up = accessPoint ? WiFi.softAPIP()[0] != 0 : WiFi.status() == WL_CONNECTED;
    if (!up) {
        if (online) { closeSession(); listener.end(); ArduinoOTA.end(); online = false; }
        // The left unit can boot before the right access point.
        static uint32_t retry = 0;
        if (!accessPoint && now - retry > 5000) { retry = now; WiFi.reconnect(); }
        return;
    }
    if (!online) {
        listener.begin(); listener.setNoDelay(true);
        ArduinoOTA.begin(); online = true;
    }
    if (!connected) {
        // Flash writes and discovery must not block the control loop during a game.
        ArduinoOTA.handle();
        if (otaBusy) return;
        peer = listener.accept();
        if (peer) {
            controller.disconnect(); connected = true; lastRx = now;
            hardware.line(R7_RIGHT ? "I,R" : "I,L");
            controller.status();
        }
        return;
    }
    if (now - lastRx >= 350 || broken) { closeSession(); return; }
    char packet[128];
    int n = recv(peer.fd(), packet, sizeof packet, MSG_DONTWAIT);
    if (n == 0 || (n < 0 && errno != EAGAIN && errno != EWOULDBLOCK)) { closeSession(); return; }
    if (n > 0) {
        lastRx = now;
        for (int i = 0; i < n && !broken; i++) controller.receive(packet[i], millis());
    }
    if (broken) closeSession();
}
void run() {
    uint32_t us = micros();
    if (us - lastRead >= 1500) { lastRead = us; sampleEncoder(); }
    if (us - lastNet >= 2000) { lastNet = us; serviceNetwork(millis()); }
    controller.tick(millis(), micros());
    uint32_t now = millis();
    if (now - lastReport >= 100) { lastReport = now; controller.status(); }
    if (broken) closeSession();
    if (!connected) delay(1);
}
} // namespace r7

void setup() {
    r7::hardware.begin();
    Serial.begin(115200);
    Wire.begin(r7::SDA_PIN, r7::SCL_PIN, 400000);
    Wire.setTimeOut(5);
    r7::startNetwork();
}
void loop() { r7::run(); }
