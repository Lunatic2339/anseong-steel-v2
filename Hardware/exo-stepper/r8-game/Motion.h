#pragma once
#include <stdint.h>
#include <math.h>

// Detached bench. One origin per reach, retained across folds, pauses and
// combat. A hand can request recovery but cannot invent new encoder payout.
// The initial allowance is a measured length, never inferred from a stall.
namespace game8 {
enum State { Idle, Reach, Ready, Recover, Brake, Paused, Fault };
template<class Drive> class Motion {
    Drive& motor;
    const char side;
    State state=Idle;
    const char* fault="-";
    int raw=-1, reach=0, guard=0, target=0, peak=0, steps=0, sign=0;
    int64_t ticks=0, anchor=0, furthest=0, parkedAt=0;
    bool fitting=false, watching=false, movedAfterStop=false;
    int learnedSign=0, initialMm=0;
    int64_t origin=0;
    bool firstStream=false, trim=false, parked=false, played=false;
    static constexpr float mmPerTick=250.f/4096;
    float gap(int64_t at) const {
        // Before the first powered motion the sign is not yet established.
        // Credit no extra length for movement of unknown sign.
        float delta=float(at-origin)*mmPerTick;
        float wound=learnedSign?learnedSign*delta:fabsf(delta);
        return reach-target+initialMm-wound;
    }
    void releasePark() {
        if (parked) motor.off();
        parked=watching=movedAfterStop=false;
    }
    uint32_t sampled=0, stableSince=0, arrival=0, serial=0, blockedUntil=0, brakeEnd=0;
    uint32_t moveAt=0, lastProgress=0, energised=0, budgetStart=0, used=0;
    bool valid=false, tracking=false, stable=false, inhibited=false;
    float speed=0, progress=0;
    int ceiling=0;
    uint32_t pulseAt=0;
    static constexpr float pitch=250.0f/400.0f;
    static bool due(uint32_t t,uint32_t end) { return int32_t(t-end)>=0; }
    void rest(State next,uint32_t now) {
        if (active()) {
            motor.off();
            used+=now-energised;
        }
        state=next;
        speed=0;
    }
    void stop(State next,uint32_t now,const char* reason="UNKNOWN") {
        releasePark();
        rest(next,now);
        tracking=false; trim=false;
        peak=target=0;
        if (next!=Paused) { valid=false; fitting=false; }
        if (next==Fault) { watching=false; fault=reason; }
    }
    void account(uint32_t now) {
        if (!active() && now-budgetStart>=10000) { budgetStart=now; used=0; }
    }
    void beginFold(uint32_t now) {
        account(now);
        if (used>=3200) { stop(Paused,now); return; }
        steps=sign=0;
        anchor=ticks;
        furthest=0;
        progress=speed=0;
        ceiling=0;
        state=Recover;
        moveAt=lastProgress=energised=now;
        if (!motor.start(false)) stop(Fault,now,"DRIVE_START");
    }
    void updateFold(uint32_t now,uint32_t dt) {
        const int64_t change=ticks-anchor;
        const int64_t distance=change<0 ? -change : change;
        if (!sign && distance>=32) {
            sign=change>0 ? 1 : -1;
            if (learnedSign && learnedSign!=sign) { stop(Fault,now,"DIRECTION"); return; }
            learnedSign=sign;
        }
        if ((sign && sign*change+30<furthest) || distance>steps*11+48 ||
            now-moveAt>=2600 || steps>=800) { stop(Fault,now,"TRAVEL"); return; }
        if (distance>furthest) furthest=distance;
        const float moved=distance*(250.f/4096);
        if (moved-progress>=1.25f) { progress=moved; lastProgress=now; }
        if (now-lastProgress>=120) { stop(Fault,now,"NO_PROGRESS"); return; }
        if (steps*pitch-moved>12.f) { stop(Fault,now,"FOLLOW_ERROR"); return; }
        // Bound progress by both step count and measured ticks. Never compensate
        // for a stalled rotor by adding steps after the command budget is used.
        // Use the stricter of measured motion and issued steps. Never chase
        // a tug beyond this fold or beyond the calibrated spool reference.
        const float capacity=fminf(gap(anchor),float(peak-target)+(trim?initialMm:6));
        const float spare=fminf(gap(ticks),capacity-fmaxf(moved,steps*pitch))-6.f;
        if (spare<=pitch) {
            if (moved+6.f<steps*pitch) { stop(Fault,now,"END_POSITION"); return; }
            rest(Ready,now);
            trim=false;
            peak=target;
            return;
        }
        if (now-moveAt<12) return;
        // 600 mm/s at nominal circumference = 144 rpm. Accelerate from
        // rest, brake on remaining distance, never batch missed pulses.
        float desired=fminf(600.f,sqrtf(2*5200.f*spare));
        if (speed==0) pulseAt=now*1000u-100000u;
        speed=fminf(desired,speed+dt*5.2f);
        ceiling=steps+int(spare/pitch);
    }
public:
    Motion(Drive& port,char hand): motor(port),side(hand) {}
    bool active() const { return state==Recover || state==Brake; }
    bool live() const { return tracking; }
    void pulse(uint32_t us,uint32_t now) {
        if (state!=Recover || speed<=0 || steps>=ceiling || steps>=800 ||
            now-sampled>6 || now-arrival>=65 || us-pulseAt<uint32_t(ceilf(1000000.f*pitch/speed))) return;
        pulseAt=us;
        ++steps;
        if (!motor.step()) stop(Fault,now,"DRIVE_STEP");
    }
    int64_t count() const { return ticks; }
    // Read-only status exposes the latched cause; game wire format is unchanged.
    const char* diagnostic() const { return !motor.good()?"DRIVER":state==Fault?fault:percent(); }
    bool healthy(uint32_t now) const { return stable && raw>=0 && now-sampled<=15 && now-stableSince>=500 && motor.good(); }
    const char* mode() const {
        const char* names[]={"IDLE","REACH","READY","RECOVER","BRAKE","PAUSED","FAULT"};
        if (parked) return movedAfterStop?"DRIFT":"PARK";
        if (watching) return movedAfterStop?"MOVED":"WATCH";
        return names[state];
    }
    const char* percent() const { return state==Recover ? "80" : state==Brake ? "100" : "-"; }
    void disconnect(uint32_t now) { stop(Idle,now); }
    void sample(int angle,uint32_t now) {
        uint32_t dt=now-sampled;
        if (angle<0 || angle>4095 || !motor.good() || (dt>20 && (tracking || parked))) {
            stable=false; raw=-1;
            if (tracking || valid || active() || fitting || watching || state==Reach)
                stop(Fault,now,!motor.good()?"DRIVER":angle<0 || angle>4095?"SENSOR":"SAMPLE_GAP");
            return;
        }
        if (!stable || dt>20) { stable=true; stableSince=now; raw=angle; }
        int diff=((angle-raw+6144)&4095)-2048;
        sampled=now; raw=angle;
        if (diff>180 || diff< -180) { stable=false; stop(Fault,now,"ANGLE_JUMP"); return; }
        ticks+=diff;
        // Keep watching the actual encoder after the session. No powered
        // correction after loss of input, even if the shaft is moved.
        if (watching && (ticks-parkedAt>=32 || parkedAt-ticks>=32)) movedAfterStop=true;
        if (parked) {
            if (!healthy(now)) { stop(Fault,now,"PARK_HEALTH"); return; }
            motor.feed();
        }
        if (!tracking) return;
        if (now-arrival>=65) { stop(Paused,now); return; }
        if (active() && used+now-energised>=3400) { stop(Paused,now); return; }
        if (state==Brake && due(now,brakeEnd)) { rest(Ready,now); peak=target; }
        if (state==Recover) updateFold(now,dt);
        // Renew the independent driver watchdog only after fresh sensor,
        // network and motion checks. Park already renews it above; active
        // recovery/braking must do so too, or every stroke trips at 80 ms.
        if (active()) motor.feed();
    }
    // No network duty, position command, raw step count or motor direction.
    bool receive(int kind,int ms,int mm,uint32_t id,uint32_t now) {
        // 9 = explicit output off. Only a clean end after live combat may
        // enter passive braking. A fault, abort or duplicate cannot engage it.
        if (kind==3 || kind==9 || kind==11) {
            if (ms || mm) return false;
            if (kind==11) {
                if (!valid || !played || id<=serial || !healthy(now) || state==Fault) return false;
                serial=id;
                stop(Idle,now);
                if (!motor.park()) { stop(Fault,now,"DRIVE_PARK"); return false; }
                parked=watching=true;
                parkedAt=ticks;
            } else if (state!=Fault && (kind==9 || !parked)) {
                stop(kind==3 && (valid || fitting)?Paused:Idle,now);
                if (kind==9 && healthy(now)) { parkedAt=ticks; watching=true; }
            }
            return true;
        }
        if (!healthy(now) || !id || mm<50 || mm>1500) return false;
        // In v3 only, Reach's formerly unused duration byte carries measured
        // slack in mm. It stores a reference and never starts the motor.
        if (kind==1 && (ms==0 || (ms>=10 && ms<=100)) && state!=Fault) {
            stop(Reach,now); serial=id; reach=mm;
            origin=ticks; initialMm=ms; firstStream=true; played=false;
            fitting=true; learnedSign=0;
            return true;
        }
        if (id<=serial) return false;
        if (kind==2 && !ms && fitting) {
            stop(Idle,now);
            if (reach-mm<100 || reach-mm>650) { stop(Fault,now,"CAL_RANGE"); return false; }
            serial=id; guard=mm;
            valid=true; tracking=false; state=Ready;
            return true;
        }
        // Real shoulder-to-controller samples between Reach and Guard.
        // A one-time measured offset can be used at extension before folding.
        const bool setup=kind==10;
        if (setup) {
            if (!fitting || valid || ms || mm>reach+100 || reach-mm>650) {
                if(fitting) stop(Fault,now,"FOLD_RANGE");
                return false;
            }
            guard=reach>650?reach-650:50;
            kind=8;
        }
        if ((!setup && !valid) || kind<4 || kind>8 ||
            ((kind==4 || kind==6) && side!='L') || ((kind==5 || kind==7) && side!='R') ||
            (ms && (kind==8 || ms!=(kind==4?120:90)))) return false;
        serial=id;
        if (mm<guard-100 || mm>reach+100) { stop(Paused,now); return false; }
        int position=mm<guard?guard:mm>reach?reach:mm;
        if (!tracking || now-arrival>=65) {
            account(now);
            if (used>=3200) return false;
            stop(Paused,now);
            if (kind!=8) return false;
            state=Ready; tracking=true; arrival=now; target=peak=position;
            if (!setup) played=true;
            if (setup && firstStream) {
                firstStream=false;
                trim=initialMm>=10 && magnitude(mm-reach)<=10;
                if (!trim) initialMm=0;
            }
            return true;
        }
        int change=position-target;
        if (magnitude(change)>30+9*int(now-arrival)) { stop(Paused,now); return false; }
        arrival=now;
        if (inhibited && due(now,blockedUntil)) inhibited=false;
        if (state==Brake) { peak=target=position; return true; }
        if (change>2 || position>peak || (trim && mm>reach+10)) {
            trim=false;
            if (state==Recover) rest(Ready,now);
            peak=position;
        }
        target=position;
        if (ms && !inhibited && state==Ready && change>=-2 && peak-target<=12) {
            account(now);
            if (used>=3200) { stop(Paused,now); return false; }
            state=Brake; energised=now; brakeEnd=now+ms;
            inhibited=true; blockedUntil=now+260;
            if (!motor.start(true)) { stop(Fault,now,"DRIVE_BRAKE"); return false; }
        } else if (state==Ready && (trim || peak-target>=10) && gap(ticks)>=10) beginFold(now);
        return true;
    }
private:
    static int magnitude(int n) { return n<0 ? -n : n; }
};
}
