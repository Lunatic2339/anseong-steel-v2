#include "Preview.h"
#include <algorithm>
#include <cmath>
#include <cstdlib>
#include <fstream>
#include <iostream>
using namespace r8;

static int checks = 0;
void expect(bool ok, const char* name) {
    if (!ok) { std::cerr << "FAILED: " << name << "\n"; std::exit(1); }
    ++checks;
}

// Synthetic counts including multiple wraps, opposite encoder orientations and
// independent spans. No measurements of the physical rig are implied.
struct Rig {
    int sign;
    float guard, reach;
    Arm arm;
    uint64_t t = 0, pose = 0;
    float held = 0;
    Estimate out{};
    explicit Rig(Side side = Side::Right)
        : sign(side == Side::Left ? -1 : 1), guard(sign < 0 ? 280.f : 260.f),
          reach(sign < 0 ? 680.f : 730.f), arm(side, sign, 250) {}

    int raw(float cable) const {
        return (4040 + int(std::lround(sign*(cable-guard)*4096/250))) & 4095;
    }
    Sample sample(float hand, float cable, Phase phase = Phase::Play, bool ref = false) {
        if (t%20 == 0) { held = hand; pose = t; }
        return {t,pose,raw(cable),true,true,held,phase,ref};
    }
    Estimate send(Sample s) {
        out = arm.update(s);
        t += 5;
        return out;
    }
    void settle(float hand, float cable, int ms) {
        for (int i=0; i<ms; i+=5) send(sample(hand,cable));
    }
    void calibrate(float ratio = 1) {
        for (int i=0; i<240; i+=5) send(sample(reach,reach,Phase::Reach,true));
        for (int i=0; i<600; i+=5) {
            float d = (reach-guard)*i/600;
            send(sample(reach-d,reach-ratio*d,Phase::Guard));
        }
        for (int i=0; i<240; i+=5)
            send(sample(guard,reach-ratio*(reach-guard),Phase::Guard,true));
        if (ratio == 1) {
            settle(guard,guard,120);
            if (arm.next() != Phase::Play || !out.calibrated) {
                std::cerr << "bad test setup " << int(out.error) << "\n"; std::exit(1);
            }
        }
    }
    Sample event(Contact c, uint64_t id, float cable) {
        auto s = sample(guard,cable);
        s.contact = c; s.eventId = id; s.eventTime = t;
        return s;
    }
    void peak(Sample s) {
        send(s);
        settle(guard,guard,10);
    }
};

void events() {
    std::ifstream in("contacts.txt");
    int a, b, pairs=0;
    while (in >> a >> b) {
        ++pairs;
        for (Side side : {Side::Left, Side::Right}) {
            Rig r(side); r.calibrate();
            auto c = Contact(side == Side::Left ? a : b);
            r.peak(r.event(c,1,r.guard));
            expect(r.out.impact == (c == Contact::None ? 0.f : 1.f) && r.out.recoverMmS == 0,
                   "Unity to native peak on selected arm");
            r.settle(r.guard,r.guard,85);
            expect((r.out.impact > 0) == (c == Contact::Shield), "shield tail");
            r.settle(r.guard,r.guard,25);
            expect(!r.out.impact, "bounded duration");
        }
    }
    expect(pairs == 9, "game fixture count");
    Rig r; r.calibrate();
    r.peak(r.event(Contact::Shield,1,r.guard));
    expect(!r.out.impact, "reject right shield");
    r.peak(r.event(Contact::Strike,2,r.guard));
    expect(r.out.impact == 1, "first impact");
    r.settle(r.guard,r.guard,100);
    r.peak(r.event(Contact::Strike,3,r.guard));
    expect(!r.out.impact, "cooldown");
    r.settle(r.guard,r.guard,200);
    r.peak(r.event(Contact::Strike,3,r.guard));
    expect(!r.out.impact, "never replay");
    auto late = r.event(Contact::Strike,4,r.guard);
    late.eventTime -= 50;
    r.peak(late);
    expect(!r.out.impact, "discard delayed event");
    auto future = r.event(Contact::Strike,5,r.guard);
    future.eventTime++;
    r.peak(future);
    expect(!r.out.impact, "reject future event");
    r.peak(r.event(Contact::Strike,6,r.guard+20));
    r.settle(r.guard,r.guard,40);
    expect(!r.out.impact, "never take up slack for a missed cue");
    Rig act; act.calibrate();
    act.peak(act.event(Contact::Strike,1,act.guard));
    auto change=act.event(Contact::Strike,2,act.guard);
    change.pause=true;
    act.send(change);
    expect(act.out.calibrated && !act.out.impact && !act.out.recoverMmS,"pause during act transition");
    act.settle(act.guard,act.guard,300);
    act.peak(act.event(Contact::Strike,3,act.guard));
    expect(act.out.impact==1,"act two without recalibration when tracking stayed valid");
}

