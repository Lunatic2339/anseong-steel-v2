#include "../guard_bench/Guard.h"
#include <cassert>
#include <string>
#include <iostream>
#include <winsock2.h>
#include <windows.h>
#pragma comment(lib,"Ws2_32.lib")

// Same state machine as the USB sketch. One half step moves the fake encoder by ~0.88 degrees.
struct Rig : guardbench::IO {
    guardbench::Guard guard;
    bool enable=false, stuck=false, legacy=false, exactPitch=false, inverted=false;
    int current=0, holdChanges=0;
    int angle=4060, steps=0, pulses=0, peak=0;
    uint32_t now=0;
    std::string output;
    explicit Rig(bool fixture=false) : guard(*this,0x1234ABCD,fixture) { guard.sample(angle,0); }
    explicit Rig(guardbench::Guard::Profile profile, int initial=4060) : guard(*this,0x1234ABCD,profile),angle(initial) { guard.sample(angle,0); }
    bool readyForOutput=true;
    bool driveReady() const override { return readyForOutput; }
    void drive(uint8_t duty) override {
        if (duty && !enable) ++pulses;
        if (enable && duty==204) ++holdChanges;
        current=duty;
        if (duty>peak) peak=duty;
        enable=duty!=0;
    }
    void step(int dir) override {
        assert(enable);
        if (!stuck) {
            int pitch=exactPitch ? ((steps+1)*4096+200)/400-(steps*4096+200)/400 : 10;
            angle=(angle+4096+(inverted ? -dir : dir)*pitch)&4095;
        }
        ++steps;
    }
    void send(const char *line) override {
        if (!legacy || strncmp(line,"CAP80,",6)) output+=std::string(line)+"\n";
    }
    void command(std::string line) { for (char c : line+"\n") guard.receive(c,now); }
    void run(int duration,bool heart=true) {
        for (int i=0; i<duration; i++) {
            ++now;
            guard.sample(angle,now);
            if (heart && now%60==0) command("H,1234ABCD");
            guard.tick(now);
        }
    }
    void ready() { command("ARM,1234ABCD,1"); run(800); }
    void rightRun(int duration,const std::string &ticket) {
        for (int i=0;i<duration;i++) {
            if (i%60==0) command("R,H,"+ticket);
            run(1,false);
        }
    }
    void rightCalibrate() {
        command("R,TA,1234ABCD,S,-1"); rightRun(800,"1234ABCD");
        command("R,TB,1234ABCD,S,1"); rightRun(400,"1234ABCD");
        check("GT,R,1234ABCD,OK,1,");
        check(std::string("T30,R,B06C2586,341,36,80,")+(inverted ? "-1" : "1"));
        assert(steps==8 && pulses==1);
    }
    void turn(int power=100,int dir=-1,bool reverseSensor=true) {
        inverted=reverseSensor; exactPitch=true;
        auto args="1234ABCD,T,"+std::to_string(dir)+",341,"+std::to_string(power)+",80";
        command("TA,"+args); run(800); assert(!enable);
        command("TB,"+args+",1");
    }
    void quarterPulse(int dir=1) {
        command("ARM90,1234ABCD,"+std::to_string(dir)); run(800); command("B90,1234ABCD,1");
    }
    void fixturePulse() { command("ARM80,1234ABCD,1"); run(800); command("B80,1234ABCD,1"); }
    void extendedPulse(std::string steps="10",int dir=1) {
        command("ARM80,1234ABCD,"+std::to_string(dir)); run(800); command("B80,1234ABCD,1,"+steps);
    }
    void check(const std::string &needle) {
        if (enable || output.find(needle)==std::string::npos) std::cerr<<"Expected "<<needle<<"\n"<<output;
        assert(!enable && output.find(needle)!=std::string::npos);
    }
};

