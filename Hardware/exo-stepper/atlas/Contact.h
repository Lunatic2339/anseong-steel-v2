#pragma once
#include "Preview.h"
#include <new>

// R8L is a hardware-output-locked trial. The real encoder is observed separately.
// Simulated spool counts and the two game poses must NEVER authorize a physical drive.
namespace atlas {
struct Model {
    const char hand;
    const r8::Side side;
    r8::Arm arm;
    r8::Encoder measured;
    int reach=0,guard=0;
    float cable=0,previous=0;
    uint64_t sim=0;
    uint32_t lastPose=0,lastArrival=0,lastSample=0,serial=0;
    bool valid=false,started=false,latched=true,sensor=false;
    const char* state="CHECK_HOLD";
    const char* request="-";
    static constexpr int turn=250; // virtual spool only, in mm

    explicit Model(char h): hand(h),side(h=='L'?r8::Side::Left:r8::Side::Right),arm(side,1,turn) {}
    static uint32_t word(const uint8_t* p) {
        return uint32_t(p[0]) | (uint32_t(p[1])<<8) | (uint32_t(p[2])<<16) | (uint32_t(p[3])<<24);
    }

    void hold(bool fault=false) {
        // Neither ordinary standby nor loss requests freewheel. Output is
        // physically disabled in this build. No unmeasured hold duty is implied.
        state=fault?"CHECK_HOLD":"HOLD";
        request="-";
        started=false;
    }
    void observe(uint32_t now,int raw,bool healthy) {
        uint32_t dt=now-lastSample;
        if(!dt) return;
        sensor=healthy && (!lastSample || dt<=20) && measured.read(raw,dt);
        lastSample=now;
        if(!sensor) {
            measured=r8::Encoder{};
            valid=false; reach=0; latched=true;
            hold(true);
        } else if(started && now-lastArrival>65) {
            hold(true);
        }
    }

    r8::Estimate step(float mm, r8::Phase phase, bool reference=false,
                      r8::Contact contact=r8::Contact::None, uint32_t id=0) {
        // No line reference is inferred from the measured AS5600 angle. Only
        // this isolated model has a known relation between turns and length.
        int angle=int(lroundf((cable-guard)*4096/turn))&4095;
        r8::Sample s{sim,sim,angle,true,true,mm,phase,reference,contact,id,sim};
        sim+=5;
        auto e=arm.update(s);
        if (phase==r8::Phase::Play) cable=fmaxf(mm,cable-e.recoverMmS*.005f);
        return e;
    }

    void resetModel() {
        arm.~Arm();
        new (&arm) r8::Arm(side,1,turn);
        sim=0;
        cable=float(reach);
        for(int i=0;i<48;i++) step(cable,r8::Phase::Reach,true);
        for(int i=1;i<=120;i++){
            cable=reach-(reach-guard)*i/120.f;
            step(cable,r8::Phase::Guard);
        }
        for(int i=0;i<48;i++) step(cable,r8::Phase::Guard,true);
        valid=arm.next()==r8::Phase::Play;
        previous=float(guard);
    }

    // Authenticated Unity marker. All numeric values are little endian.
    // 1 reach, 2 guard, 3 pause, 4 block, 5 sword, 6/7 punch, 8 pose, 9 end.
    bool receive(const uint8_t* m,uint32_t now) {
        int kind=m[0],ms=m[1],mm=m[2]+256*m[3];
        uint32_t id=word(m+4),stamp=word(m+8);
        if(!id || kind<1 || kind>9) return false;
        if(kind==3 || kind==9) {
            if(mm || ms) return false;
            if(kind==9) { latched=true; valid=false; reach=0; }
            hold(!sensor);
            if(id>serial) serial=id;
            return true;
        }
        if(!sensor || mm<50 || mm>1500) return false;
        if(kind==1 && !ms) {
            reach=mm; valid=false; latched=true; hold(); serial=id;
            return true;
        }
        if(id<=serial) return false;
        if(kind==2 && !ms) {
            serial=id;
            if(reach-mm<100) { hold(true); valid=false; return true; }
            guard=mm; resetModel(); latched=!valid; hold(latched);
            return true;
        }
        if((kind==4 || kind==6) && hand!='L') return false;
        if((kind==5 || kind==7) && hand!='R') return false;
        if(kind<4 || (ms && (kind==8 || ms!=(kind==4?120:90)))) return false;
        serial=id;
        if(!valid || latched) { hold(true); return true; }
        uint32_t dt=stamp-lastPose;
        if(!started || dt>65 || now-lastArrival>65) {
            // After a pause only a fresh pose can re-prime the virtual model.
            hold(true);
            if(kind!=8) return true;
            resetModel();
            if(!valid) return true;
            float initial=fminf(float(reach),fmaxf(float(guard),float(mm)));
            for(int i=1;i<=120;i++) {
                cable=guard+(initial-guard)*i/120.f;
                step(cable,r8::Phase::Play);
            }
            previous=initial; dt=5;
            started=true;
        }
        lastArrival=now;
        lastPose=stamp;
        float position=fmaxf(float(guard),fminf(float(reach),float(mm)));
        int frames=int((dt+2)/5);
        if(frames<1) frames=1;
        bool impact=false,recover=false;
        for(int i=1;i<=frames;i++){
            float sample=previous+(position-previous)*i/frames;
            cable=fmaxf(cable,sample);
            auto cue=(i!=frames || !ms)?r8::Contact::None:
                       kind==4?r8::Contact::Shield:r8::Contact::Strike;
            auto out=step(sample,r8::Phase::Play,false,cue,id*(i==frames?1:0));
            if(out.error!=r8::Error::None) { hold(true); return true; }
            impact|=out.impact>0;
            recover|=out.recoverMmS>0;
        }
        previous=position;
        if(impact){state="IMPACT";request="100";}
        else if(recover){state="RECOVER";request="80";}
        else {state="HOLD";request="-";}
        return true;
    }
};
}
