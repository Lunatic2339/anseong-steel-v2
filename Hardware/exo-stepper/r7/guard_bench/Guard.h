#pragma once
#include <stdint.h>
#include <stdio.h>
#include <string.h>

// USB only. G7 is for an unloaded spool. G8 is a single stroke on a guarded test fixture.
// Neither profile supports wear, continuous torque, following or manual jog.
namespace guardbench {
struct IO {
    virtual void drive(uint8_t pwm) = 0;
    virtual void step(int dir) = 0;
    virtual void send(const char *line) = 0;
};
class Guard {
    enum State { Idle, Armed, Pulse, Settle, Fault } state = Idle;
    IO &io;
    const bool fixture;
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
        snprintf(msg,sizeof msg,"%s,L,%08X,%s,%d",fixture ? "G8" : "G7",(unsigned)ticket,
            state==Fault ? "ERR" : state==Idle ? "IDLE" : state==Armed ? "ARM" : "BUSY",
            state==Fault ? error : raw);
        io.send(msg);
        // Separate capability line keeps the original G8 status and 8-step command intact.
        if (fixture && state==Idle) {
            snprintf(msg,sizeof msg,"CAP80,L,%08X,10",(unsigned)ticket);
            io.send(msg);
        }
        lastReport=now;
    }
    void stop(uint32_t now,int code) {
        io.drive(0);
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
    }
    void parse(uint32_t now) {
        guard(now);
        if (!strcmp(line,"X")) { stop(now,0); return; }
        char expected[40];
        if (state==Idle && raw>=0 && now-sampled<=25) {
            for (int d=-1;d<=1;d+=2) {
                snprintf(expected,sizeof expected,fixture ? "ARM80,%08X,%d" : "ARM,%08X,%d",(unsigned)ticket,d);
                if (strcmp(line,expected)) continue;
                direction=d;
                lastHeart=armedAt=now;
                seq=observed=travel=0;
                origin=raw;
                state=Armed;
                report(now);
                return;
            }
        }
        if (!live()) return;
        snprintf(expected,sizeof expected,"H,%08X",(unsigned)ticket);
        if (!strcmp(line,expected)) { lastHeart=now; return; }
        snprintf(expected,sizeof expected,fixture ? "B80,%08X,%d" : "B,%08X,%d",(unsigned)ticket,seq+1);
        extended=false;
        if (fixture && strcmp(line,expected)) {
            snprintf(expected,sizeof expected,"B80,%08X,1,10",(unsigned)ticket);
            extended=true;
        }
        if (state!=Armed || strcmp(line,expected) || seq>=(fixture ? 1 : 5) ||
            now-armedAt<600 || (seq && now-lastBlock<1500) || now-lastHeart>120) {
            stop(now,4);
            return;
        }
        if (diff(raw,origin)>12 || diff(raw,origin)<-12) { stop(now,5); return; }
        ++seq;
        origin=raw;
        start=lastBlock=now;
        steps=0;
        state=Pulse;
        io.drive(fixture ? 204 : 89);
        due=now+28;
    }
    bool mayStep(uint32_t now) {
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
public:
    Guard(IO &port,uint32_t seed,bool guardedFixture=false) : io(port), fixture(guardedFixture), ticket(seed) {}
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
        raw=value;
        sampled=now;
        if (value<0 || value>=4096) {
            raw=-1;
            if (state!=Fault) stop(now,1);
            return;
        }
        if (!live()) return;
        int dist=diff(raw,origin);
        int limit=state==Armed ? 12 : 136;
        if (dist>limit || dist< -limit) stop(now,5);
    }
    void tick(uint32_t now) {
        guard(now);
        if (state==Pulse && (int32_t)(now-due)>=0) {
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
            int delta=diff(raw,origin);
            if (fixture) {
                char trace[72];
                if (extended)
                    snprintf(trace,sizeof trace,"G8,L,%08X,TRACE,%d,%d,%d,%d",(unsigned)ticket,seq,beforeRelease,delta,steps);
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
            snprintf(msg,sizeof msg,"%s,L,%08X,OK,%d,%d",fixture ? "G8" : "G7",(unsigned)ticket,seq,delta);
            io.send(msg);
            if (fixture || seq==5) stop(now,0);
        }
        if (now-lastReport>=100) report(now);
    }
};
}