void tests() {
    constexpr auto station=guardbench::Guard::Station;
    constexpr auto right=guardbench::Guard::RightStation;
    {
        Rig blind(right,-1); blind.stuck=true; blind.run(110,false);
        blind.check("GT,R,1234ABCD,WAIT,-1");
        blind.check("OCAP,R,1234ABCD,1,100,100");
        for (auto cmd : {"R,TA,1234ABCD,S,-1","R,TA,1234ABCD,T,-1,341,80,80","R,OA,1234ABCD,-1,0",
                         "R,OA,1234ABCD,-1,35","R,OA,1234ABCD,0,10,35","R,OA,1234ABCD,-1,10,035",
                         "R,OA,1234ABCD,-1,0,35","R,OA,1234ABCD,-1,101,35","R,OA,1234ABCD,1,1,0",
                         "R,OA,1234ABCD,1,90,101","R,OA,1234ABCD,1,01,1","R,OA,1234ABCD,-1,8,35,1",
                         "OA,1234ABCD,-1,8,35","R,OB,1234ABCD,-1,8,35"}) {
            blind.command(cmd); assert(!blind.guard.active() && !blind.enable);
        }
        blind.command("R,OA,1234ABCD,-1,8,35"); blind.rightRun(750,"1234ABCD");
        blind.check("OARM,-1,8,35,0");
        blind.command("R,OB,1234ABCD,-1,8,35"); blind.rightRun(300,"1234ABCD");
        blind.check("GT,R,1234ABCD,ODONE,-1,8,35,8");
        blind.check("GT,R,B06C2586,WAIT,-1");
        assert(blind.steps==8 && blind.pulses==1 && blind.peak==89 && !blind.holdChanges);
        assert(blind.output.find(",OK,")==std::string::npos);
        blind.command("R,OA,B06C2586,1,100,100"); assert(!blind.guard.active());
        blind.run(1600,false); blind.command("R,OA,1234ABCD,-1,8,35"); assert(!blind.guard.active());
        blind.command("R,OA,B06C2586,1,100,100"); blind.rightRun(750,"B06C2586");
        blind.command("R,OB,B06C2586,1,100,100"); blind.rightRun(50,"B06C2586");
        assert(blind.enable && blind.current==255); blind.command("X"); blind.run(300,false);
        assert(!blind.enable && blind.steps==10 && blind.pulses==2);
        Rig noDrive(right,-1); noDrive.readyForOutput=false; noDrive.run(110,false);
        noDrive.command("R,OA,1234ABCD,-1,8,35");
        assert(!noDrive.guard.active() && noDrive.output.find("OCAP")==std::string::npos);
        Rig leftOnly(station,-1); leftOnly.run(110,false); leftOnly.command("OA,1234ABCD,-1,8,35");
        assert(!leftOnly.guard.active() && leftOnly.output.find("OCAP")==std::string::npos);
        for(int i=0;i<6;++i) {
            Rig r(right,-1); r.stuck=true; r.command("R,OA,1234ABCD,1,100,1");
            if (i==0) r.command("R,OB,1234ABCD,1,100,1");
            else if (i==1) r.rightRun(3150,"1234ABCD");
            else {
                r.rightRun(750,"1234ABCD");
                if (i==2) r.command("R,OB,1234ABCD,1,100,100");
                else {
                    r.command("R,OB,1234ABCD,1,100,1"); assert(r.enable && r.current==3);
                    if (i==3) r.run(155,false);
                    if (i==4) { r.now+=30; r.guard.tick(r.now); }
                    if (i==5) r.command("R,OB,1234ABCD,1,100,1");
                }
            }
            assert(!r.enable && r.pulses==(i>=3 ? 1 : 0) && r.output.find("ODONE")==std::string::npos);
        }
        for(int n=1;n<=100;n++) for(int d : {-1,1}) {
            Rig r(right,-1); r.stuck=true;
            const int power=101-n;
            std::string args=std::to_string(d)+","+std::to_string(n)+","+std::to_string(power);
            r.command("R,OA,1234ABCD,"+args); r.rightRun(750,"1234ABCD");
            assert(!r.enable && !r.steps);
            r.command("R,OB,1234ABCD,"+args); r.rightRun(65+16*n,"1234ABCD");
            r.check("GT,R,1234ABCD,ODONE,"+args+","+std::to_string(n)+"\n");
            assert(!r.guard.active() && r.steps==n && r.pulses==1 && r.peak==(power*255+50)/100);
        }
        for (auto altered : {"1,99,35","-1,100,35","1,100,36"}) {
            Rig r(right,-1); r.command("R,OA,1234ABCD,1,100,35"); r.rightRun(750,"1234ABCD");
            r.command(std::string("R,OB,1234ABCD,")+altered);
            r.check("ERR,4"); assert(!r.pulses);
        }
        Rig lostBeat(right,-1); lostBeat.stuck=true; lostBeat.command("R,OA,1234ABCD,1,100,100");
        lostBeat.rightRun(750,"1234ABCD"); lostBeat.command("R,OB,1234ABCD,1,100,100");
        lostBeat.rightRun(800,"1234ABCD"); lostBeat.run(155,false);
        lostBeat.check("ERR,2"); assert(lostBeat.steps>40 && lostBeat.steps<65);
        std::cout<<"PASS: 200 unloaded right strokes, no sensor, angle/PWM bounds, release, watchdogs, duplicate, cooldown\n";
    }
    Rig opposite(right); opposite.run(105,false);
    opposite.check("T30,R,1234ABCD,341,36,80,0");
    opposite.command("TA,1234ABCD,S,-1"); opposite.run(800);
    opposite.command("TB,1234ABCD,S,1"); opposite.run(400);
    assert(opposite.pulses==0 && opposite.output.find(",ARM,")==std::string::npos);
    opposite.command("R,TA,1234ABCD,T,-1,341,100,80"); opposite.rightRun(800,"1234ABCD");
    opposite.command("R,TB,1234ABCD,T,-1,341,100,80,1"); assert(!opposite.pulses);
    Rig left(station); left.command("R,TA,1234ABCD,S,1"); left.run(800);
    left.command("R,TB,1234ABCD,S,1"); assert(!left.pulses);
    for(bool flipped : {false,true}) for(int dir : {-1,1}) {
        Rig t(right); t.inverted=flipped; t.exactPitch=true;
        t.rightCalibrate();
        auto args="B06C2586,T,"+std::to_string(dir)+",341,70,80";
        t.command("R,TA,"+args); t.rightRun(800,"B06C2586");
        t.command("R,TB,"+args+",1"); t.rightRun(900,"B06C2586");
        assert(t.steps==41 && t.current==204 && t.pulses==2);
        t.command("R,TR,B06C2586"); t.run(90,false);
        t.check("GT,R,B06C2586,OK,1,"+std::to_string((flipped ? -1:1)*dir*338));
        assert(t.output.find(",L,")==std::string::npos);
        t.guard.sample(-1,t.now); t.run(200,false);
        t.check(",341,36,80,0");
    }
    Rig cancelRight(right); cancelRight.command("R,TA,1234ABCD,F,-1"); cancelRight.rightRun(800,"1234ABCD");
    cancelRight.command("R,TB,1234ABCD,F,1"); cancelRight.rightRun(52,"1234ABCD");
    assert(cancelRight.enable); cancelRight.command("X"); assert(!cancelRight.enable);
    std::cout<<"PASS: R/L command isolation, right encoder calibration both signs, hold, sensor loss, stop\n";
    for (int dir : {-1,1}) for (int power : {1,35,80,100}) {
        Rig t(station); t.run(110); t.check("T30,L,1234ABCD,341,36,80");
        t.turn(power,dir);
        assert(t.current==(power*255+50)/100); t.run(700);
        assert(t.current==204 && t.steps==33 && t.pulses==1 && t.holdChanges==1);
        assert(t.output.find(",HOLD,33,"+std::to_string(-338*dir))!=std::string::npos);
        t.angle=(t.angle+4096+dir*16)&4095; t.run(6300);
        assert(t.steps==33 && t.current==204 && t.pulses==1);
        t.command("TR,1234ABCD"); assert(!t.enable);
        t.angle=4060; t.run(100);
        t.check(",TURN,33,"+std::to_string(-322*dir)+",0");
        t.check(",OK,1,"+std::to_string(-338*dir));
        t.command("TB,1234ABCD,T,-1,341,100,80,1"); t.run(1000);
        assert(!t.enable && t.steps==33 && t.pulses==1);
    }
    Rig jam30(station); jam30.stuck=true; jam30.turn(); jam30.run(320);
    jam30.check("ERR,6"); assert(jam30.steps==8 && !jam30.holdChanges);
    Rig short30(station); short30.turn(); short30.run(490); short30.stuck=true; short30.run(300);
    short30.check("ERR,7"); assert(short30.steps==36 && !short30.holdChanges);
    Rig rev30(station); rev30.turn(100,1,false); rev30.run(180); rev30.check("ERR,9");
    Rig slip30(station); slip30.turn(); slip30.run(800); slip30.angle-=50; slip30.run(2);
    slip30.check("ERR,8"); assert(slip30.steps==33);
    Rig jump30(station); jump30.turn(); jump30.angle=(jump30.angle+400)&4095; jump30.run(1); jump30.check("ERR,10");
    Rig kill30(station); kill30.turn(); kill30.run(850); kill30.command("X"); assert(!kill30.enable);
    Rig limit30(station); limit30.turn(); limit30.run(29201); limit30.check("ERR,2");
    Rig sensor30(station); sensor30.turn(); sensor30.run(800); sensor30.guard.sample(-1,sensor30.now); sensor30.check("ERR,1");
    Rig loss30(station); loss30.turn(); loss30.run(900); loss30.run(225,false); loss30.check("ERR,2");
    Rig bad30(station); bad30.command("TA,1234ABCD,T,1,341,100,80"); bad30.run(800);
    bad30.command("TB,1234ABCD,T,1,341,100,81,1"); bad30.check("ERR,4"); assert(!bad30.pulses);
    std::cout<<"PASS: 30 deg continuous drive, 80% static hold, slip, release, recoil, stop, watchdog, jam, direction, timeout\n";
    for(int dir : {-1,1}) for(int count=4;count<=100;++count) for(int power : {1,35,80,100}) {
        Rig c(station); c.exactPitch=true; c.run(105); c.check("TCAP,L,1234ABCD,4,100,100");
        auto args="1234ABCD,C,"+std::to_string(dir)+","+std::to_string(count)+","+std::to_string(power);
        c.command("TA,"+args); c.run(800); assert(!c.pulses);
        for (int part=1;part<=(count+7)/8;++part) {
            c.command("TB,"+args+","+std::to_string(part)); c.run(530);
            assert(!c.enable && c.pulses==part && c.steps<=count);
        }
        c.check(",OK,1,"+std::to_string(dir*((count*4096+200)/400)));
        assert(c.steps==count && c.peak==(power*255+50)/100);
        c.command("TB,"+args+",1"); c.run(600); assert(!c.enable && c.steps==count);
    }
    for (std::string arg : {"3,35","101,35","8,0","8,101","8,-1","8,1.5","8,100X","8,010","8,1000"}) {
        Rig c(station); c.command("TA,1234ABCD,C,1,"+arg); c.run(800);
        c.command("TB,1234ABCD,C,1,8,100,1"); c.run(530);
        assert(!c.pulses && c.output.find(",ARM,")==std::string::npos);
    }
    for (std::string arg : {"1,8,99,1","1,9,100,1","-1,8,100,1","1,8,100,2"}) {
        Rig c(station); c.command("TA,1234ABCD,C,1,8,100"); c.run(800);
        c.command("TB,1234ABCD,C,"+arg); c.check("ERR,4"); assert(!c.pulses);
    }
    std::cout<<"PASS: 776 signed custom strokes, PWM 1/35/80/100, replay, input bounds and changed commands\n";
    Rig lock(station); lock.guard.sample(-1,0); lock.guard.tick(102); lock.check(",WAIT,-1");
    lock.command("TA,1234ABCD,F,1"); lock.command("TB,1234ABCD,F,1"); assert(!lock.pulses);
    Rig cross(station); cross.fixturePulse(); cross.run(500); assert(!cross.pulses);
    Rig mismatch(station); mismatch.command("TA,1234ABCD,S,1"); mismatch.run(800);
    mismatch.command("TB,1234ABCD,F,1"); mismatch.check("ERR,4"); assert(!mismatch.pulses);
    for (std::string mode : {"S","F","Q"}) {
        Rig bench(station); bench.exactPitch=mode=="Q";
        bench.command("TA,1234ABCD,"+mode+",-1"); bench.run(800);
        assert(!bench.pulses); bench.command("TB,1234ABCD,"+mode+",1"); bench.run(530);
        if (mode=="Q") for(int i=2;i<=13;i++) {
            bench.command("NEXT90,1234ABCD,"+std::to_string(i)); bench.run(530);
        }
        bench.check("GT,L,1234ABCD,OK,1,-"+std::string(mode=="Q" ? "1024" : mode=="F" ? "100" : "80"));
        assert(bench.peak==(mode=="F"?204:89));
        bench.command("TB,1234ABCD,"+mode+",1"); bench.run(100);
        assert(!bench.enable && bench.pulses==(mode=="Q"?13:1));
        Rig bad(station);
        bad.command("TA,1234ABCD,"+mode+",1"); bad.run(800); bad.command("TB,1234ABCD,"+mode+",1");
        bad.run(40); bad.guard.sample(-1,bad.now); bad.check("ERR,1");
        bad.run(600); assert(!bad.enable && bad.pulses==1);
    }
    std::cout<<"PASS: GT idle no magnet, mode isolation, 35/80/90, replay, disconnect under load\n";
    constexpr auto quarter=guardbench::Guard::Quarter;
    for (int dir : {-1,1}) {
        Rig ideal(quarter); ideal.exactPitch=true;
        ideal.quarterPulse(dir);
        for (int part=1;part<=13;++part) {
            if (part>1) ideal.command("NEXT90,1234ABCD,"+std::to_string(part));
            ideal.run(530);
        }
        ideal.check(",OK,1,"+std::to_string(1024*dir));
        assert(ideal.steps==100 && ideal.pulses==13);
        Rig turn(quarter); turn.quarterPulse(dir);
        for (int part=1;part<=13;++part) {
            if (part>1) turn.command("NEXT90,1234ABCD,"+std::to_string(part));
            turn.run(530);
            turn.check(",PART,"+std::to_string(part)+",");
            assert(turn.pulses==part && turn.steps<=100);
        }
        turn.check(",OK,1,"+std::to_string(1000*dir));
        turn.command("NEXT90,1234ABCD,14"); turn.run(600);
        assert(turn.steps==100 && !turn.enable && turn.peak==89);
    }
    Rig idle(quarter); idle.quarterPulse(); idle.run(1000); idle.check("ERR,2"); assert(idle.pulses==1);
    Rig replay(quarter); replay.quarterPulse(); replay.run(530); replay.command("B90,1234ABCD,1");
    replay.check("ERR,4"); assert(replay.pulses==1);
    Rig early(quarter); early.quarterPulse(); early.run(300); early.command("NEXT90,1234ABCD,2");
    early.check("ERR,4"); assert(early.pulses==1);
    Rig halt(quarter); halt.quarterPulse(); halt.run(530); halt.command("NEXT90,1234ABCD,2");
    halt.run(40); halt.command("X"); halt.run(500); assert(halt.steps==9 && !halt.enable);
    Rig drift(quarter); drift.quarterPulse(); drift.run(300); drift.angle+=13; drift.run(1); drift.check("ERR,5");
    Rig trace(quarter); trace.angle=2168; trace.run(100); trace.stuck=true; trace.quarterPulse(-1);
    trace.run(67); trace.angle=2110; trace.run(60); trace.angle=2201; trace.run(80);
    trace.check("ERR,5"); assert(trace.pulses==1 && trace.output.find(",OK,")==std::string::npos);
    Rig returned(quarter); returned.quarterPulse(); returned.run(164);
    returned.angle=4069; returned.run(200); returned.check("ERR,6"); assert(returned.pulses==1);
    Rig missing(quarter); missing.quarterPulse(); missing.run(48); missing.guard.sample(-1,missing.now); missing.check("ERR,1");
    Rig wrong(quarter); wrong.fixturePulse(); wrong.run(200); assert(!wrong.pulses);
    Rig unsafe(true); unsafe.quarterPulse(); unsafe.run(200); assert(!unsafe.pulses);
    std::cout<<"PASS: G9 signed quarter turn, wrap, 100-step cap, no queued pulse, recoil, sensor, USB, replay, profile isolation\n";
    Rig good;
    good.command("B,1234ABCD,1"); good.command("R,255,120"); assert(!good.enable);
    good.ready();
    for (int i=1;i<=5;++i) {
        good.command("B,1234ABCD,"+std::to_string(i)); good.run(1600);
        good.check(",OK,"+std::to_string(i)+",80");
    }
    good.command("B,1234ABCD,6"); good.run(50); assert(good.pulses==5 && good.steps==40);
    assert(good.peak==89);
    Rig old; old.fixturePulse(); old.run(400); assert(old.pulses==0);
    Rig locked(true); locked.ready(); locked.command("B,1234ABCD,1"); locked.run(400); assert(locked.pulses==0);
    Rig one(true); one.fixturePulse(); one.run(400);
    one.check(",TRACE,1,80,80"); one.check(",OK,1,80");
    one.command("B80,1234ABCD,2"); one.fixturePulse(); one.run(500);
    assert(one.pulses==1 && one.steps==8 && one.peak==204 && !one.enable);
    Rig longer(true); longer.run(110); longer.check("CAP80,L,1234ABCD,10");
    longer.extendedPulse(); longer.run(400); longer.check(",TRACE,1,100,100,10");
    longer.check(",OK,1,100"); assert(longer.peak==204 && longer.steps==10);
    longer.extendedPulse(); longer.run(400); assert(longer.pulses==1);
    Rig minus(true); minus.extendedPulse("10",-1); minus.run(400); minus.check(",TRACE,1,-100,-100,10");
    Rig nearLimit(true); nearLimit.extendedPulse(); nearLimit.run(150);
    nearLimit.angle=(4060+129)&4095; nearLimit.run(20); nearLimit.angle=(4060+86)&4095;
    nearLimit.run(180); nearLimit.check(",TRACE,1,129,86,8"); assert(nearLimit.steps==8);
    Rig ninth(true); ninth.extendedPulse(); ninth.run(160); ninth.angle=(4060+121)&4095;
    ninth.run(200); ninth.check(",TRACE,1,121,121,9"); assert(ninth.steps==9);
    Rig recoil(true); recoil.extendedPulse(); recoil.run(160); recoil.angle=(4060+77)&4095;
    recoil.run(200); recoil.check(",TRACE,1,77,77,9"); assert(recoil.steps==9);
    Rig staleAtEight(true); staleAtEight.extendedPulse(); staleAtEight.run(148);
    staleAtEight.now+=8; staleAtEight.guard.tick(staleAtEight.now); staleAtEight.run(200);
    assert(staleAtEight.steps==8 && !staleAtEight.enable);
    Rig jam(true); jam.stuck=true; jam.extendedPulse(); jam.run(400); jam.check("ERR,6"); assert(jam.steps==8);
    Rig invalid(true); invalid.extendedPulse("11"); invalid.run(400); invalid.check("ERR,4"); assert(!invalid.pulses);
    Rig hardLimit(true); hardLimit.extendedPulse(); hardLimit.run(160); hardLimit.angle=(4060+137)&4095;
    hardLimit.run(300); hardLimit.check("ERR,5"); assert(hardLimit.steps==9);
    std::cout<<"PASS: G8 extension 8/9/10, near-limit replay, stale, recoil, obstruction, hard limit, invalid length\n";
    Rig bounce(true); bounce.fixturePulse(); bounce.run(165); bounce.angle=4060; bounce.run(200);
    bounce.check(",TRACE,1,80,0"); bounce.check("ERR,6"); assert(bounce.output.find(",OK,")==std::string::npos);
    Rig pulled(true); pulled.stuck=true; pulled.fixturePulse(); pulled.run(165); pulled.angle=3990; pulled.run(200);
    pulled.check(",TRACE,1,0,-70"); pulled.check("ERR,6");
    Rig reversed(true); reversed.fixturePulse(); reversed.run(165); reversed.angle=3990; reversed.run(200);
    reversed.check(",TRACE,1,80,-70"); reversed.check("ERR,6");
    Rig cancel(true); cancel.fixturePulse(); cancel.run(55); cancel.command("X"); cancel.run(500);
    assert(!cancel.enable && cancel.steps==2 && cancel.pulses==1);
    Rig loss(true); loss.fixturePulse(); loss.run(350,false); loss.check("ERR,2");
    Rig over(true); over.fixturePulse(); over.angle=1000; over.run(20); over.check("ERR,5");
    std::cout<<"PASS: 35/80 isolation, PWM 204, one stroke, replay, rebound, pull, reversal, stop, link loss, jump\n";
    Rig stop; stop.ready(); stop.command("B,1234ABCD,1"); stop.run(55);
    stop.command("X"); stop.run(500); assert(!stop.enable && stop.steps==2);
    Rig stale; stale.ready(); stale.run(300,false); stale.command("B,1234ABCD,1"); stale.check("ERR,2"); assert(!stale.steps);
    Rig dup; dup.ready(); dup.command("B,1234ABCD,1"); dup.run(1600);
    dup.command("B,1234ABCD,1"); dup.check("ERR,4"); assert(dup.steps==8);
    Rig miss; miss.ready(); miss.command("B,1234ABCD,1"); miss.guard.sample(-1,miss.now); miss.check("ERR,1");
    Rig stalled; stalled.stuck=true; stalled.ready(); stalled.command("B,1234ABCD,1"); stalled.run(300); stalled.check("ERR,6");
    Rig jump; jump.ready(); jump.command("B,1234ABCD,1"); jump.angle=400; jump.run(50); jump.check("ERR,5");
    Rig reverse; reverse.command("ARM,1234ABCD,-1"); reverse.run(800); reverse.command("B,1234ABCD,1"); reverse.run(500);
    reverse.check(",OK,1,-80");
    Rig rate; rate.ready(); rate.command("B,1234ABCD,1"); rate.run(400); rate.command("B,1234ABCD,2"); rate.check("ERR,4");
    std::cout<<"PASS: arm, both directions, wrap, 5-event limit, stop, timeout, duplicate, sensor, jam, jump, spacing\n";
}

