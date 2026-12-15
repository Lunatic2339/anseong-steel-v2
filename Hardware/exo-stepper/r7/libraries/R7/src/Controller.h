#pragma once
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <math.h>

namespace r7 {
// No Arduino dependencies. The bench simulator uses the same parser, timers and motor decisions.
struct Port {
    virtual void drive(int percent) = 0; // 0 off, -1 passive brake if supported
    virtual void step(int direction) = 0;
    virtual void align(int steps) = 0;   // outputs disabled
    virtual void line(const char *message) = 0;
};

class Controller {
    enum Mode { Off, Backoff, Seek, Settle, Fine, Measure, Follow, Free, Wind, End, Grip };
    enum Error { Ok, Encoder, Magnet, Link, Calibration, Heat, Locked, Tracking, Protocol };
    static constexpr float mmPerDeg = 80.0f * 3.14159265f / 360.0f;
    Port &io;
    const bool right, enabled;
    const float pitch;
    Mode mode = Off;
    int output = 0, fault = 0, sensor = Encoder, sign = 0, mask = 0, pose = 0;
    int previous = -1, reach = 0, guard = 0, hand = 0, speed = 0;
    float angle = 0, ext = 0, bent = 0, releasedAt = 0, reference = 0, backStart = 0;
    float travel = 0, travelLimit = 0, rpm = 0, bias = 0;
    bool heartbeat = false, haveHand = false, sync = false, slipping = false, discard = false;
    uint32_t beatAt = 0, handAt = 0, poseAt = 0, since = 0, due = 0, holdMs = 0;
    uint32_t lastSample = 0, lastMove = 0;
    // Charge the full scheduled impact even if cancelled. 200 * 20 ms covers the whole budget.
    struct Pulse { uint32_t at; unsigned ms; };
    Pulse pulses[200] = {};
    unsigned head = 0;
    char input[48] = {};
    unsigned length = 0;

