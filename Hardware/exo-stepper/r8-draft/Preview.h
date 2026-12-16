#pragma once
// Per-arm, deterministic calculation only. No driver, GPIO, Wi-Fi or PWM API.
// All times in one monotonic millisecond clock. Reconstruct on a new session.
#include <stdint.h>
#include <math.h>

namespace r8 {
enum class Phase { Reach, Guard, Play, Stop };
enum class Side { Left, Right };
enum class Contact { None, Shield, Strike };
enum class Error { None, Stop, Clock, Sensor, Tracking, Reference, Range, NoProgress };

struct Sample {
    uint64_t now, poseTime;  // repeat the last dated pose at the faster encoder rate
    int raw;                 // AS5600 RAW_ANGLE
    bool sensorOk;           // I2C ok, MD set, neither ML nor MH
    bool live;               // tracked, current session, operator allows preview
    float distanceMm;       // guide to knot
    Phase phase;
    bool reference;         // stable pose confirmed AND slack removed independently
    Contact contact = Contact::None;
    uint64_t eventId = 0, eventTime = 0;
    bool pause = false;      // act transition, with uninterrupted tracking
};

struct Estimate {
    Error error = Error::None;
    bool calibrated = false;
    float extension = 0;     // guard = 0, reach = 1
    float cableMm = 0;       // inferred, relative to measured reference
    float extraMm = 0;       // positive = likely slack
    float recoverMmS = 0;    // virtual line speed request
    float impact = 0;        // normalized game effect, no conversion to hardware
};

// Unwrap continuously even between poses. An interruption loses the turn count.
class Encoder {
    int last = -1;
    int64_t ticks = 0;
public:
    bool read(int raw, uint64_t dt) {
        if (raw < 0 || raw >= 4096) return false;
        if (last >= 0) {
            int d = raw - last;
            if (d > 2048) d -= 4096;
            if (d < -2048) d += 4096;
            // Provisional plausibility bound, well below half a turn per sample.
            if (fabsf(float(d)) > fminf(1600, 110 * float(dt) + 12)) return false;
            ticks += d;
        }
        last = raw;
        return true;
    }
    int64_t count() const { return ticks; }
};

struct Anchor {
    float mm = 0;
    int64_t ticks = 0;
};

class Arm {
    const Side side;
    const int payoutSign;   // independently verified per spool, never guessed on the wearer
    const float turnMm;     // bench measurement, used to validate the two references
    Phase stage = Phase::Reach;
    Error fault = Error::None;
    Encoder sensor;
    Anchor reach, guard, window;
    bool started = false, sampling = false, winding = false, pulsing = false, playing = false;
    uint64_t last = 0, pose = 0, since = 0, progressAt = 0;
    uint64_t lastId = 0, pulseAt = 0, inhibitUntil = 0, freeUntil = 0;
    float previousMm = 0, rate = 0, slope = 0, scale = 0, speed = 0, progressMm = 0;
    Contact effect = Contact::None;
    int64_t previousCount = 0;

    Estimate stop(Error why) {
        fault = why;
        Estimate off{};
        off.error = why;
        return off;
    }
    void release() { winding = false; speed = 0; }
    static float unit(float x) { return fminf(1, fmaxf(0, x)); }
    static float smooth(float x) { x = unit(x); return x*x*(3-2*x); }

    Estimate capture(const Sample& s) {
        if (s.phase != stage) {
            // Waiting for the operator to change poses after a successful capture.
            if ((stage == Phase::Guard && s.phase == Phase::Reach && !sampling) ||
                (stage == Phase::Play && s.phase == Phase::Guard && !playing)) return {};
            return stop(Error::Reference);
        }
        if (!s.reference) { sampling = false; return {}; }
        if (!sampling || fabsf(s.distanceMm-window.mm) > 4 ||
            fabsf(float(sensor.count()-window.ticks))*turnMm/4096 > 3) {
            window = {s.distanceMm, sensor.count()};
            since = s.now;
            sampling = true;
            return {};
        }
        if (s.now-since < 200) return {};
        sampling = false;
        if (stage == Phase::Reach) {
            reach = window;
            stage = Phase::Guard;
        } else {
            guard = window;
            float span = reach.mm-guard.mm;
            float turns = float(reach.ticks-guard.ticks)*payoutSign/4096;
            if (span < 100 || turns <= 0 || fabsf(turns*turnMm-span) > 0.10f*span)
                return stop(Error::Reference);
            scale = span / float(reach.ticks-guard.ticks);
            stage = Phase::Play;
        }
        return {};
    }

public:
    Arm(Side which, int payout, float mmPerTurn)
        : side(which), payoutSign(payout), turnMm(mmPerTurn) {}
    Phase next() const { return fault == Error::None ? stage : Phase::Stop; }

