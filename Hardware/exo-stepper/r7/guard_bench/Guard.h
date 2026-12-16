#pragma once
#include <stdint.h>
#include <stdio.h>
#include <string.h>

// USB only. G7 is for an unloaded spool. G8 is a single stroke on a guarded test fixture.
// G9 measures a quarter turn on an unloaded spool in separately verified short pulses.
// No profile supports wear, continuous torque, following or manual jog.
namespace guardbench {
struct IO {
    virtual void drive(uint8_t pwm) = 0;
    virtual void step(int dir) = 0;
    virtual void send(const char *line) = 0;
};
class Guard {
    enum State { Idle, Armed, Pulse, Settle, Pause, Fault } state = Idle;
    IO &io;
    const bool station;
    bool fixture, quarter;
    bool custom=false;
    int stepLimit=100, percent=35;
    int target() const { return (stepLimit*4096+200)/400; }
    int nearTarget() const { return target()-34<34 ? 34 : target()-34; }
    int partLimit() const {
        int remaining=stepLimit-totalSteps;
        // Avoid a final 1–3 step pulse that cannot meet the 34-count minimum.
        if (remaining>8 && remaining<12) return remaining/2;
        return remaining<8 ? remaining : 8;
    }
    int home=0, totalSteps=0, sense=0, lastNet=0;
    uint32_t pausedAt=0;
    const char *profile() const { return station ? "GT" : quarter ? "G9" : fixture ? "G8" : "G7"; }
    int beforeRelease=0, atEight=0;
    bool extended=false;
    uint32_t ticket, lastHeart=0, armedAt=0, lastBlock=0, start=0, due=0, lastReport=0, sampled=0;
    int raw=-1, origin=0, steps=0, seq=0, direction=0, observed=0, travel=0, error=0;
    char line[48]={};
    unsigned len=0;
    bool discard=false;
    static int diff(int a,int b) { return ((a-b+6144)&4095)-2048; }
    bool live() const { return state!=Idle && state!=Fault; }
    void report(uint32_t now) {
        char msg[80];
        snprintf(msg,sizeof msg,"%s,L,%08X,%s,%d",profile(),(unsigned)ticket,
            state==Fault ? "ERR" : state==Idle ? (station && raw<0 ? "WAIT" : "IDLE") : state==Armed ? "ARM" : "BUSY",
            state==Fault ? error : raw);
        io.send(msg);
        if (station && state==Idle) {
            snprintf(msg,sizeof msg,"TCAP,L,%08X,4,100,100",(unsigned)ticket);
            io.send(msg);
        }
        // Separate capability line keeps the original G8 status and 8-step command intact.
        if (fixture && !station && state==Idle) {
            snprintf(msg,sizeof msg,"CAP80,L,%08X,10",(unsigned)ticket);
            io.send(msg);
        }
        lastReport=now;
    }
    void stop(uint32_t now,int code) {
        io.drive(0);
        if (station) {
            fixture=quarter=extended=custom=false;
            stepLimit=100;
            percent=35;
        }
        ticket+=0x9E3779B9u;
        state=code ? Fault : Idle;
        error=code;
        report(now);
    }
    void guard(uint32_t now) {
        if (!live()) return;
        if (now-sampled>25 || raw<0) stop(now,1);
        else if (now-lastHeart>=220 || now-armedAt>=30000) stop(now,2);
        else if (state==Pulse && now-start>220) stop(now,3);
        else if (state==Pause && now-pausedAt>600) stop(now,2);
    }
    void parse(uint32_t now) {
        guard(now);
        if (!strcmp(line,"X")) { stop(now,0); return; }
        char expected[40];
        if (state==Idle && raw>=0 && now-sampled<=25) {
            for (int d=-1;d<=1;d+=2) {
                if (station) {
                    // The station never remembers a mode between strokes. Both commands must agree.
                    if (now-sampled>6) return;
                    bool matched=false;
                    for (char mode : "SFQ") {
                        if (!mode) break;
                        snprintf(expected,sizeof expected,"TA,%08X,%c,%d",(unsigned)ticket,mode,d);
                        if (strcmp(line,expected)) continue;
                        fixture=mode=='F';
                        quarter=mode=='Q';
                        matched=true;
                        break;
                    }
                    if (!matched) {
                        // Only canonical, bounded unsigned decimal fields; never truncate a setting.
                        snprintf(expected,sizeof expected,"TA,%08X,C,%d,",(unsigned)ticket,d);
                        size_t n=strlen(expected);
                        unsigned count=0, power=0;
                        if (strncmp(line,expected,n) || sscanf(line+n,"%3u,%3u",&count,&power)!=2 ||
                            count<4 || count>100 || power<1 || power>100) continue;
                        snprintf(expected+n,sizeof expected-n,"%u,%u",count,power);
                        if (strcmp(line,expected)) continue;
                        custom=quarter=true;
                        fixture=false;
                        stepLimit=(int)count;
                        percent=(int)power;
                    } else {
                        custom=false;
                        stepLimit=100;
                        percent=35;
                    }
                } else {
                    snprintf(expected,sizeof expected,quarter ? "ARM90,%08X,%d" : fixture ? "ARM80,%08X,%d" : "ARM,%08X,%d",(unsigned)ticket,d);
                    if (strcmp(line,expected)) continue;
                }
                direction=d;
                lastHeart=armedAt=now;
                seq=observed=travel=0;
                totalSteps=sense=lastNet=0;
                origin=raw;
                state=Armed;
                report(now);
                return;
            }
        }
        if (!live()) return;
        snprintf(expected,sizeof expected,"H,%08X",(unsigned)ticket);
        if (!strcmp(line,expected)) { lastHeart=now; return; }
        if (quarter) {
            // No queued pulse. Each continuation needs its exact index, fresh input and stable rest.
            if (custom)
                snprintf(expected,sizeof expected,"TB,%08X,C,%d,%d,%d,%d",
                    (unsigned)ticket,direction,stepLimit,percent,seq+1);
            else
                snprintf(expected,sizeof expected,seq ? "NEXT90,%08X,%d" :
                    station ? "TB,%08X,Q,%d" : "B90,%08X,%d",(unsigned)ticket,seq+1);
            if (strcmp(line,expected) || now-lastHeart>120 || now-sampled>6 ||
                (!seq && (state!=Armed || now-armedAt<600)) ||
                (seq && (state!=Pause || now-pausedAt<250 || totalSteps>=stepLimit || seq>=13))) {
                stop(now,4);
                return;
            }
            if (diff(raw,origin)>12 || diff(raw,origin)<-12) { stop(now,5); return; }
            if (!seq) home=raw;
            else if (sense*diff(raw,home)>=nearTarget()) { stop(now,7); return; }
            startPulse(now);
            return;
        }
        snprintf(expected,sizeof expected,fixture ? "B80,%08X,%d" : "B,%08X,%d",(unsigned)ticket,seq+1);
        extended=false;
        if (station) {
            snprintf(expected,sizeof expected,"TB,%08X,%c,1",(unsigned)ticket,fixture ? 'F' : 'S');
            extended=fixture;
        } else if (fixture && strcmp(line,expected)) {
            snprintf(expected,sizeof expected,"B80,%08X,1,10",(unsigned)ticket);
            extended=true;
        }
        if (state!=Armed || strcmp(line,expected) || seq>=(station || fixture ? 1 : 5) ||
            (station && now-sampled>6) ||
            now-armedAt<600 || (seq && now-lastBlock<1500) || now-lastHeart>120) {
            stop(now,4);
            return;
        }
        if (diff(raw,origin)>12 || diff(raw,origin)<-12) { stop(now,5); return; }
        startPulse(now);
    }
    void startPulse(uint32_t now) {
        ++seq;
        origin=raw;
        start=lastBlock=now;
        steps=0;
        state=Pulse;
        io.drive(custom ? (percent*255+50)/100 : fixture ? 204 : 89);
        due=now+28;
    }
    bool mayStep(uint32_t now) {
        // At an ideal 400 half steps/rev, step 99 rounds to 1014 counts and step 100 to 1024.
        if (quarter) return steps<partLimit() && sense*diff(raw,home)<target();
        if (steps<8) return true;
        if (!extended || steps>=10 || now-sampled>6) return false;
        int delta=diff(raw,origin);
        int moved=delta<0 ? -delta : delta;
        // Keep headroom below the 136-count trip. Do not extend a stall or reversal.
        if (steps==8) {
            atEight=delta;
            return moved>=34 && moved<=112;
        }
        return moved<=120 && (delta-atEight)*atEight>0;
    }
    void finishPart(uint32_t now) {
        int net=diff(raw,home), delta=diff(raw,origin);
        // Measured after release. A jam, recoil or direction change ends the entire attempt.
        if (!sense || sense*beforeRelease<34 || sense*delta<34 || sense*(net-lastNet)<34) {
            stop(now,6);
            return;
        }
        totalSteps+=steps;
        lastNet=net;
        char msg[72];
        snprintf(msg,sizeof msg,"%s,L,%08X,PART,%d,%d,%d",profile(),(unsigned)ticket,seq,totalSteps,net);
        io.send(msg);
        if (sense*net>=nearTarget() && sense*net<=target()+34) {
            snprintf(msg,sizeof msg,"%s,L,%08X,OK,1,%d",profile(),(unsigned)ticket,net);
            io.send(msg);
            stop(now,0);
        } else if (totalSteps>=stepLimit || seq>=13) stop(now,7);
        else {
            state=Pause;
            origin=raw;
            pausedAt=now;
        }
    }
public:
    enum Profile { Spool, Fixture, Quarter, Station };
    bool active() const { return live(); }
    Guard(IO &port,uint32_t seed,Profile mode) :
        io(port), station(mode==Station), fixture(mode==Fixture), quarter(mode==Quarter), ticket(seed) {}
    Guard(IO &port,uint32_t seed,bool guardedFixture=false) :
        Guard(port,seed,guardedFixture ? Fixture : Spool) {}
    void receive(char c,uint32_t now) {
        if (discard) { if (c=='\n') discard=false; return; }
        if (c=='\n') {
            line[len]=0;
            if (len) parse(now);
            len=0;
        } else if (c!='\r') {
            if (c<' ' || c>'~' || len>=sizeof(line)-1) {
                len=0; discard=true;
                if (live()) stop(now,4);
            } else line[len++]=c;
        }
    }
    void sample(int value,uint32_t now) {
        guard(now);
        bool wasValid=raw>=0;
        raw=value;
        sampled=now;
        if (value<0 || value>=4096) {
            raw=-1;
            if (station && state==Idle) {
                if (wasValid) stop(now,0);
                return;
            }
            if (state!=Fault) stop(now,1);
            return;
        }
        if (!live()) return;
        int dist=diff(raw,origin);
        int limit=state==Armed || state==Pause ? 12 : 136;
        if (dist>limit || dist< -limit) { stop(now,5); return; }
        if (quarter && seq) {
            int net=diff(raw,home);
            if (!sense && (net>12 || net< -12)) sense=net>0 ? 1 : -1;
            if (sense*net>target()+34 || sense*dist< -12) stop(now,5);
        }
    }
    void tick(uint32_t now) {
        guard(now);
        if (state==Pulse && (int32_t)(now-due)>=0) {
            if ((quarter || station) && now-sampled>6) { stop(now,1); return; }
            if (mayStep(now)) {
                io.step(direction);
                steps++;
                due=now+16;
            } else {
                beforeRelease=diff(raw,origin);
                io.drive(0);
                state=Settle;
                due=now+65;
            }
        }
        if (state==Settle && (int32_t)(now-due)>=0) {
            if (quarter) {
                if (now-sampled>6) stop(now,1);
                else finishPart(now);
                return;
            }
            int delta=diff(raw,origin);
            if (fixture || station) {
                char trace[72];
                if (extended || station)
                    snprintf(trace,sizeof trace,"%s,L,%08X,TRACE,%d,%d,%d,%d",profile(),(unsigned)ticket,seq,beforeRelease,delta,steps);
                else
                    snprintf(trace,sizeof trace,"G8,L,%08X,TRACE,%d,%d,%d",(unsigned)ticket,seq,beforeRelease,delta);
                io.send(trace);
                // Do not count a displacement that happened only after the bridge was released.
                if ((beforeRelease>-34 && beforeRelease<34) || beforeRelease*delta<=0) {
                    stop(now,6);
                    return;
                }
            }
            int moved=delta<0 ? -delta : delta;
            if (moved<34 || moved>136 || (observed && observed*delta<=0) || travel+moved>500) {
                stop(now,6);
                return;
            }
            travel+=moved;
            observed=delta;
            origin=raw;
            state=Armed;
            char msg[64];
            snprintf(msg,sizeof msg,"%s,L,%08X,OK,%d,%d",profile(),(unsigned)ticket,seq,delta);
            io.send(msg);
            if (station || fixture || seq==5) stop(now,0);
        }
        if (now-lastReport>=100) report(now);
    }
};
}
