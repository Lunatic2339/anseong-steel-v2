#pragma once
#include <stdint.h>
#include <stdio.h>
#include <string.h>

// USB only. G7 is for an unloaded spool. G8 is a single stroke on a guarded test fixture.
// G9 measures a quarter turn on an unloaded spool in separately verified short pulses.
// Bench only. T holds the last phase under a live operator lease, never rewinds.
namespace guardbench {
struct IO {
    virtual bool driveReady() const { return true; }
    virtual void drive(uint8_t pwm) = 0;
    virtual void step(int dir) = 0;
    virtual void send(const char *line) = 0;
};
class Guard {
    enum State { Idle, Armed, Pulse, Holding, Settle, Pause, Fault } state = Idle;
    IO &io;
    const bool station;
    const char hand;
    int encoderSign;
    bool fixture, quarter;
    bool custom=false, single=false;
    // Explicit right-only unloaded check. Never entered by sensor failure.
    bool motorOnly=false, coolOff=false;
    uint32_t stoppedAt=0;
    // On this left R7, all three successful 7.2 degree tests with DIR -1 increased RAW.
    // One 30-degree trial only. 4096 * 30 / 360 = 341.33 encoder counts.
    static constexpr int goal=341, lower=336, upper=351, maxSteps=36;
    int highWater=0, checkpoint=0, arrival=0;
    int progress() const { return encoderSign*direction*diff(raw,home); }
    bool atGoal(int signedCounts) const {
        int moved=encoderSign*direction*signedCounts;
        return moved>=lower && moved<=upper;
    }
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
        if (motorOnly) {
            snprintf(msg,sizeof msg,"GT,R,%08X,%s,%d,%d,%d,%d",(unsigned)ticket,
                     state==Armed ? "OARM":"OPULSE",direction,stepLimit,percent,steps);
            io.send(msg);
            lastReport=now;
            return;
        }
        if (state==Holding) {
            snprintf(msg,sizeof msg,"GT,%c,%08X,HOLD,%d,%d,%d",hand,(unsigned)ticket,steps,arrival,diff(raw,home));
            io.send(msg);
            lastReport=now;
            return;
        }
        snprintf(msg,sizeof msg,"%s,%c,%08X,%s,%d",profile(),hand,(unsigned)ticket,
            state==Fault ? "ERR" : state==Idle ? (station && raw<0 ? "WAIT" : "IDLE") : state==Armed ? "ARM" : "BUSY",
            state==Fault ? error : raw);
        io.send(msg);
        if (station && state==Idle) {
            snprintf(msg,sizeof msg,"TCAP,%c,%08X,4,100,100",hand,(unsigned)ticket);
            io.send(msg);
            if (hand=='R' && io.driveReady()) {
                snprintf(msg,sizeof msg,"OCAP,R,%08X,1,100,100",(unsigned)ticket);
                io.send(msg);
            }
            if (hand=='R')
                snprintf(msg,sizeof msg,"T30,R,%08X,%d,%d,80,%d",(unsigned)ticket,goal,maxSteps,encoderSign);
            else
                snprintf(msg,sizeof msg,"T30,L,%08X,%d,%d,80",(unsigned)ticket,goal,maxSteps);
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
        if (motorOnly) { motorOnly=false; stoppedAt=now; coolOff=true; }
        if (station) {
            if (single && (state==Pulse || state==Holding) && code && code!=1 && raw>=0) {
                char msg[72];
                snprintf(msg,sizeof msg,"GT,%c,%08X,HALT,%d,%d",hand,(unsigned)ticket,steps,diff(raw,home));
                io.send(msg);
            }
            single=fixture=quarter=extended=custom=false;
            if (hand=='R' && (code==1 || code==5 || code==9 || code==10)) encoderSign=0;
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
        if (motorOnly) {
            if (!io.driveReady() || now-sampled>25) stop(now,1);
            else if (now-lastHeart>=150 || now-armedAt>=3100) stop(now,2);
            // 28 ms to energize, 16 ms per half step. Bound the run even if the loop stalls.
            else if (state==Pulse && now-start>=40u+20u*stepLimit) stop(now,3);
            return;
        }
        if (now-sampled>25 || raw<0 || (state==Holding && now-sampled>10)) stop(now,1);
        else if (now-lastHeart>=220 || now-armedAt>=30000) stop(now,2);
        else if (state==Pulse && now-start>(single ? 720u : 220u)) stop(now,3);
        else if (state==Pause && now-pausedAt>600) stop(now,2);
    }
    void parse(uint32_t now) {
        guard(now);
        if (!strcmp(line,"X")) { stop(now,0); return; }
        // The new right station never accepts a legacy left command, even with the same ticket.
        if (hand=='R') {
            if (strncmp(line,"R,",2)) { if (live()) stop(now,4); return; }
            memmove(line,line+2,strlen(line+2)+1);
        }
        char expected[40];
        if (hand=='R' && state==Idle && !strncmp(line,"OA,",3)) {
            if (!io.driveReady() || now-sampled>25 || (coolOff && now-stoppedAt<1500)) return;
            for (int d=-1;d<=1;d+=2) {
                snprintf(expected,sizeof expected,"OA,%08X,%d,",(unsigned)ticket,d);
                size_t n=strlen(expected);
                unsigned count=0, power=0;
                if (strncmp(line,expected,n) || sscanf(line+n,"%3u,%3u",&count,&power)!=2 ||
                    !count || count>100 || !power || power>100) continue;
                snprintf(expected+n,sizeof expected-n,"%u,%u",count,power);
                if (strcmp(line,expected)) continue;
                motorOnly=true; stepLimit=(int)count; percent=(int)power; direction=d;
                lastHeart=armedAt=now; seq=steps=0; state=Armed;
                report(now);
                return;
            }
            return;
        }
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
                        snprintf(expected,sizeof expected,"TA,%08X,T,%d,",(unsigned)ticket,d);
                        bool turn=strncmp(line,expected,strlen(expected))==0;
                        if (turn && !encoderSign) continue;
                        if (!turn) snprintf(expected,sizeof expected,"TA,%08X,C,%d,",(unsigned)ticket,d);
                        size_t n=strlen(expected);
                        unsigned count=0, power=0;
                        if (strncmp(line,expected,n) || sscanf(line+n,"%3u,%3u",&count,&power)!=2 ||
                            (turn ? count!=goal : count<4 || count>100) || power<1 || power>100) continue;
                        snprintf(expected+n,sizeof expected-n,turn ? "%u,%u,80" : "%u,%u",count,power);
                        if (strcmp(line,expected)) continue;
                        single=turn;
                        custom=quarter=!turn;
                        fixture=false;
                        stepLimit=turn ? maxSteps : (int)count;
                        percent=(int)power;
                    } else {
                        custom=single=false;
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
        if (motorOnly) {
            snprintf(expected,sizeof expected,"OB,%08X,%d,%d,%d",(unsigned)ticket,direction,stepLimit,percent);
            if (strcmp(line,expected) || state!=Armed || now-armedAt<600 || now-lastHeart>100) {
                stop(now,4); return;
            }
            startPulse(now);
            return;
        }
        if (single) {
            if (state==Holding) {
                snprintf(expected,sizeof expected,"TR,%08X",(unsigned)ticket);
                if (strcmp(line,expected)) { stop(now,4); return; }
                beforeRelease=diff(raw,home);
                io.drive(0);
                state=Settle;
                due=now+65;
                return;
            }
            snprintf(expected,sizeof expected,"TB,%08X,T,%d,%d,%d,80,1",(unsigned)ticket,direction,goal,percent);
            if (strcmp(line,expected) || state!=Armed || seq || now-armedAt<600 ||
                now-lastHeart>120 || now-sampled>6) { stop(now,4); return; }
            if (diff(raw,origin)>12 || diff(raw,origin)<-12) { stop(now,5); return; }
            highWater=checkpoint=0;
            home=raw;
            startPulse(now);
            return;
        }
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
        io.drive((single || custom || motorOnly) ? (percent*255+50)/100 : fixture ? 204 : 89);
        due=now+28;
    }
    bool mayStep(uint32_t now) {
        if (single) return steps<maxSteps && progress()<lower;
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
    void finishSingle(uint32_t now) {
        int after=diff(raw,home);
        char msg[72];
        snprintf(msg,sizeof msg,"GT,%c,%08X,TURN,%d,%d,%d",hand,(unsigned)ticket,steps,beforeRelease,after);
        io.send(msg);
        // A release can unwind the spool. Confirm the measured arrival, log rebound separately.
        if (!atGoal(arrival)) { stop(now,7); return; }
        snprintf(msg,sizeof msg,"GT,%c,%08X,OK,1,%d",hand,(unsigned)ticket,arrival);
        io.send(msg);
        stop(now,0);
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
        snprintf(msg,sizeof msg,"%s,%c,%08X,PART,%d,%d,%d",profile(),hand,(unsigned)ticket,seq,totalSteps,net);
        io.send(msg);
        if (sense*net>=nearTarget() && sense*net<=target()+34) {
            if (hand=='R' && custom && totalSteps<=8) encoderSign=direction*sense;
            snprintf(msg,sizeof msg,"%s,%c,%08X,OK,1,%d",profile(),hand,(unsigned)ticket,net);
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
    enum Profile { Spool, Fixture, Quarter, Station, RightStation };
    bool active() const { return live(); }
    Guard(IO &port,uint32_t seed,Profile mode) :
        io(port), station(mode==Station || mode==RightStation), hand(mode==RightStation ? 'R':'L'),
        encoderSign(mode==RightStation ? 0 : -1), fixture(mode==Fixture), quarter(mode==Quarter), ticket(seed) {}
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
        if (motorOnly) {
            if (value<0 || value>=4096) { raw=-1; encoderSign=0; }
            return;
        }
        if (value<0 || value>=4096) {
            raw=-1;
            if (hand=='R') encoderSign=0;
            if (station && state==Idle) {
                if (wasValid) stop(now,0);
                return;
            }
            if (state!=Fault) stop(now,1);
            return;
        }
        if (!live()) return;
        if (state==Holding) {
            if (progress()<goal-34 || progress()>goal+34) stop(now,8);
            return;
        }
        if (single && state==Settle) return; // Bridge already off. Measure rebound without any retry.
        if (single && state==Pulse) {
            int moved=progress();
            if (moved< -12 || moved<highWater-34) { stop(now,9); return; }
            if (moved>upper || moved>steps*11+34) { stop(now,10); return; }
            if (moved>highWater) highWater=moved;
            return;
        }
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
            if (motorOnly) {
                if (steps<stepLimit) {
                    io.step(direction); ++steps; due=now+16;
                } else {
                    io.drive(0);
                    char msg[56];
                    snprintf(msg,sizeof msg,"GT,R,%08X,ODONE,%d,%d,%d,%d",(unsigned)ticket,
                             direction,stepLimit,percent,steps);
                    io.send(msg);
                    stop(now,0);
                }
                return;
            }
            if ((quarter || station) && now-sampled>6) { stop(now,1); return; }
            if (single && steps && steps%8==0 && progress()<lower) {
                // Verify forward travel without dropping coil drive between blocks.
                if (progress()-checkpoint<34) { stop(now,6); return; }
                checkpoint=progress();
            }
            if (mayStep(now)) {
                io.step(direction);
                steps++;
                due=now+(single && (steps<=4 || progress()>290) ? 22 : 16);
            } else if (single) {
                arrival=diff(raw,home);
                if (!atGoal(arrival)) { stop(now,7); return; }
                // No more steps or active take-up, even when an external load moves the shaft.
                state=Holding;
                io.drive(204);
                report(now);
            } else {
                beforeRelease=diff(raw,origin);
                io.drive(0);
                state=Settle;
                due=now+65;
            }
        }
        if (state==Settle && (int32_t)(now-due)>=0) {
            if (single) {
                if (now-sampled>6) stop(now,1);
                else finishSingle(now);
                return;
            }
            if (quarter) {
                if (now-sampled>6) stop(now,1);
                else finishPart(now);
                return;
            }
            int delta=diff(raw,origin);
            if (fixture || station) {
                char trace[72];
                if (extended || station)
                    snprintf(trace,sizeof trace,"%s,%c,%08X,TRACE,%d,%d,%d,%d",profile(),hand,(unsigned)ticket,seq,beforeRelease,delta,steps);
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
            if (hand=='R' && !fixture && steps==8) encoderSign=direction*(delta>0 ? 1 : -1);
            snprintf(msg,sizeof msg,"%s,%c,%08X,OK,%d,%d",profile(),hand,(unsigned)ticket,seq,delta);
            io.send(msg);
            if (station || fixture || seq==5) stop(now,0);
        }
        if (now-lastReport>=100) report(now);
    }
};
}