    Estimate update(const Sample& s) {
        if (fault != Error::None) return stop(fault);
        if (!s.live || s.phase == Phase::Stop) return stop(Error::Stop);
        if ((payoutSign != 1 && payoutSign != -1) || !(turnMm > 0 && turnMm < 2000))
            return stop(Error::Reference);
        uint64_t dt = started ? s.now-last : 0;
        if (started && (dt == 0 || dt > 20)) return stop(Error::Clock);
        if (s.poseTime > s.now || s.now-s.poseTime > 65 || s.poseTime < pose ||
            !(s.distanceMm >= 50 && s.distanceMm <= 1500)) return stop(Error::Tracking);
        if (!s.sensorOk || !sensor.read(s.raw, dt)) return stop(Error::Sensor);
        if (started && s.poseTime == pose && s.distanceMm != previousMm) return stop(Error::Tracking);
        if (started && s.poseTime > pose) {
            float delta = s.distanceMm-previousMm;
            rate = 1000*delta/float(s.poseTime-pose);
            if (fabsf(rate) > 8500) return stop(Error::Tracking);
            slope = 0.6f*rate + 0.4f*slope;
            if (delta > 1 || rate > 100) freeUntil = s.now+45;
        }
        int64_t payout = (sensor.count()-previousCount)*payoutSign;
        previousCount = sensor.count();
        previousMm = s.distanceMm;
        pose = s.poseTime;
        started = true;
        last = s.now;
        bool fresh = s.eventId > lastId;
        if (fresh) lastId = s.eventId; // consume even during calibration or when rejected
        if (stage != Phase::Play || s.phase != Phase::Play) return capture(s);
        playing = true;
        Estimate out{};
        out.calibrated = true;
        out.extension = unit((s.distanceMm-guard.mm)/(reach.mm-guard.mm));
        out.cableMm = guard.mm + float(sensor.count()-guard.ticks)*scale;
        // Do not chase a hand that crosses inside the calibrated guard.
        float target = fmaxf(guard.mm, s.distanceMm);
        out.extraMm = out.cableMm-target;
        if (s.distanceMm < guard.mm-60 || s.distanceMm > reach.mm+60 ||
            out.cableMm < guard.mm-60 || out.cableMm > reach.mm+60 ||
            fabsf(out.extraMm) > 160) return stop(Error::Range);
        if (s.pause) {
            pulsing = false;
            release();
            if (inhibitUntil < s.now+50) inhibitUntil = s.now+50;
            freeUntil = s.now + 50;
            return out;
        }

        // Move the older controller sample forward only when extending.
        // The encoder can see payout sooner than the next VR frame.
        float expected = fminf(fmaxf(0, reach.mm-target), fmaxf(0, rate)*float(s.now-pose)*0.001f);
        float spare = out.extraMm-expected;
        if (payout > 12) freeUntil = s.now+45;
        bool outward = s.now < freeUntil || slope > 60;
        bool returning = rate < -100 || slope < -100 || float(payout)*turnMm/4096 < -1;
        bool aligned = fabsf(spare) <= 12 &&
                       s.distanceMm >= guard.mm-5 && s.distanceMm <= reach.mm+5 &&
                       s.now-pose <= 32;
        bool allowed = s.contact == Contact::Strike ||
                       (s.contact == Contact::Shield && side == Side::Left);
        if (fresh && allowed && s.eventTime <= s.now && s.now-s.eventTime <= 40 &&
            s.now >= inhibitUntil && aligned && !returning && !winding) {
            effect = s.contact;
            pulseAt = s.now;
            pulsing = true;
            inhibitUntil = s.now+260;
        }
        if (pulsing) {
            float t = float(s.now-pulseAt);
            float end = effect == Contact::Shield ? 120.0f : 90.0f;
            pulsing = aligned && !returning && t < end;
            if (pulsing) {
                release();
                out.impact = t < 10 ? smooth(t/10) : smooth((end-t)/(end-10));
                return out;
            }
        }

        // A smaller correction than one nominal half-step cannot be resolved.
        const float reserve = 6;
        const float halfStepMm = turnMm/400;
        if (outward || spare <= reserve + halfStepMm || s.now-pose > 32 ||
            (s.now < pulseAt + 130 && effect != Contact::None)) {
            release();
            return out;
        }
        if (!winding && spare >= 16) {
            winding = true;
            progressAt = s.now;
            progressMm = out.cableMm;
        }
        if (winding) {
            if (progressMm-out.cableMm >= 1) {
                progressAt = s.now;
                progressMm = out.cableMm;
            } else if (s.now-progressAt >= 120) return stop(Error::NoProgress);
            // At 50 Hz the measured gap jumps every fourth 5 ms tick. Withhold
            // one pose interval of closing travel and let that allowance decay
            // between updates. It can only reduce the measured recovery budget.
            float budget = spare-reserve;
            float allowance = fmaxf(0,-slope)*fmaxf(0,20-float(s.now-pose))*0.001f;
            float smoothBudget = fmaxf(budget*0.5f, budget-allowance);
            float desired = fminf(650, fminf(34*smoothBudget, sqrtf(2*11000*smoothBudget)));
            speed = fminf(desired, speed+float(dt)*11);
            out.recoverMmS = fminf(speed, budget*1000/float(dt));
        }
        return out;
    }
};
} // namespace r8
