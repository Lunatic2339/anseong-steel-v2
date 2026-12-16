#include "Motion.h"
#include <iostream>
#include <cassert>
#include <algorithm>
struct Rig {
    bool on=false,brake=false,stuck=false,ok=true;
    int expires=0;
    int dir=1,n=0,angle=4040,id=0,t=0,last=0,period=999999;
    game8::Motion<Rig> arm;
    explicit Rig(char side):arm(*this,side) {}
    bool good() const {return ok;}
    bool start(bool b) {assert(!on);on=true;brake=b;expires=t+80000;return ok;}
    bool park(){return start(true);}
    void feed(){if(on && t<expires) expires=t+80000;}
    void off(){on=brake=false;}
    bool step(){
        if (!ok) {off();return false;}
        assert(on && !brake);
        if (!stuck) angle=(angle+4096+dir*(n%4?10:11))%4096;
        if (n) period=std::min(period,t-last);
        ++n;last=t;return ok;
    }
    int now() const {return t/1000;}
    void wait(int ms) {
        for(int i=0;i<ms*20;i++){
            t+=50;
            if(on && t>=expires) {ok=false;off();}
            if (!(t%3000)) arm.sample(angle,now());
            arm.pulse(t,now());
        }
    }
    bool send(int kind,int mm,int duration=0){return arm.receive(kind,duration,mm,++id,now());}
    void pose(int mm,int duration){
        for(int i=0;i<duration;i+=20){send(8,mm);wait(std::min(20,duration-i));}
    }
    void setup(){
        wait(510); assert(!on && send(1,700)); wait(500); assert(send(2,300));
        wait(500); assert(!on);pose(700,120);
    }
    void fold(int mm,int time){
        for(int i=20;i<=time;i+=20) {send(8,700-mm*i/time);wait(20);}
    }
    bool mode(const char* s) const {return std::string(s)==arm.mode();}
};
int main(int argc,char** argv){
    const bool watchdogOnly=argc==2 && std::string(argv[1])=="--watchdog";
    int groups=0;
    for(char side : {'L','R'}){
        for(int dist : {60,160,260,400}) for(int dir : {1,-1}){
            Rig r(side);r.dir=dir;r.setup();r.fold(dist,320);r.pose(700-dist,1200);
            double mm=std::abs(double(r.arm.count()))*250/4096;
            std::cout<<side<<" "<<dist<<" mm -> "<<mm<<" encoder mm steps="<<r.n
                <<" peak rpm="<<150000.0/r.period<<" "<<r.arm.mode()<<std::endl;
            assert(!r.on && r.mode("READY") && std::abs(mm-(dist-6))<=3);
            assert(r.n>8 && r.period>=1042);
            int before=r.n;
            for(int i=0;i<10;i++)r.pose(700-dist+dist*(i+1)/10,20);
            assert(!r.on && r.n==before);
            ++groups;
        }
        // No payout after an inward stroke means no second winding.
        {
            Rig r(side);r.setup();r.fold(120,300);r.pose(580,600);
            int steps=r.n;
            for(int i=1;i<=6;i++)r.pose(580+i*20,20);
            r.fold(120,300);r.pose(580,500);
            assert(steps>0 && steps==r.n && !r.on);
            assert(r.send(11,0) && r.mode("PARK") && r.brake);
            r.angle=(r.angle+45)%4096;r.wait(6);
            assert(r.mode("DRIFT") && r.brake);
            assert(r.send(9,0) && !r.on && !r.send(11,0));
            ++groups;
        }
        {
            Rig r(side);r.wait(600);assert(!r.send(1,700,101));
            assert(r.send(1,700,32));r.wait(150);
            assert(!r.on && !r.n);
            for(int i=0;i<30;i++){assert(r.send(10,700));r.wait(20);}
            double moved=std::abs(double(r.arm.count()))*250/4096;
            assert(!r.on && std::abs(moved-26)<=3);
            int steps=r.n;
            assert(r.send(3,0));
            for(int i=0;i<10;i++){assert(r.send(10,700));r.wait(20);}
            assert(steps==r.n && !r.on && !r.send(11,0));
            ++groups;
        }
        // Measure from the first qualifying pose at the board, excluding
        // controller sampling, Wi-Fi latency and physical rotor inertia.
        if (!watchdogOnly) for(int dist : {60,120,200}) {
            Rig r(side);r.setup();
            for(int rep=0;rep<3;rep++){
                const int start=r.t, before=r.n;
                const auto base=r.arm.count();
                int first=0;
                for(int ms=0;ms<650;ms++) {
                    if(ms%20==0) assert(r.send(8,700-dist*std::min(ms+20,100)/100));
                    r.wait(1);
                    if(r.n!=before && !first) first=r.last-start;
                    if(first && !r.on) break;
                }
                double moved=std::abs(double(r.arm.count()-base))*250/4096;
                std::cout<<side<<" x"<<rep+1<<" fold="<<dist<<" start_us="<<first
                    <<" done_ms="<<(r.t-start)/1000<<" moved="<<moved<<std::endl;
                assert(first>=12000 && first<=15100 && !r.on && r.mode("READY"));
                assert(std::abs(moved-(dist-6))<=3);
                const int after=r.n;
                // A controller extension alone no longer pays out any cable.
                // Restore the measured encoder travel to exercise another cycle.
                for(int i=1;i<=5;i++) {
                    for(int j=0;j<10;j++){
                        const int64_t left=r.arm.count()-base;
                        r.angle=(r.angle-int(left/(51-(i-1)*10-j))+4096)%4096;
                        r.wait(3);
                    }
                    r.pose(700-dist+dist*i/5,20);
                }
                assert(!r.on && r.n==after);
            }
            ++groups;
        }
        for(int test=0;test<10;test++){
            Rig r(side);r.setup(); r.stuck=test==0;
            r.fold(100,80);if(!r.stuck)assert(r.on);
            switch(test){
                case 0:r.pose(600,500);assert(r.mode("FAULT") && r.n<=21);break;
                case 1:r.wait(80);assert(!r.on);r.pose(600,160);break;
                case 2:r.send(8,660);break;
                case 3:r.send(3,0);break;
                case 4:r.send(9,0);r.pose(500,80);break;
                case 5:r.arm.sample(-1,r.now());assert(std::string(r.arm.diagnostic())=="SENSOR");break;
                case 6:r.arm.disconnect(r.now());break;
                case 7:r.angle=(r.angle+400)%4096;r.wait(4);break;
                case 8:r.ok=false;r.wait(5);assert(std::string(r.arm.diagnostic())=="DRIVER");break;
                case 9:r.send(8,990);break;
            }
            assert(!r.on);++groups;
        }
        for(int action : {4,5,6,7}){
            Rig r(side);r.setup();int ms=action==4?120:90;
            bool allowed=(side=='L')==(action==4 || action==6);
            assert(r.send(action,700,ms)==allowed);
            assert(r.brake==allowed && r.n==0);
            assert(!r.arm.receive(action,ms,700,r.id,r.now()));
            r.pose(700,ms-5);assert(r.brake==allowed);
            r.pose(700,10);assert(!r.on && !r.n);
            r.send(action,700,ms);assert(!r.on);
            ++groups;
        }
        Rig a(side);a.wait(500);a.pose(620,40);a.pose(350,120);assert(!a.on && !a.n);++groups;
        Rig b(side);b.setup();for(int k=0;k<200;k++)b.pose(698+(k%3),20);
        assert(!b.on && !b.n);++groups;
        // A stalled main loop must still trip the independent driver timer.
        Rig c(side);c.setup();c.fold(100,80);assert(c.on);
        c.t+=80000;
        c.wait(1);
        assert(!c.ok && !c.on);++groups;
    }
    std::cout<<groups<<" motion and stop tests passed\n";
}
