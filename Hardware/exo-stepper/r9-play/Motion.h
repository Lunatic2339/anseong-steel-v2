#pragma once
#include <stdint.h>
#include <stdio.h>
#include <math.h>

// 착용판 9.0P. 착용하고 게임하는 펌웨어다.
//  보정: 뻗은 자세에서 줄을 당겨 팽팽한 곳의 엔코더 값을 재고, 가드 자세에서 한 번 더 잰다.
//  전투: 손이 가드 쪽으로 돌아오면 바로 빠르게 감아 팽팽하게 만들고,
//        막기·검·주먹이 맞으면 그 팔을 최대 힘으로 감아 부하를 준다.
//  축이 명령을 못 따라오면(멈춤) 줄이 팽팽한 것으로 보고 거기서 그친다. 고장으로 잠그지 않는다.
namespace play {
template<class Drive> class Motion {
    enum Act { None, SeekReach, SeekGuard, Wind, Confirm, Impact };
    Drive& motor;
    const char side;
    Act act=None;
    // 엔코더
    int raw=-1;
    int64_t ticks=0;
    uint32_t sampled=0;
    bool seen=false;
    // 보정
    int reach=0, guard=0;
    int64_t eReach=0, eGuard=0;
    bool hasReach=false, calibrated=false, flipUsed=false, trial=false, save=false;
    int windSign=0;                 // 감을 때 엔코더가 가는 쪽. 모르면 0
    float perMm=4096.f/250.f;       // 손 거리 1mm에 엔코더 틱. 두 자세를 재면 실제 값으로 바뀐다
    // 손 거리
    int mm=0, peak=0, low=0;
    uint32_t arrival=0, serial=0, impactBlock=0;
    bool tracking=false;
    // 지금 하는 동작
    uint32_t began=0, endAt=0, restUntil=0, pulseAt=0;
    int steps=0;
    int64_t anchor=0;
    bool anchored=false;
    float speed=0, top=0, limitMm=0, fast=560, base=0;
    int held=0;
    const char* last="BOOT";
    static constexpr float pitch=250.f/400.f, tickPerStep=4096.f/400.f;
    static bool due(uint32_t t,uint32_t at) { return int32_t(t-at)>=0; }
    bool seeking() const { return act==SeekReach || act==SeekGuard; }

    bool begin(Act a,float topSpeed,float limit,uint32_t now) {
        if (!motor.start()) { act=None; last="DRV"; return false; }
        act=a; began=now; steps=0; anchored=false; speed=0; top=topSpeed; limitMm=limit;
        return true;
    }
    void end(const char* why,uint32_t now) {
        motor.off();
        act=None; speed=0; last=why; restUntil=now+40;
    }
    float seekLimit(Act a) const { return a==SeekReach ? 600.f : float(reach-guard)+600.f; }

    // 보정용 당기기가 끝났다. taut: 줄이 팽팽해져서 멈췄는가
    void settle(Act was,bool taut,uint32_t now) {
        if (taut) {
            if (trial) { trial=false; save=true; }
        } else if (!trial && !flipUsed) {
            // 끝까지 감아도 팽팽해지지 않았다: 감는 방향이 반대라고 보고 뒤집어 다시 당긴다.
            trial=flipUsed=true;
            motor.reverse(); windSign=-windSign;
            if (begin(was,380,seekLimit(was)+150,now)) return;
        } else if (trial) {
            trial=false;
            motor.reverse(); windSign=-windSign;
        }
        if (was==SeekReach) {
            hasReach=taut; eReach=ticks;
            last=taut?"R_OK":"R_LOOSE";
        } else {
            eGuard=ticks;
            calibrated=true;    // 팽팽한 곳을 못 찾았어도 전투는 한다: 감을 때마다 멈춤으로 맞춘다
            if (taut && hasReach) {
                float span=fabsf(float(eReach-eGuard))/float(reach-guard);
                if (span>6.f && span<40.f) perMm=span;
            }
            last=taut?"G_OK":"G_LOOSE";
            mm=peak=low=guard;
        }
    }
    void stalled(uint32_t now) {
        const Act was=act;
        const float went=fabsf(float(ticks-anchor))/perMm, topWas=top;
        end("TAUT",now);
        if (was==SeekReach || was==SeekGuard) { settle(was,true,now); return; }
        if (was==Wind) {
            const float expect=float(peak-low);
            if (went+25.f<expect && topWas>260.f) {
                // 예상보다 일찍 멈췄다: 빠르게 감다 놓쳤을 수 있으니 느리게 한 번 더 당겨 본다.
                base=went; held=mm;
                if (begin(Confirm,240,expect-went+60.f,now)) return;
            }
        } else if (was==Confirm && went>20.f && held-mm<10) fast=fmaxf(300.f,fast*.85f);  // 손은 그대로인데 더 감겼다: 빠른 속도가 과했다
        peak=low=mm;
    }
    void reached(uint32_t now) {
        const Act was=act;
        end("LIMIT",now);
        if (was==SeekReach || was==SeekGuard) settle(was,false,now);
        else peak=low=mm;
    }
    void update(uint32_t now,uint32_t dt) {
        if (motor.tripped() || now-began>(seeking()?9000u:3000u)) {
            const Act was=act;
            end(motor.tripped()?"WDT":"TIME",now);
            if (was==SeekReach || was==SeekGuard) { flipUsed=true; settle(was,false,now); }
            else peak=low=mm;
            return;
        }
        motor.feed();
        if (!seeking() && now-arrival>=200) { end("LOST",now); tracking=false; return; }
        if (!anchored) {
            if (now-began<14) return;       // 코일에 힘이 들어가 축이 자리를 잡을 때까지
            anchor=ticks; anchored=true; pulseAt=0;
        }
        if (act==Impact) {
            if (due(now,endAt)) { end("HIT_END",now); peak=low=mm; }
            else speed=top;
            return;
        }
        const int64_t d=ticks-anchor;
        const float gone=float(d<0?-d:d);
        if (seeking() && gone>=96.f) windSign=d>0?1:-1;
        // 감는 쪽으로 간 거리. 방향을 알면 팔에 끌려 나간 것은 빼고 센다.
        const float wound=windSign ? windSign*float(d) : gone;
        if (steps*tickPerStep-wound>150.f) { stalled(now); return; }
        const float left=limitMm-wound/perMm;
        if (left<=0) { reached(now); return; }
        const float want=fminf(top,sqrtf(2.f*9000.f*left)+80.f);
        speed=fminf(want,speed+dt*(seeking()?4.f:7.f));
        if (speed<60.f) speed=60.f;
    }
public:
    Motion(Drive& port,char hand): motor(port),side(hand) {}
    bool active() const { return act!=None; }
    bool live() const { return act!=None || tracking; }
    int64_t count() const { return ticks; }
    bool takeSave() { const bool s=save; save=false; return s; }
    const char* mode() const {
        return act==Impact ? "BRAKE" : act!=None ? "RECOVER" : !calibrated ? "IDLE" : tracking ? "READY" : "PAUSED";
    }
    // 쉼표 없는 짧은 한 칸(응답 전체가 224바이트를 넘으면 안 된다): 마지막 사유/틱·mm×10/빠른 속도, 뒤집힘, 감는 쪽
    void note(char* out,size_t size) const {
        snprintf(out,size,"%.7s/%d/%d%c%c",last,int(perMm*10),int(fast),motor.reversed()?'R':'F',
                 windSign>0?'+':windSign<0?'-':'0');
    }
    void disconnect(uint32_t now) {
        if (act!=None) end("WIFI",now); else motor.off();
        tracking=false;
    }
    void pulse(uint32_t us,uint32_t now) {
        if (act==None || !anchored || speed<=0 || now-sampled>12) return;
        const uint32_t period=uint32_t(1000000.f*pitch/speed);
        if (pulseAt && us-pulseAt<period) return;
        pulseAt=us ? us : 1;
        ++steps;
        if (!motor.step()) end("DRV",now);
    }
    void sample(int angle,uint32_t now) {
        if (angle<0 || angle>4095) {
            // 한두 번 못 읽은 것은 넘긴다. 오래 못 읽으면 움직이던 것만 멈춘다.
            if (seen && now-sampled>60) {
                seen=false;
                if (act!=None) {
                    const Act was=act;
                    end("SENS",now);
                    if (was==SeekReach || was==SeekGuard) { flipUsed=true; settle(was,false,now); }
                }
            }
            return;
        }
        if (!seen) { seen=true; raw=angle; sampled=now; return; }
        uint32_t dt=now-sampled;
        if (dt>50) dt=50;
        ticks+=((angle-raw+6144)&4095)-2048;
        raw=angle; sampled=now;
        if (act!=None) update(now,dt);
        else if (tracking) {
            if (now-arrival>=200) { tracking=false; motor.off(); }
            else motor.drag();      // 쉬는 동안은 코일을 묶어, 다시 뻗을 때 끌림이 생기게 한다
        }
    }
    // 게임이 보내는 것은 보정 두 번, 손 거리, 맞은 사건, 멈춤뿐이다.
    bool receive(int kind,int ms,int distance,uint32_t id,uint32_t now) {
        if (kind==3 || kind==9 || kind==11) {
            // 3 잠깐 멈춤: 보정용 당기기는 끝까지 한다. 9·11 끝: 전부 멈춘다.
            if (kind!=3 && seeking()) end("END",now);
            else if (act!=None && !seeking()) end("PAUSE",now);
            else if (act==None) motor.off();
            tracking=false;
            return true;
        }
        if (!seen || !id || distance<50 || distance>1500) return false;
        if (kind==1) {
            if (act!=None) end("RECAL",now);
            serial=id; reach=distance;
            hasReach=calibrated=tracking=false; flipUsed=false;
            if (trial) { trial=false; motor.reverse(); windSign=-windSign; }
            begin(SeekReach,380,seekLimit(SeekReach),now);
            return true;
        }
        if (id<=serial) return false;
        if (kind==2) {
            if (!reach || reach-distance<60) return false;
            if (act!=None) { hasReach=false; end("GUARD",now); }
            serial=id; guard=distance; tracking=false;
            begin(SeekGuard,380,seekLimit(SeekGuard),now);
            return true;
        }
        if (kind==10) { serial=id; return true; }
        if (kind<4 || kind>8 || !calibrated) return false;
        serial=id;
        if (seeking()) return true;
        const bool resumed=!tracking || now-arrival>=200;
        const int was=mm;
        arrival=now; tracking=true; mm=distance;
        // 전투로 돌아온 첫 손 거리: 그동안 줄이 얼마나 늘어졌는지 모르니 한 번 당겨 맞춘다.
        if (resumed) { low=mm; peak=mm+300; }
        if (mm>peak) peak=mm;
        if (mm<low) low=mm;
        if (ms>0 && kind!=8 && (side=='L')==(kind==4 || kind==6) && due(now,impactBlock)) {
            // 막기·검·주먹이 맞았다: 그 팔을 최대 힘으로 감아 부하를 준다.
            if (act!=None) end("HIT",now);
            if (begin(Impact,220,0,now)) {
                endAt=now+uint32_t(ms<180?180:ms>300?300:ms);
                impactBlock=endAt+80;
            }
            return true;
        }
        if (act==Impact) return true;
        if (act==Wind || act==Confirm) {
            // 다시 뻗기 시작하면 바로 놓는다: 내지르는 팔을 모터가 붙잡지 않는다.
            if (mm>low+8) { end("EXT",now); peak=low=mm; }
            else limitMm=fmaxf(limitMm,float(peak-low)-base+60.f);
            return true;
        }
        // 손이 가드 쪽으로 돌아온다: 돌아온 만큼 바로 감는다.
        if (due(now,restUntil) && peak-mm>=15 && mm<=was+2) {
            low=mm; base=0;
            begin(Wind,fast,float(peak-mm)+60.f,now);
        }
        return true;
    }
};
}
