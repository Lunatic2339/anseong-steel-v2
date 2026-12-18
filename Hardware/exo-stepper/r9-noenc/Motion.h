#pragma once
#include <stdint.h>
#include <stdio.h>
#include <math.h>

// 착용판 9.0P의 따로 둔 판(r9-noenc): 엔코더를 못 읽는 팔을 스텝 수와 손 거리로 돌리고,
// 보정에서는 게임이 전해 주는 다른 팔의 값(같은 자세에서 감은 양, 손 1mm에 틱)을 빌려 쓴다.
// 게임이 켜 줄 때만 그렇게 돈다(permit). 켜 주지 않는 게임에서는 원래 판처럼 엔코더를 못 읽는 팔은 가만히 있는다:
// 보드에 이 판 하나만 올려 두고, 어느 게임으로 켜느냐로 고른다.
// 원래 판은 r9-play에 그대로 있다. 묶음 형식과 판 이름(9.0P)은 같다.
//  보정: 뻗은 자세에서 줄을 당겨 팽팽한 곳의 엔코더 값을 재고, 가드 자세에서 한 번 더 잰다.
//  전투: 손이 가드 쪽으로 돌아오면 바로 감아 팽팽하게 만들고,
//        막기·검·주먹이 맞으면 그 팔을 최대 힘으로 감아 부하를 준다.
//  축이 명령을 못 따라오면(멈춤) 먼저 더 느리게 이어서 당겨 본다: 이 모터는 12V에서 빠르게 돌리면
//  줄이 늘어져 있어도 속도를 놓친다. 느린 속도로도 더 못 감을 때 줄이 팽팽하다고 본다.
//  고장으로 잠그지 않는다.
//  엔코더를 못 읽으면(선이 빠졌거나 센서가 죽었다) 스텝 수를 엔코더 대신 쓴다: 게임이 보내는 손 거리만으로
//  손이 돌아온 만큼 감고, 맞으면 붙잡는다. 줄이 팽팽한지는 재지 못한다.
namespace play {
template<class Drive> class Motion {
    enum Act { None, SeekReach, SeekGuard, Wind, Impact, Ease };
    Drive& motor;
    const char side;
    Act act=None;
    // 엔코더
    int raw=-1;
    int64_t ticks=0;
    uint32_t sampled=0;
    bool seen=false;
    // 엔코더 없이 돌기: 2초 넘게 못 읽고(dim) 게임이 켜 주었으면(allow) 켜지고, 다시 읽히거나 게임이 끄면 꺼진다.
    //  축이 명령대로 돈다고 치고 스텝 수를 틱으로 쌓는다. 팔을 뻗으면 줄이 손에 끌려 팽팽해지니,
    //  손이 돌아온 만큼(peak-mm)에 조금만 얹어 감으면 팽팽해진다. 덜 감긴 것은 다음에 뻗을 때 없어진다.
    bool blind=false;
    bool dim=false, allow=false;    // 2초 넘게 못 읽는 중인가, 게임이 엔코더 없이 돌아도 된다고 했는가
    bool wantTurn=false, turned=false;  // 게임이 감는 방향을 반대로 하라고 했는가, 지금 반대로 해 두었는가
    uint32_t dark=0;                // 못 읽기 시작한 때(읽히면 0)
    uint32_t probed=0;              // 오래 못 읽는 엔코더를 마지막으로 읽어 본 때
    float ghost=0;                  // 스텝에서 쌓였고 아직 ticks에 넣지 않은 틱
    // 보정
    int reach=0, guard=0;
    int64_t eReach=0, eGuard=0;
    bool hasReach=false, calibrated=false, flipUsed=false, trial=false, save=false, synced=false;
    int windSign=0;                 // 감을 때 엔코더가 가는 쪽. 모르면 0
    float perMm=4096.f/250.f;       // 손 거리 1mm에 엔코더 틱. 두 자세를 재면 실제 값으로 바뀐다
    // 손 거리
    // peak: 줄이 팽팽해지는 손 거리(줄이 풀려 있는 길이). peak-mm이 지금 늘어져 있는 줄이다.
    int mm=0, peak=0, low=0, held=0;
    int grip=0;                     // 맞아서 붙잡기 시작한 때의 손 거리
    int loose=0;                    // 끝까지 감고도 팽팽해지지 않은 일이 연달아 몇 번인가
    uint32_t arrival=0, serial=0, impactBlock=0;
    bool tracking=false;
    // 지금 하는 동작
    uint32_t started=0, began=0, endAt=0, restUntil=0, pulseAt=0, brakeUntil=0, holdMs=0;
    int steps=0, tries=0;
    int64_t origin=0, anchor=0;     // origin: 동작을 시작한 곳, anchor: 이번 시도를 시작한 곳
    bool anchored=false;
    float speed=0, top=0, limitMm=0, firm=60;
    float best=0, mark=0;           // best: 이 동작에서 가장 멀리 감긴 곳(틱), mark: 이번 시도 전의 best
    float proven=0;                 // 이 동작에서 줄을 실제로 감아 낸 가장 최근(가장 느린) 속도
    float fast=240;                 // 이 모터가 따라오는 감는 속도(mm/s). 놓치면 스스로 낮춘다
    float boost=1.5f;               // 전투에서는 보정에서 확인한 속도보다 이만큼 빠르게 감아 본다
    int trips=0;
    bool fresh=false;
    char cause='-';                 // 보정이 팽팽해지지 못하고 끝난 까닭: L 한도, T 시간, W 감시 타이머, S 센서, m 잰 값을 버림
                                    // (상태 줄에는 엔코더 없이 도는 동안 b, 못 읽는데 게임이 켜 주지 않아 가만히 있는 동안 n이 대신 나온다)
    const char* last="BOOTN";       // 이 판이 올라가 있다는 표시(원래 판은 BOOT)
    static constexpr float pitch=250.f/400.f, tickPerStep=4096.f/400.f, slow=60.f;
    static constexpr float lineTick=4096.f/250.f;   // 줄 1mm에 엔코더 틱(스풀이 정한다)
    static bool due(uint32_t t,uint32_t at) { return int32_t(t-at)>=0; }
    bool seeking() const { return act==SeekReach || act==SeekGuard; }
    // 감는 쪽으로 간 거리(틱). 보정 때는 팔이 가만히 있으니 크기만 본다.
    float along(int64_t from) const {
        const float d=float(ticks-from);
        return (!seeking() && windSign) ? windSign*d : fabsf(d);
    }

    bool begin(Act a,float topSpeed,float limit,uint32_t now) {
        if (!motor.start()) { act=None; last="DRV"; return false; }
        act=a; started=began=now; steps=0; tries=0; anchored=false; speed=0;
        top=fmaxf(slow,topSpeed); limitMm=limit; best=mark=0; proven=0; trips=0; fresh=true;
        return true;
    }
    // 코일을 켠 채로 더 느리게 이어서 당긴다. 풀었다 다시 당기면 팔이 딸려 온 만큼을 감긴 것으로 잘못 본다.
    void again(float topSpeed,uint32_t now) {
        ++tries; began=now; steps=0; anchored=false; speed=0; top=topSpeed; mark=best;
    }
    void end(const char* why,uint32_t now) {
        motor.off();
        act=None; speed=0; last=why; restUntil=now+40; brakeUntil=0;
    }
    // 팽팽하게 당긴 줄을 놓는다. 코일을 바로 끄면 당겨졌던 팔이 되돌아오며 스풀이 헛돌아 줄이 확 풀린다:
    // 힘을 서서히 빼고, 그 뒤 얼마 동안은 코일을 묶어 제동을 건다.
    void ease(const char* why,uint32_t now) {
        act=Ease; began=now; speed=0; last=why;
    }
    float seekLimit(Act a) const { return a==SeekReach ? 600.f : float(reach-guard)+600.f; }

    // 보정용 당기기가 끝났다. taut: 줄이 팽팽해져서 멈췄는가
    void settle(Act was,bool taut,uint32_t now) {
        if (taut) {
            trial=false;        // 뒤집어서 감겼다: 전원을 끌 때까지 그 방향을 쓴다
        } else if (!trial && !flipUsed) {
            // 끝까지 감아도 팽팽해지지 않았다: 감는 방향이 반대라고 보고 뒤집어 다시 당긴다.
            trial=flipUsed=true;
            motor.reverse(); windSign=-windSign;
            if (begin(was,240,seekLimit(was)+150,now)) return;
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
            if (taut && hasReach && !blind) {
                // 줄 1mm에 엔코더 몇 틱인지는 스풀이 정한다(약 16). 한쪽 자세에서 팔이 모터에 딸려 오면
                // 터무니없는 값이 나온다: 그런 값은 버리고 쓰던 값을 그대로 쓴다
                // (12-17 12:31 판 오른쪽: 6.1이 들어가 전투 내내 줄을 덜 감았다).
                float span=fabsf(float(eReach-eGuard))/float(reach-guard);
                if (span>12.f && span<22.f) perMm=span; else cause='m';
            }
            last=taut?"G_OK":"G_LOOSE";
            mm=peak=low=guard;
            synced=taut;        // 방금 팽팽하게 맞췄다: 전투로 들어가며 다시 당길 필요가 없다
        }
    }
    void stalled(uint32_t now) {
        const bool seek=seeking();
        // 이번 시도가 줄을 실제로 더 감았는가. 처음에는 18mm, 다시 당긴 것은 40mm 넘게 더 감겨야 한다:
        // 팽팽한 줄도 느리게(세게) 당기면 팔이 조금 딸려 오는데, 그것을 늘어진 줄로 보면 팔을 계속 끌어당긴다.
        const bool progressed=best-mark>=((seek && tries) ? 40.f*perMm : 300.f);
        if (progressed) proven=top;
        bool retry; float next;
        if (seek) {
            // 멈추면 조금 느리게 한 번 더 당겨 확인한다(240 → 132 → 80). 더 감기지 않으면 팽팽한 것이다.
            retry=tries<2 && top>slow+21.f && (progressed || tries==0);
            next=fmaxf(slow+20.f,top*.55f);
        } else {
            // 전투: 감을 것이 남았을 때 한 번만 더. 빠르게 감다 멈췄으면 보정에서 확인한 속도로 내려온다.
            retry=top>slow+1.f && tries<1 && best/perMm+40.f<float(peak-low);
            next=top>fast+1.f ? fast : fmaxf(slow,top*.6f);
        }
        if (retry) {
            if (!seek) held=mm;
            again(next,now);
            return;
        }
        // 더 느린 시도에서야 감겼다면 빠른 쪽은 헛돈 것이다(전투에서는 손이 그대로였을 때만 믿는다).
        if (proven>0 && (seek || mm>=held-10)) {
            if (!seek && tries && proven<=fast) boost=fmaxf(1.f,boost-.15f);
            if (seek || proven<fast) fast=fmaxf(120.f,proven);
        }
        const Act was=act;
        if (seek) {
            act=None;
            settle(was,true,now);       // 팽팽한 지금 엔코더 값을 잰 다음에 놓는다
            ease(last,now);
        } else { end("TAUT",now); peak=low=mm; loose=0; }
    }
    void reached(uint32_t now) {
        const Act was=act;
        if (blind) {
            // 엔코더 없이: 정한 만큼 감았으면 팽팽해졌다고 본다. 방향을 뒤집어 보지 않는다.
            if (was==SeekReach || was==SeekGuard) { act=None; settle(was,true,now); ease(last,now); }
            else { end("LIMIT",now); peak=low=mm; loose=0; }
            return;
        }
        end("LIMIT",now);
        if (was==SeekReach || was==SeekGuard) { cause='L'; settle(was,false,now); }
        // 전투: 한도까지 감고도 팽팽해지지 않았다. 줄이 더 늘어져 있다는 뜻이니 조금 더 감아 본다
        // (줄이 빠졌을 때 끝없이 돌지 않게 연달아 세 번까지).
        else if (loose<3) { ++loose; low=mm; peak=mm+40; }
        else peak=low=mm;
    }
    void update(uint32_t now,uint32_t dt) {
        if (act==Ease) {
            const uint32_t t=now-began;
            if (t<300 && motor.hold(uint8_t(210-t*210/300))) return;
            motor.drag();
            act=None; restUntil=now+40; brakeUntil=now+4000;
            return;
        }
        if (motor.tripped() && trips<8 && motor.start()) {
            // 센서를 잠깐 못 읽는 사이 감시 타이머가 코일을 껐다: 다시 켜고 이어서 한다.
            ++trips; began=now; steps=0; anchored=false; speed=0; mark=best;
            return;
        }
        if (motor.tripped() || now-started>(seeking()?15000u:3000u)) {
            const Act was=act;
            cause=motor.tripped()?'W':'T';
            end(motor.tripped()?"WDT":"TIME",now);
            if (was==SeekReach || was==SeekGuard) { flipUsed=true; settle(was,false,now); }
            else peak=low=mm;
            return;
        }
        motor.feed();
        if (!seeking() && now-arrival>=200) { end("LOST",now); tracking=false; return; }
        if (!anchored) {
            if (now-began<40) return;       // 코일에 힘이 들어가 축이 자리를 잡을 때까지
            anchor=ticks; anchored=true; pulseAt=0;
            if (fresh) { origin=ticks; fresh=false; }
        }
        if (act==Impact) {
            // 줄이 팽팽해질 때까지 감고, 팽팽해지면 더 돌리지 않고 그 자리에서 끝까지 붙잡는다
            // (헛돌며 드드득거리지 않고, 멈춰 선 축이 가장 세게 버틴다).
            // 12-17 실물 기록: 막는 순간 줄이 10~45mm 늘어져 있어, 느리게 감는 동안 정해진 시간이 다 가 버렸다
            // (당김이 0.1~0.3초 늦게, 짧게 오거나 아예 안 왔다). 늘어진 줄은 전투에서 감는 빠르기로 걷고,
            // 붙잡는 시간은 팽팽해진 때부터 센다.
            if (due(now,endAt)) {
                const bool gripped=tries>0;
                end("HIT_END",now);
                low=mm;
                // 붙잡는 동안 손이 들어왔으면 그만큼 줄이 남았다. 끝내 팽팽해지지 않았으면 조금 더 감아 본다.
                if (gripped) { peak=mm>grip?mm:grip; loose=0; }
                else if (loose<3) { ++loose; peak=mm+40; }
                else peak=mm;
            }
            else if (tries) speed=0;
            else if (blind ? along(anchor)>=float(peak-mm+15)*perMm : steps*tickPerStep-along(anchor)>150.f) {
                // 엔코더 없이는 팽팽해진 것을 못 느낀다: 늘어진 만큼에 15mm를 얹어 감고 그 자리에서 붙잡는다.
                tries=1; speed=0; grip=mm; endAt=now+holdMs; impactBlock=endAt+80;
            }
            else speed=fminf(top,fmaxf(firm,speed+dt*top*.008f));
            return;
        }
        const float d=float(ticks-anchor);
        if (seeking() && fabsf(d)>=300.f) windSign=d>0?1:-1;
        const float p=along(origin);
        if (p>best) best=p;
        if (steps*tickPerStep-along(anchor)>150.f) { stalled(now); return; }
        const float left=limitMm-p/perMm;
        if (left<=0) { reached(now); return; }
        const float want=fminf(top,sqrtf(2.f*9000.f*left)+80.f);
        speed=fminf(want,speed+dt*top*.008f);   // 최고 속도까지 0.125초: 속도를 낮추면 출발도 같이 부드러워진다
        if (speed<30.f) speed=30.f;
    }
public:
    // 보드가 켜진 까닭: P 전원, B 전압 떨어짐, C 펌웨어 죽음, W 감시 타이머, N 와이파이 끊겨 스스로, S 올리기 뒤
    char boot='?';
    // 와이파이가 붙어 있다가 끊긴 까닭(drop)과 가장 최근에 못 붙은 까닭(stuck). 글자 뜻은 Play.ino
    char drop='-', stuck='-';
    int fails=0;                    // 이번에 켜지기 전에 와이파이에 못 붙어 연달아 다시 켠 횟수(9까지)
    Motion(Drive& port,char hand): motor(port),side(hand) {}
    bool active() const { return act!=None; }
    bool live() const { return act!=None || tracking; }
    bool ghosting() const { return blind; }     // 엔코더 없이 스텝 수로 도는 중인가
    // 게임이 상태를 물을 때마다 알려 준다: 엔코더를 못 읽는 팔을 스텝 수로 돌려도 되는가(on),
    // 감는 방향을 켤 때 정한 것과 반대로 할 것인가(turn). 켜 주지 않는 게임(예전 빌드)이 물으면 꺼진다.
    void permit(bool on,bool turn,uint32_t now) {
        allow=on; wantTurn=on && turn;
        if (!blind) return;
        if (!on) {
            // 꺼졌다: 원래 판처럼 가만히 있는다
            if (act!=None) end("NOENC",now); else motor.off();
            blind=false; seen=false; tracking=false; calibrated=false;
            if (turned) { motor.reverse(); turned=false; }
        }
        else if (wantTurn!=turned && act==None) { motor.reverse(); turned=wantTurn; }
    }
    int64_t count() const { return ticks; }
    // 이번 차례에 엔코더를 읽어 볼 것인가. 답 없는 칩은 읽을 때마다 제한 시간 5ms를 다 쓰고, 그 사이에는 스텝이 못 나간다.
    // 3ms마다 읽어 보면 8ms에 한 스텝밖에 못 내, 감는 빠르기가 명령(100~200mm/s)과 상관없이 80mm/s에 묶인다
    // (12-17·18 실물 기록: 손은 0.5초에 돌아왔는데 다 감는 데 2.6초). 그래서 2초 넘게 못 읽는 동안에는
    // 0.5초에 한 번, 모터가 쉬는 때에만 읽어 본다. 다시 읽히면 그때 엔코더로 돌아간다.
    bool probe(uint32_t now) {
        if (!dim && !blind) return true;
        if (act!=None || now-probed<500) return false;
        probed=now;
        return true;
    }
    bool takeSave() { const bool s=save; save=false; return s; }
    const char* mode() const {
        return act==Impact ? "BRAKE" : act!=None ? "RECOVER" : !calibrated ? "IDLE" : tracking ? "READY" : "PAUSED";
    }
    // 쉼표 없는 짧은 한 칸(응답 전체가 224바이트를 넘으면 안 된다):
    // 마지막 사유/틱·mm×10/감는 속도, 뒤집힘, 감는 쪽, 보정이 덜 끝난 까닭, 켜진 까닭, 와이파이가 끊긴 까닭 둘, 연달아 다시 켠 횟수
    void note(char* out,size_t size) const {
        snprintf(out,size,"%.7s/%d/%d%c%c%c%c%c%c%d",last,int(perMm*10),int(fast),motor.reversed()?'R':'F',
                 windSign>0?'+':windSign<0?'-':'0',blind?'b':dim?'n':cause,boot,drop,stuck,fails);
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
        if (blind) ghost+=tickPerStep;
        if (!motor.step()) end("DRV",now);
    }
    void sample(int angle,uint32_t now) {
        uint32_t dt;
        if (angle<0 || angle>4095) {
            if (!dark) dark=now|1u;
            if (!blind) {
                // 잠깐 못 읽은 것은 넘긴다. 오래 못 읽으면 움직이던 것만 멈춘다.
                if (seen && now-sampled>400) {
                    seen=false;
                    if (act!=None) {
                        const Act was=act;
                        cause='S';
                        end("SENS",now);
                        if (was==SeekReach || was==SeekGuard) { flipUsed=true; settle(was,false,now); }
                    }
                }
                dim=now-dark>=2000;
                // 2초 넘게 못 읽고, 게임이 켜 주었다: 엔코더 없이 돈다. 감는 방향은 켤 때 정한 것을 그대로 믿는다
                // (게임이 반대로 하라고 했으면 반대로).
                if (!dim || !allow) return;
                blind=true; seen=false; ghost=0; sampled=now;
                if (!windSign) windSign=1;
                if (wantTurn!=turned) { motor.reverse(); turned=wantTurn; }
                return;
            }
            dt=now-sampled;
            const int64_t g=int64_t(ghost);
            ghost-=float(g);
            ticks+=windSign*g;
        } else {
            dark=0; dim=false;
            if (blind) { blind=false; seen=false; }     // 다시 읽힌다: 엔코더로 돌아간다
            if (turned) { if (act!=None) end("SEEN",now); motor.reverse(); turned=false; }
            if (!seen) { seen=true; raw=angle; sampled=now; return; }
            dt=now-sampled;
            ticks+=((angle-raw+6144)&4095)-2048;
            raw=angle;
        }
        if (dt>50) dt=50;
        sampled=now;
        if (act!=None) update(now,dt);
        else if (tracking) {
            if (now-arrival>=200) { tracking=false; motor.off(); brakeUntil=0; }
            else motor.drag();      // 쉬는 동안은 코일을 묶어, 다시 뻗을 때 끌림이 생기게 한다
        }
        else if (brakeUntil && due(now,brakeUntil)) { motor.off(); brakeUntil=0; }
    }
    // 게임이 보내는 것은 보정 두 번, 손 거리, 맞은 사건, 멈춤뿐이다.
    bool receive(int kind,int ms,int distance,uint32_t id,uint32_t now) {
        if (kind==3 || kind==9 || kind==11) {
            // 3 잠깐 멈춤: 보정용 당기기는 끝까지 한다. 9·11 끝: 전부 멈춘다.
            if (kind!=3 && seeking()) end("END",now);
            else if (act!=None && !seeking() && act!=Ease) end("PAUSE",now);
            else if (act==None && !brakeUntil) motor.off();
            tracking=false;
            return true;
        }
        if ((!seen && !blind) || !id || distance<50 || distance>1500) return false;
        if (kind==1) {
            if (act!=None) end("RECAL",now);
            serial=id; reach=distance;
            hasReach=calibrated=tracking=false; flipUsed=false;
            if (trial) { trial=false; motor.reverse(); windSign=-windSign; }
            cause='-';
            // 엔코더 없이: 게임이 다른 팔(엔코더가 있는 쪽)이 같은 자세에서 감은 줄 길이를 보냈으면(ms, 2mm 단위)
            // 그만큼 감는다. 안 보냈으면 느리게 120mm만 당겨 본다(이미 팽팽하면 축이 미끄러질 뿐이다).
            if (blind) begin(SeekReach,100,ms>0 ? float(ms)*2.f*lineTick/perMm : 120.f,now);
            else begin(SeekReach,240,seekLimit(SeekReach),now);
            return true;
        }
        // 순서는 1회용 토큰이 지킨다. 번호는 게임을 다시 켜면 처음부터라 크기로 거르지 않는다.
        if (kind==2) {
            if (id==serial) return true;
            // 뻗기 묶음을 못 받았어도(가다 사라졌어도) 가드 쪽은 잰다.
            if (!reach || reach-distance<60) { reach=distance+250; hasReach=false; }
            if (seeking()) hasReach=false;      // 뻗기 쪽을 다 재기 전에 가드가 왔다
            if (act!=None) end("GUARD",now);
            serial=id; guard=distance; tracking=false;
            // 엔코더 없이: 다른 팔이 가드 자세에서 감은 줄 길이를 받았으면 그만큼, 아니면 손이 들어온 만큼에 30mm를 얹어 감는다.
            if (blind) begin(SeekGuard,150,ms>0 ? float(ms)*2.f*lineTick/perMm : float(reach-guard)+30.f,now);
            else begin(SeekGuard,240,seekLimit(SeekGuard),now);
            return true;
        }
        if (kind==10) { serial=id; return true; }
        if (kind<4 || kind>8) return false;
        // 엔코더 없이 도는 팔에는 게임이 다른 팔의 "손 1mm에 틱"을 손 거리 묶음에 실어 보낸다(10배).
        // 12.0~22.0만 받는다: 다른 팔의 보정이 틀어져 터무니없는 값이 올 수 있다.
        // 보정으로 감는 도중에는 받지 않는다: 감을 길이를 지금 값으로 셈해 두어서, 도중에 바뀌면 그만큼 덜 감는다
        // (12-17 실물 기록: 가드에서 274mm 대신 223mm만 감았다).
        if (blind && kind==8 && !seeking() && ms>=120 && ms<=220) perMm=float(ms)*.1f;
        // 보정 없이 전투 묶음이 온다: 판 도중에 보드가 다시 켜진 것이다. 기본값으로 이어 간다.
        if (!calibrated && !seeking()) { calibrated=true; last="RESUME"; }
        serial=id;
        if (seeking()) return true;
        const bool resumed=!tracking || now-arrival>=200;
        const int was=mm;
        arrival=now; tracking=true; mm=distance;
        // 전투로 돌아온 첫 손 거리: 그동안 줄이 얼마나 늘어졌는지 모르니 한 번 당겨 맞춘다.
        if (resumed) { low=mm; peak=synced ? mm : mm+(blind ? 80 : 300); synced=false; loose=0; }
        if (mm>peak) peak=mm;
        if (mm<low) low=mm;
        if (ms>0 && kind!=8 && (side=='L')==(kind==4 || kind==6) && due(now,impactBlock)) {
            // 막기·검·주먹이 맞았다: 그 팔을 최대 힘으로 감아 부하를 준다. 느리게 돌릴수록 힘이 세다.
            if (act!=None) end("HIT",now);
            if (begin(Impact,blind ? 200.f : fminf(320.f,fast*boost),0,now)) {
                const int hold=ms*3;        // 팽팽해진 뒤 붙잡는 시간: 방패 0.36초, 검·주먹 0.3초
                holdMs=uint32_t(hold<300?300:hold>420?420:hold);
                firm=fminf(140.f,fast*.6f); // 바로 낼 수 있는 빠르기(지금까지 쓰던 값)에서 출발해 올린다
                endAt=now+450;              // 늘어진 줄을 걷는 한도. 팽팽해지면 그때부터 holdMs 동안 붙잡는다
                impactBlock=endAt+80;
            }
            return true;
        }
        if (act==Impact || act==Ease) return true;
        if (act==Wind) {
            // 다시 뻗어 줄이 곧 팽팽해지면 바로 놓는다: 내지르는 팔을 모터가 붙잡지 않는다.
            // 12-17 실물 기록: 팔은 스풀보다 빨리 가드로 돌아온다. 예전에는 감는 도중 손이 8mm만 되튀어도 놓으면서
            // 남은 줄을 잊어(peak=mm), 막는 순간 줄이 40~140mm 늘어져 있었다. 이제는
            //  - 남은 줄이 50mm 넘으면 손이 조금 뻗어도 계속 감고,
            //  - 놓을 때는 감은 만큼만 peak를 당겨 온다. 손이 멈추면 남은 줄을 마저 감는다.
            const int taut=peak-int(best/perMm);
            if (mm>low+8 && mm>taut-50) { end("EXT",now); peak=mm>taut?mm:taut; low=mm; }
            else limitMm=fmaxf(limitMm,float(peak-low)+(blind ? 12.f : 60.f));
            return true;
        }
        // 손이 가드 쪽으로 돌아온다: 돌아온 만큼 바로 감는다.
        if (due(now,restUntil) && peak-mm>=15 && mm<=was+2) {
            low=held=mm;
            // 엔코더 없이는 축이 확실히 따라오는 빠르기로, 손이 돌아온 만큼에 12mm만 얹어 감는다.
            if (blind) begin(Wind,200.f,float(peak-mm)+12.f,now);
            else begin(Wind,fminf(320.f,fast*boost),float(peak-mm)+60.f,now);
        }
        return true;
    }
};
}