void faults() {
    Rig no;
    no.send(no.sample(no.guard,no.guard));
    expect(no.out.error == Error::Reference, "skipped calibration");
    Rig slip; slip.calibrate(.6f);
    expect(slip.out.error == Error::Reference, "invalid conversion");
    Rig reverse; reverse.calibrate(-1);
    expect(reverse.out.error == Error::Reference, "reversed spool");
    Rig loose; loose.calibrate(0);
    expect(loose.out.error == Error::Reference, "unresponsive encoder in calibration");
    Rig unstable;
    for (int i=0; i<800; i+=5)
        unstable.send(unstable.sample(unstable.reach+(i/40)%2*8,unstable.reach,Phase::Reach,true));
    expect(unstable.arm.next() == Phase::Reach, "unstable reference");
    for (int test=0; test<8; test++) {
        Rig r; r.calibrate();
        r.peak(r.event(Contact::Strike,1,r.guard));
        auto s = r.sample(r.guard,r.guard);
        switch(test) {
            case 0: s.sensorOk=false; break;
            case 1: s.raw=(s.raw+2048)&4095; break;
            case 2: s.poseTime-=85; break;
            case 3: s.now+=21; break;
            case 4: s.live=false; break;
            case 5: s.phase=Phase::Stop; break;
            case 6: s.poseTime=s.now; s.distanceMm=NAN; break;
            case 7: s.raw=4096; break;
        }
        r.send(s);
        expect(r.arm.next()==Phase::Stop && !r.out.impact && !r.out.recoverMmS, "stop during pulse");
        r.settle(r.guard,r.guard,20);
        expect(r.arm.next()==Phase::Stop, "no automatic restart");
    }
    Rig frozen; frozen.calibrate();
    frozen.settle(frozen.guard,frozen.guard+22,240);
    expect(frozen.out.error==Error::NoProgress && !frozen.out.recoverMmS, "frozen spool");
    Rig gap; gap.calibrate();
    for(int i=0;i<20;i++) {
        auto s=gap.sample(gap.guard,gap.guard); s.poseTime=1200;
        gap.send(s);
    }
    expect(gap.out.error==Error::Tracking, "unchanged timestamp");
}

void motion() {
    for (Side side : {Side::Left,Side::Right}) {
        Rig r(side); r.calibrate();
        for (int i=0;i<400;i+=5) {
            float x = r.guard+(r.reach-r.guard)*i/400;
            r.send(r.sample(x,x));
            if (i==200) expect(fabsf(r.out.extension-.5f)<.001f, "independent midpoint");
            if (r.out.error != Error::None || r.out.recoverMmS || r.out.impact)
                expect(false, "uncommanded effect on extension");
        }
        r.settle(r.reach,r.reach,400);
        expect(r.out.calibrated && !r.out.impact && !r.out.recoverMmS, "no end hold");
    }
    Rig noise; noise.calibrate();
    for (int i=0;i<500;i+=5) {
        noise.send(noise.sample(noise.guard,noise.guard+float(i%11)));
        if (noise.out.recoverMmS) expect(false, "jitter caused recovery");
    }
    expect(noise.out.error==Error::None,"small errors do not chatter");
    Rig reverse; reverse.calibrate();
    reverse.settle(reverse.guard,reverse.guard+25,80);
    expect(reverse.out.recoverMmS>0,"recover slack");
    reverse.send(reverse.sample(reverse.guard+5,reverse.guard+25));
    expect(!reverse.out.recoverMmS && reverse.out.error==Error::None,"reversal cancels recovery");
    Rig fast; fast.calibrate();
    for (int i=0;i<=180;i+=5) {
        float x=fast.guard+2*i;
        auto s=fast.sample(x,x);
        if(i==145) { s.contact=Contact::Strike; s.eventTime=s.now; s.eventId=1; }
        fast.send(s);
        if (i==155) expect(fast.out.impact==1, "moving strike between VR frames");
    }
    fast.send(fast.sample(620,614));
    expect(!fast.out.impact, "stop pulse on reversal");

}

