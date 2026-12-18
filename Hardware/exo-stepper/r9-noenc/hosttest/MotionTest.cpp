// r9-noenc Motion.h를 PC에서 돌려 보는 시험: 엔코더가 죽은 보드(각도 -1)에 게임 묶음을 넣어 본다.
// 가짜 모터가 스텝 수만 센다. 실물(줄, 팔, 미끄러짐)은 보지 못한다. 돌리기: hosttest\Run.ps1
// 시간은 Play.ino의 루프처럼 흐른다: 3ms마다 엔코더 차례가 오고, 답 없는 칩을 읽으면 그때마다 5ms가 그냥 간다.
#include <cstdio>
#include <cstdint>
#include <cstring>
#include "../Motion.h"
struct FakeDrive {
    int steps=0, reverses=0; bool on=false, rev=false;
    bool start(){ on=true; return true; }
    void off(){ on=false; }
    bool hold(uint8_t){ return true; }
    bool step(){ ++steps; return true; }
    void drag(){}
    void feed(){}
    bool tripped(){ return false; }
    void reverse(){ rev=!rev; ++reverses; }
    bool reversed() const { return rev; }
};
static FakeDrive drive;
static play::Motion<FakeDrive> motion(drive,'R');
static uint64_t us=0;           // 흐른 시간
static int angle=-1;            // -1: 엔코더가 죽었다
static int fails=0;
static uint32_t now(){ return uint32_t(us/1000)+5000; }
static uint32_t sentMs=0; static int reads=0;
static void run(uint32_t ms, int poseMm=0, int hint=0, uint32_t* id=nullptr){
    const uint64_t end=us+uint64_t(ms)*1000; uint64_t nextPose=us;
    while(us<end){
        if(!sentMs || now()-sentMs>=3){
            int a=-1;
            if(motion.probe(now())){ ++reads; a=angle; us+=angle<0 ? 5000 : 300; }
            sentMs=now();
            motion.sample(a,sentMs);
        }
        if(poseMm && us>=nextPose){ motion.receive(8,hint,poseMm,++*id,now()); nextPose=us+15000; }
        motion.pulse(uint32_t(us),now());
        us+=100;
    }
}
static void check(const char* what,bool ok){ printf("%s  %s\n",ok?"통과":"실패",what); if(!ok) ++fails; }
static const char* note(){ static char b[24]; motion.note(b,sizeof b); return b; }
int main(){
    uint32_t id=100;
    drive.rev=true;                                 // 오른쪽 보드는 켤 때 반대 방향으로 둔다
    // 1. 엔코더가 죽었고 게임이 켜 주지 않았다(예전 게임): 가만히 있어야 한다
    motion.permit(false,false,now());
    run(3000);
    printf("  상태 한 칸 %s  모드 %s\n",note(),motion.mode());
    check("켜 주지 않으면 엔코더 없이 돌지 않는다",!motion.ghosting());
    check("켜 주지 않으면 뻗기 보정을 받지 않는다",!motion.receive(1,0,600,++id,now()));
    check("켜 주지 않으면 가드 보정을 받지 않는다",!motion.receive(2,0,350,++id,now()));
    check("켜 주지 않으면 손 거리를 받지 않는다",!motion.receive(8,0,350,++id,now()));
    check("켜 주지 않으면 맞은 사건을 받지 않는다",!motion.receive(5,90,500,++id,now()));
    run(1500);
    check("켜 주지 않으면 모터가 한 스텝도 돌지 않는다",drive.steps==0);
    check("상태 한 칸의 까닭 글자가 n이다",strstr(note(),"0n")!=nullptr || strstr(note(),"+n")!=nullptr || strstr(note(),"-n")!=nullptr);
    // 2. 새 폴더의 게임이 켜 주었다
    motion.permit(true,false,now());
    run(20);
    check("켜 주면 엔코더 없이 돈다",motion.ghosting());
    check("방향은 켤 때 정한 것 그대로다",drive.rev==true);
    // 뻗기 보정: 왼쪽이 80mm 감았다고 전한다(2mm 단위 40) → 80mm / 0.625mm = 128스텝
    int before=drive.steps;
    check("뻗기 보정을 받는다",motion.receive(1,40,600,++id,now()));
    run(3000);
    printf("  뻗기: %d스텝 (바라는 값 128쯤)  상태 %s  모드 %s\n",drive.steps-before,note(),motion.mode());
    check("뻗기에서 전해 준 만큼(80mm) 감는다",drive.steps-before>=124 && drive.steps-before<=134);
    // 가드 보정: 왼쪽이 250mm 감았다고 전한다(125) → 400스텝
    before=drive.steps;
    check("가드 보정을 받는다",motion.receive(2,125,350,++id,now()));
    run(2300);
    const int soon=drive.steps-before;
    run(1700);
    printf("  가드: %d스텝 (바라는 값 400쯤), 2.3초까지 %d스텝  상태 %s  모드 %s\n",drive.steps-before,soon,note(),motion.mode());
    check("가드에서 전해 준 만큼(250mm) 감는다",drive.steps-before>=394 && drive.steps-before<=408);
    check("가드 250mm를 명령한 빠르기(150mm/s)로 2.3초 안에 다 감는다",soon>=394);
    // 값을 전해 주지 않으면(0) 어림으로: 뻗기 120mm = 192스텝
    before=drive.steps;
    motion.receive(1,0,600,++id,now()); run(3000);
    printf("  뻗기(전해 준 값 없음): %d스텝 (바라는 값 192쯤)\n",drive.steps-before);
    check("전해 준 값이 없으면 뻗기는 120mm",drive.steps-before>=188 && drive.steps-before<=198);
    before=drive.steps;
    motion.receive(2,0,350,++id,now()); run(4000);
    printf("  가드(전해 준 값 없음): %d스텝 (바라는 값 448쯤 = 손이 들어온 250mm + 30mm)\n",drive.steps-before);
    check("전해 준 값이 없으면 가드는 손이 들어온 만큼 + 30mm",drive.steps-before>=442 && drive.steps-before<=456);
    // 가드로 감는 도중에 전투용 값(손 1mm에 13.3틱)이 먼저 와도 전해 준 만큼(250mm = 400스텝)을 다 감는다
    motion.receive(1,40,600,++id,now()); run(3000);
    before=drive.steps;
    motion.receive(2,125,350,++id,now()); run(4000,350,133,&id);
    printf("  가드(감는 도중에 전투용 값이 옴): %d스텝 (바라는 값 400쯤)  상태 %s\n",drive.steps-before,note());
    check("감는 도중에 전투용 값이 와도 가드에서 덜 감지 않는다",drive.steps-before>=394 && drive.steps-before<=408);
    check("전투용 값은 다 감은 뒤에 받는다",strstr(note(),"/133/")!=nullptr);
    // 3. 전투: 가드(350) → 뻗기(600) → 가드(350). 왼쪽이 잰 손 1mm에 14.1틱을 같이 받는다
    run(300,350,141,&id);
    before=drive.steps;
    for(int mm=350; mm<=600; mm+=10) run(15,mm,141,&id);        // 0.4초에 걸쳐 뻗는다
    run(200,600,141,&id);
    int out=drive.steps-before;
    for(int mm=600; mm>=350; mm-=10) run(15,mm,141,&id);        // 돌아온다(0.4초)
    run(1100,350,141,&id);
    const int quick=drive.steps-before-out;
    run(1400,350,141,&id);
    printf("  전투: 뻗는 동안 %d스텝, 돌아와서 %d스텝 (바라는 값 250mm+12mm 에 14.1틱 = 361쯤), 1.5초까지 %d스텝  상태 %s\n",out,drive.steps-before-out,quick,note());
    check("뻗는 동안에는 감지 않는다",out==0);
    check("돌아온 만큼을 명령한 빠르기(200mm/s)로 1.5초 안에 다 감는다",quick>=340);
    check("손이 돌아온 만큼 감는다(왼쪽이 잰 비율로)",drive.steps-before-out>=340 && drive.steps-before-out<=385);
    // 맞은 사건(검): 그 팔을 감아 붙잡는다
    before=drive.steps;
    for(int mm=350; mm<=500; mm+=10) run(15,mm,141,&id);
    check("검이 맞은 사건을 받는다",motion.receive(5,90,500,++id,now()));
    run(50,500,141,&id);
    printf("  맞음: 모드 %s\n",motion.mode());
    check("맞으면 붙잡는다(BRAKE)",strcmp(motion.mode(),"BRAKE")==0);
    run(1200,500,141,&id);
    // 4. 감는 방향 반대로
    motion.permit(true,true,now()); run(20,500,141,&id);
    check("반대로 하라고 하면 방향이 뒤집힌다",drive.rev==false);
    motion.permit(true,false,now()); run(20,500,141,&id);
    check("다시 그대로 하라고 하면 돌아온다",drive.rev==true);
    // 5. 예전 게임이 다시 물었다(켜 주지 않음): 다시 가만히
    motion.permit(true,true,now()); run(20,500,141,&id);
    motion.permit(false,false,now());
    before=drive.steps;
    check("꺼지면 엔코더 없이 돌지 않는다",!motion.ghosting());
    check("꺼지면 방향도 켤 때 것으로 돌아온다",drive.rev==true);
    check("꺼지면 손 거리를 받지 않는다",!motion.receive(8,0,400,++id,now()));
    check("꺼지면 뻗기 보정을 받지 않는다",!motion.receive(1,40,600,++id,now()));
    run(2000);
    check("꺼진 뒤에는 모터가 돌지 않는다",drive.steps==before);
    printf("  상태 한 칸 %s  모드 %s\n",note(),motion.mode());
    // 6. 엔코더가 다시 읽힌다(고쳤다): 엔코더로 돌아간다
    motion.permit(true,true,now()); run(20);
    const int readsBefore=reads;
    run(3000);
    printf("  엔코더 없이 쉬는 3초 동안 엔코더를 읽어 본 횟수 %d\n",reads-readsBefore);
    check("오래 못 읽는 엔코더는 가끔만(0.5초에 한 번) 읽어 본다",reads-readsBefore>=5 && reads-readsBefore<=7);
    angle=1000; run(600);
    check("엔코더가 읽히면 0.6초 안에 엔코더로 돌아간다",!motion.ghosting());
    check("엔코더가 읽히면 방향도 켤 때 것으로 돌아온다",drive.rev==true);
    check("엔코더가 읽히면 보정을 받는다",motion.receive(1,0,600,++id,now()));
    printf("\n%s (실패 %d)\n",fails?"실패한 것이 있음":"모두 통과",fails);
    return fails;
}
