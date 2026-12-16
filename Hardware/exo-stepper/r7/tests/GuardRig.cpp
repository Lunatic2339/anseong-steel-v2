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
    bool enable=false, stuck=false;
    int angle=4060, steps=0, pulses=0;
    uint32_t now=0;
    std::string output;
    Rig() : guard(*this,0x1234ABCD) { guard.sample(angle,0); }
    void drive(bool on) override { if (on) ++pulses; enable=on; }
    void step(int dir) override {
        assert(enable);
        if (!stuck) angle=(angle+4096+dir*10)&4095;
        ++steps;
    }
    void send(const char *line) override { output+=std::string(line)+"\n"; }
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
    void check(const std::string &needle) { assert(!enable && output.find(needle)!=std::string::npos); }
};

void tests() {
    Rig good;
    good.command("B,1234ABCD,1"); good.command("R,255,120"); assert(!good.enable);
    good.ready();
    for (int i=1;i<=5;++i) {
        good.command("B,1234ABCD,"+std::to_string(i)); good.run(1600);
        good.check(",OK,"+std::to_string(i)+",80");
    }
    good.command("B,1234ABCD,6"); good.run(50); assert(good.pulses==5 && good.steps==40);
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
    Rig rig;
    const bool interrupted=argc>2 && std::string(argv[2])=="interrupt";
    rig.stuck=argc>2 && std::string(argv[2])=="jam";
    int arms=0;
    std::string request;
    auto start=GetTickCount64();
    while (GetTickCount64()-start<40000) {
        rig.run((int)(GetTickCount64()-start)-rig.now,false);
        char buf[128];
        int size=recv(client,buf,sizeof buf,0);
        if (!size || (size<0 && WSAGetLastError()!=WSAEWOULDBLOCK)) break;
        for(int i=0;i<size;i++) {
            if (buf[i]=='\n') {
                if (request.compare(0,4,"ARM,")==0) ++arms;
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
    std::cout<<"arms="<<arms<<" pulses="<<rig.pulses<<" steps="<<rig.steps<<" enabled="<<rig.enable<<"\n";
    if (arms!=1) return 5;
    if (interrupted) return rig.enable || rig.pulses!=1 || rig.steps>8 ? 6 : 0;
    return rig.enable || rig.steps!=(rig.stuck ? 8 : 40) ? 4 : 0;
}