// Idealized passive payout and perfect speed following. This is a numerical
// exercise of the control law, not a model of motor torque or human interaction.
void trace(std::ofstream& csv, Contact contact, bool rushed=false) {
    Rig r(contact == Contact::Shield ? Side::Left : Side::Right);
    r.calibrate();
    float cable=r.guard, peak=0, top=0, low=1000, high=0;
    bool early=false, decel=false, stopped=false;
    for (int t=0;t<=1800;t+=5) {
        float hand=r.guard + (r.reach-r.guard)*std::min(1.f,t/300.f);
        if(t>=560) hand=r.reach-(r.reach-r.guard)*std::min(1.f,(t-560)/(rushed?300.f:850.f));
        cable=std::max(hand,cable-r.out.recoverMmS*.005f);
        auto s=r.sample(hand,cable);
        if(t==300) { s.contact=contact; s.eventId=8; s.eventTime=s.now; }
        if(rushed && t==680) { s.contact=Contact::Strike; s.eventId=9; s.eventTime=s.now; }
        r.send(s);
        if (rushed && !stopped && r.out.error==Error::Range) {
            stopped=true;
            std::cout << "300 ms return: preview stopped at " << t-560 << " ms, cable gap " << cable-hand << " mm\n";
        }
        if ((!stopped && r.out.error!=Error::None) || (r.out.impact && r.out.recoverMmS)) {
            std::cerr << "Trace time " << t << " error " << int(r.out.error) << "\n";
            expect(false, "valid trace, no simultaneous recovery and impact");
        }
        if (t<300 && (r.out.impact || r.out.recoverMmS)) early=true;
        peak=std::max(peak,r.out.impact);
        top=std::max(top,r.out.recoverMmS);
        if(t>1410 && r.out.recoverMmS>0 && r.out.recoverMmS<100) decel=true;
        if(t>=1000 && t<=1300) {
            low=std::min(low,r.out.recoverMmS);
            high=std::max(high,r.out.recoverMmS);
        }
        csv<<(rushed?3:int(contact))<<','<<t<<','<<hand<<','<<cable<<','<<r.out.recoverMmS<<','<<r.out.impact*100<<','<<stopped<<'\n';
    }
    if (rushed) {
        expect(stopped && r.out.error==Error::Range && !r.out.recoverMmS, "overspeed return stops");
        expect(!peak, "reject contact when the hand has already returned");
        return;
    }
    expect(!early && peak==(contact==Contact::None ? 0.f : 1.f) && top>450 && decel, "complete cycle");
    expect(high-low<10,"no periodic tug during uniform return");
    expect(!r.out.recoverMmS && r.out.extraMm>=5 && r.out.extraMm<8, "settle near guard");
    std::cout << "Ideal trace peak " << peak*100 << "%, top " << top << " mm/s, ripple " << high-low
              << " mm/s, remaining " << r.out.extraMm << " mm\n";
}

int main() {
    events(); faults(); motion();
    std::ofstream csv("preview.csv");
    csv << "scene,ms,handMm,cableMm,recoverMmS,impactPct,stopped\n";
    for (auto c : {Contact::None,Contact::Shield,Contact::Strike}) trace(csv,c);
    trace(csv,Contact::None,true);
    if (!csv.good()) return 1;
    std::cout << "Native checks passed: " << checks << '\n';
}