    float wound() const { return sign * angle; }
    bool calibrating() const { return mode >= Backoff && mode <= Measure; }
    bool automatic() const { return mode >= Follow; }
    void power(int value) {
        if (!enabled || (right && value < 0)) value = 0;
        if (right && value > 0) value = 100;
        if (value == output) return;
        if (value <= 0 && output > 0) { releasedAt = wound(); sync = sign != 0; }
        if (value > 0 && output <= 0 && sync) {
            io.align((int)lroundf((wound() - releasedAt) / pitch));
            sync = false;
        }
        io.drive(value);
        output = value;
    }
    void abortRun(int reason) {
        bool pending = calibrating();
        power(0);
        mode = Off; mask = 0; sign = 0; bias = 0;
        heartbeat = haveHand = sync = false;
        fault = reason;
        if (reason) {
            char msg[32];
            if (pending) { snprintf(msg, sizeof msg, "E,CAL,%d,0,%d", pose, reason); io.line(msg); }
            snprintf(msg, sizeof msg, "E,STOP,%d", reason); io.line(msg);
        }
    }
    void protect(uint32_t now) {
        if (mode == Off && !mask) return;
        if (sensor || now - lastSample > 25) abortRun(sensor ? sensor : Encoder);
        else if (!heartbeat || now - beatAt >= 300) abortRun(Link);
        else if (calibrating() && now - poseAt >= 7500) abortRun(Calibration);
        else if (automatic() && now - handAt >= 150) abortRun(Tracking);
    }
    void enter(Mode next, uint32_t now, int duty) {
        power(duty);
        mode = next; since = lastMove = now; reference = wound();
        travel = 0; rpm = 20; due = 0;
    }
    // One physical step per deadline. Never replay a backlog of steps after a slow frame.
    void advance(int direction, float targetRpm, uint32_t us) {
        if (due && (int32_t)(us - due) < 0) return;
        io.step(direction);
        travel += pitch;
        float period = pitch * 1000000.0f / (6.0f * rpm);
        due = us + (uint32_t)ceilf(period);
        rpm = fminf(targetRpm, rpm + period * (targetRpm > 80 ? 0.0015f : 0.0003f));
    }
    // Compare commanded and observed travel in short windows. This estimates slip, not force.
    bool stalled() {
        float moved = wound() - reference;
        if (travel - moved > 1.3f) return true;
        if (travel >= 3.59f) { reference = wound(); travel = 0; }
        return false;
    }
    float seekOrigin = 0, commanded = 0;
    void seek(Mode phase, uint32_t now) {
        enter(phase, now, 60);
        seekOrigin = wound(); commanded = 0;
    }
    void finishPose(uint32_t now) {
        float w = wound();
        char msg[48];
        if (pose == 1) { ext = w; mask = 1; }
        else {
            float range = w - ext;
            float ratio = range * mmPerDeg / (reach - guard);
            if (range < 30 || ratio < 0.6f || ratio > 1.6f) { abortRun(Calibration); return; }
            bent = w; mask = 3;
            snprintf(msg, sizeof msg, "E,MAP,%.3f", ratio); io.line(msg);
        }
        enter(Off, now, 0); // do not hold the wearer between poses
        snprintf(msg, sizeof msg, "E,CAL,%d,1,%.2f", pose, w); io.line(msg);
    }
    void runCalibration(uint32_t now, uint32_t us) {
        switch (mode) {
        case Backoff:
            if (now - since < 80) { backStart = angle; return; }
            if (travel < 21.59f) { advance(-1, 20, us); lastMove = now; return; }
            if (now - lastMove < 50) return;
            {
                float delta = angle - backStart;
                int direction = delta < 0 ? 1 : -1;
                if (fabsf(delta) < 10.8f || fabsf(delta) > 33 || (sign && sign != direction)) {
                    abortRun(Calibration); return;
                }
                sign = direction;
                seek(Seek, now);
            }
            break;
        case Seek:
        case Fine:
            if (fmaxf(commanded, wound() - seekOrigin) > (mode == Fine ? 24 : travelLimit) ||
                (pose == 2 && wound() - ext > travelLimit)) { abortRun(Calibration); return; }
            if (!stalled()) {
                float before = travel;
                advance(1, mode == Fine ? 20 : 80, us);
                commanded += travel - before;
                return;
            }
            // A stalled motor from the outset is not a successful measurement.
            if (wound() - seekOrigin < (mode == Fine ? 2 : 9)) { abortRun(Calibration); return; }
            enter(mode == Fine ? Measure : Settle, now, 60);
            break;
        case Settle:
            if (travel < 8.09f) { advance(-1, 20, us); lastMove = now; }
            else if (now - lastMove >= 25) seek(Fine, now);
            break;
        case Measure:
            if (travel < 0.89f) { advance(-1, 20, us); lastMove = now; }
            else if (now - lastMove >= 50) finishPose(now);
            break;
        default: break;
        }
    }
    void follow(uint32_t now, uint32_t us) {
        const float w = wound();
        const float target = ext + (reach - hand) * (bent - ext) / (reach - guard);
        const float slack = (target - bias - w) * mmPerDeg;
        const bool extending = speed > 120;
        if (mode == Grip) {
            if (!slipping && reference - w > 1.5f) {
                power(-1); slipping = true; io.line("E,SLIP");
            }
            if (now - since < holdMs) return;
            enter(Free, now, -1);
        }
        if (mode == Wind) {
            if (extending) { enter(Free, now, -1); return; }
            if (w + pitch >= bent || stalled() || now - since >= 2500) {
                bias = fmaxf(-120/mmPerDeg, fminf(120/mmPerDeg, bias + 0.3f * (target - w - bias)));
                enter(Follow, now, 60);
                return;
            }
            advance(1, slack > 20 ? 150 : 80, us);
            return;
        }
        if (mode == End) {
            if (speed < -120 || slack > 40 || w > ext + 20) enter(Free, now, -1);
            else {
                // No indefinite holding current, especially with the fixed-current A4988.
                if (now - since >= (right ? 300u : 3000u) || reference - w > 1.5f) power(-1);
                return;
            }
        }
        if (mode == Follow) {
            if (extending || reference - w > 1.0f) enter(Free, now, -1);
            else if (now - since < 100) return;
            else power(0);
        }
        if (mode == Free) {
            power(-1);
            if (fabsf(w - reference) > 0.3f) { reference = w; lastMove = now; }
        }
        if (!extending && w + pitch < bent &&
            (speed < -120 || slack > 40 || (mode == Free && now - lastMove >= 100 && slack > 2))) {
            enter(Wind, now, 60);
        } else if (w <= ext + 20 && speed >= -120 && slack <= 40 && mode != End) {
            enter(End, now, 100);
        }
    }
    void grip(int strength, unsigned duration, uint32_t now) {
        unsigned used = 0;
        for (auto &p : pulses) if (now - p.at < 10000) used += p.ms;
        unsigned room = used >= 4000 ? 0 : 4000 - used;
        if (duration > room) duration = room;
        if (duration < 20) { io.line("E,HEAT"); return; }
        pulses[head] = {now, duration}; head = (head + 1) % 200;
        holdMs = duration; slipping = false;
        enter(Grip, now, (strength * 100 + 254) / 255);
    }
    static bool number(const char *&p, int &n) {
        bool neg = *p == '-';
        if (neg) ++p;
        if (*p < '0' || *p > '9') return false;
        n = 0;
        while (*p >= '0' && *p <= '9') {
            if (n > 9999) return false;
            n = 10 * n + (*p++ - '0');
        }
        if (neg) n = -n;
        return true;
    }
    void command(const char *cmd, uint32_t now) {
        protect(now);
        if (!strcmp(cmd, "X") || !strcmp(cmd, "A,0")) { abortRun(Ok); return; }
        if (!strcmp(cmd, "I")) { io.line(right ? "I,R" : "I,L"); return; }
        if (!strcmp(cmd, "H")) { beatAt = now; heartbeat = true; return; }
        if (!strcmp(cmd, "N")) { if (mode == Grip) enter(Free, now, -1); return; }
        if (!enabled || !heartbeat || now - beatAt >= 300 || sensor || now - lastSample > 25) {
            abortRun(!enabled ? Locked : sensor ? sensor : Link); return;
        }
        if (!strcmp(cmd, "A,1")) {
            if (mode != Off || mask != 3) { abortRun(Calibration); return; }
            haveHand = false; handAt = now;
            enter(Free, now, 0); io.line("E,AUTO,1"); return;
        }
        int a, b;
        const char *p = cmd + 2;
        if (cmd[1] != ',' || !number(p, a) || *p++ != ',' || !number(p, b) || *p) {
            abortRun(Protocol); return;
        }
        if (*cmd == 'C' && mode == Off && (a == 1 || (a == 2 && mask == 1 && reach - b >= 20))
                && b >= 50 && b <= 1500) {
            if (a == 1) { reach = b; mask = 0; bias = 0; sign = 0; sync = false; }
            else guard = b;
            poseAt = now; pose = a; fault = Ok;
            // Bound C1 line take-up and use the measured arm change for C2.
            travelLimit = a == 1 ? 80 : fminf(1080, 24 + 1.6f * (reach - guard) / mmPerDeg);
            backStart = angle; enter(Backoff, now, 60);
        } else if (*cmd == 'L' && automatic() && a >= 50 && a <= 1500 && b >= -5000 && b <= 5000) {
            handAt = now; haveHand = true; hand = a; speed = b;
        } else if (*cmd == 'R' && automatic() && haveHand && a > 0 && a <= 255 && b >= 20 && b <= 500) {
            grip(a, (unsigned)b, now);
        } else abortRun(Protocol);
    }

public:
    Controller(Port &port, bool isRight, bool allow) :
        io(port), right(isRight), enabled(allow), pitch(isRight ? 0.225f : 0.9f) {}
    void disconnect() { length = 0; discard = false; abortRun(Ok); }
    void sample(int raw, int error, uint32_t now) {
        protect(now);
        lastSample = now;
        sensor = error;
        if (sensor) { previous = -1; protect(now); return; }
        if (previous >= 0) {
            int delta = ((raw - previous + 6144) & 4095) - 2048;
            angle += delta * (360.0f / 4096.0f);
        }
        previous = raw;
    }
    void receive(char c, uint32_t now) {
        if (discard) { if (c == '\n') discard = false; return; }
        if (c == '\n') {
            input[length] = 0;
            if (length) command(input, now);
            length = 0;
        } else if (c != '\r') {
            if (c < ' ' || c > '~' || length >= sizeof(input)-1) {
                length = 0; discard = true; abortRun(Protocol);
            } else input[length++] = c;
        }
    }
    void tick(uint32_t now, uint32_t us) {
        protect(now);
        if (calibrating()) runCalibration(now, us);
        else if (automatic() && haveHand) follow(now, us);
    }
    void status() {
        const char *name = calibrating() ? "CAL" : mode == Follow ? "FOLLOW" : mode == Free ? "FREE" :
            mode == End ? "END" : mode == Wind ? "WIND" : mode == Grip ? "GRIP" : "OFF";
        int mm = mask == 3 ? (int)lroundf(reach - (wound()-ext)*(reach-guard)/(bent-ext)) : -1;
        char msg[64];
        snprintf(msg, sizeof msg, "S,%s,%d,%d,%d,%d,%d", name, output > 0 ? output : 0,
            !enabled ? Locked : sensor ? sensor : fault, mm, mask, automatic() ? 1 : 0);
        io.line(msg);
    }
};
} // namespace r7