int main(int argc,char **argv) {
    if (argc==1) { tests(); return 0; }
    WSADATA data;
    assert(!WSAStartup(MAKEWORD(2,2),&data));
    SOCKET listener=socket(AF_INET,SOCK_STREAM,IPPROTO_TCP);
    sockaddr_in addr={}; addr.sin_family=AF_INET;
    addr.sin_addr.s_addr=htonl(INADDR_LOOPBACK); addr.sin_port=htons((u_short)atoi(argv[1]));
    if (bind(listener,(sockaddr*)&addr,sizeof addr) || listen(listener,1)) return 2;
    SOCKET client=accept(listener,nullptr,nullptr);
    if (client==INVALID_SOCKET) return 3;
    u_long async=1; ioctlsocket(client,FIONBIO,&async);
    BOOL yes=TRUE; setsockopt(client,IPPROTO_TCP,TCP_NODELAY,(char*)&yes,sizeof yes);
    std::string profile=argc>3 ? argv[3] : "";
    const bool right=profile.size()>1 && profile[0]=='R';
    if (right) profile.erase(0,1);
    const bool custom=profile=="C" && argc>5;
    const bool turn=profile=="T" && argc>5;
    const bool unloaded=right && profile=="O";
    const bool station=profile=="S" || profile=="F" || profile=="Q" || custom || turn || unloaded;
    const bool fixture=profile=="fixture" || profile=="F";
    const bool quarter=profile=="quarter" || profile=="Q";
    Rig rig(right ? guardbench::Guard::RightStation : station ? guardbench::Guard::Station : quarter ? guardbench::Guard::Quarter : fixture ? guardbench::Guard::Fixture : guardbench::Guard::Spool);
    rig.exactPitch=quarter || custom || turn;
    rig.inverted=turn && !right;
    if (turn && right) {
        rig.rightCalibrate();
        rig.output.clear(); rig.steps=rig.pulses=rig.peak=0;
    }
    const bool interrupted=argc>2 && std::string(argv[2])=="interrupt";
    const std::string mode=argc>2 ? argv[2] : "";
    const bool series=mode=="series" || mode=="legacy-series";
    rig.legacy=mode=="legacy" || mode=="legacy-series";
    rig.stuck=unloaded || mode=="jam";
    if (unloaded) rig.angle=-1;
    int arms=0, diagnostic=0;
    std::string request;
    auto start=GetTickCount64()-rig.now;
    diagnostic=rig.now/100;
    while (GetTickCount64()-start<50000) {
        rig.run((int)(GetTickCount64()-start)-rig.now,false);
        if (station && rig.now>=diagnostic*100) {
            rig.output+=(right ? "ASGT,R," : "ASGT,L,")+std::to_string(diagnostic++);
            rig.output+=unloaded ? (mode=="absent" ? ",400,1,1,2,-1,-1,-1,-1,NO_ACK,1\n" : ",400,1,1,0,87,0,128,0,FIELD_WEAK,1\n") :
                ",400,1,1,0,35,"+std::to_string(rig.angle)+",64,2000,MAG_OK,1\n";
        }
        char buf[128];
        int size=recv(client,buf,sizeof buf,0);
        if (!size || (size<0 && WSAGetLastError()!=WSAEWOULDBLOCK)) break;
        for(int i=0;i<size;i++) {
            if (buf[i]=='\n') {
                if (right && request!="X") {
                    if (request.compare(0,2,"R,")) return 8;
                    request.erase(0,2);
                }
                if (request.compare(0,3,"OA,")==0 || request.compare(0,3,"TA,")==0 || request.compare(0,4,"ARM,")==0 || request.compare(0,6,"ARM80,")==0 || request.compare(0,6,"ARM90,")==0) ++arms;
                request.clear();
            } else request+=buf[i];
            rig.guard.receive(buf[i],rig.now);
        }
        if (!rig.output.empty()) {
            int len=(int)rig.output.size();
            if(send(client,rig.output.c_str(),len,0)!=len) break;
            rig.output.clear();
        }
        Sleep(1);
    }
    closesocket(client); closesocket(listener); WSACleanup();
    std::cout<<"arms="<<arms<<" pulses="<<rig.pulses<<" steps="<<rig.steps<<" enabled="<<rig.enable<<" peak="<<rig.peak<<"\n";
    int peak=(custom || turn || (unloaded && argc>5)) ? (atoi(argv[5])*255+50)/100 : fixture?204:89;
    if(turn && !interrupted && !rig.stuck && peak<204) peak=204;
    if (arms!=(mode=="repeat" ? 5 : series ? 3 : 1) || rig.peak!=peak) return 5;
    if (unloaded) {
        int expected=argc>5 ? atoi(argv[4]) : 8;
        return rig.enable || rig.pulses!=1 || (interrupted ? rig.steps>=expected : rig.steps!=expected) ? 6 : 0;
    }
    if (interrupted) return rig.enable || rig.pulses!=1 || rig.steps>8 ? 6 : 0;
    if (turn) return rig.enable || rig.pulses!=arms || rig.steps!=(rig.stuck ? 8 : arms*33) ||
        rig.holdChanges!=(rig.stuck ? 0 : arms) ? 4 : 0;
    if (custom) {
        int count=atoi(argv[4]);
        if(rig.stuck && count>8) count=8;
        return rig.enable || rig.steps!=arms*count || rig.pulses!=arms*((count+7)/8) ? 4 : 0;
    }
    if (quarter) return rig.enable || rig.steps!=(rig.stuck ? 8 : arms*100) || rig.pulses!=(rig.stuck ? 1 : arms*13) ? 4 : 0;
    if (station) return rig.enable || rig.steps!=arms*(fixture && !rig.stuck ? 10 : 8) || rig.pulses!=arms ? 4 : 0;
    int expected=rig.stuck ? 8 : fixture ? arms*(rig.legacy ? 8 : 10) : 40;
    return rig.enable || rig.steps!=expected || rig.pulses!=(fixture ? arms : rig.stuck ? 1 : 5) ? 4 : 0;
}
