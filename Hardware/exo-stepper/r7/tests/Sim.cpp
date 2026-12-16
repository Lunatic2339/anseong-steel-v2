// Host-only test. Simulates a spool with a hard travel stop, not a model of torque or the wearer.
#include "../libraries/R7/src/Controller.h"
#include <cassert>
#include <string>
#include <iostream>
#include <algorithm>
#ifdef _WIN32
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#pragma comment(lib, "Ws2_32.lib")
#endif

struct Rig : r7::Port {
    bool right;
    r7::Controller ctrl;
    int duty = 0, steps = 0, error = 0;
    uint32_t us = 0;
    float axis = -4, stop = 0;
    bool jam = false;
    std::string events, rx;
    explicit Rig(bool r, bool allow = true) : right(r), ctrl(*this, r, allow) { sense(); }
    void drive(int value) override { duty = value; }
    void step(int direction) override {
        assert(duty > 0);
        steps++;
        if (!jam) axis = std::min(stop, axis + direction * (right ? 0.225f : 0.9f));
    }
    void align(int) override { assert(duty <= 0); }
    void line(const char *msg) override { events += std::string(msg) + "\n"; }
    uint32_t now() const { return us / 1000; }
    void sense() {
        float a = (right ? -axis : axis) + 359.0f;
        ctrl.sample((int)lroundf(a * 4096 / 360) & 4095, error, now());
    }
    void byte(char ch) {
        if (ch == '\n') {
            if (rx.rfind("C,1,", 0) == 0) stop = 0;
            if (rx.rfind("C,2,", 0) == 0) stop = 400; // 279 mm shorter, now slack
            rx.clear();
        } else rx += ch;
        ctrl.receive(ch, now());
    }
    void sendLine(std::string text) { for (char c : text + "\n") byte(c); }
    void run(int ms, bool heartbeat = true, bool hand = false) {
        for (int i = 0; i < ms * 10; i++) {
            if (us % 1500 == 0) sense();
            if (heartbeat && us % 100000 == 0) sendLine("H");
            if (hand && us % 20000 == 0) sendLine("L,350,0");
            ctrl.tick(now(), us);
            if (getenv("R7_TRACE") && us % 50000 == 0) {
                auto old = events; ctrl.status();
                std::cerr << now() << " " << axis << " " << steps << " " << events.substr(old.size());
                events = old;
            }
            us += 100;
        }
    }
    void require(const std::string &part) {
        ctrl.status();
        if (events.find(part) == std::string::npos) {
            std::cerr << (right ? 'R' : 'L') << " at " << now() << " ms expected " << part << ", got:\n" << events;
            exit(1);
        }
        events.clear();
    }
    void calibrate() {
        sendLine("X"); sendLine("I"); sendLine("H");
        require(right ? "I,R" : "I,L");
        sendLine("C,1,630"); run(1800); require("E,CAL,1,1,"); assert(!duty);
        sendLine("C,2,350"); run(3500); require("E,CAL,2,1,"); assert(!duty);
        sendLine("A,1"); sendLine("L,350,0"); run(50);
        require("E,AUTO,1");
    }
};

void test(bool right) {
    Rig locked(right, false);
    locked.sendLine("H"); locked.sendLine("C,1,630"); locked.run(500);
    locked.require("S,OFF,0,6,"); assert(!locked.steps);
    Rig jam(right); jam.jam = true;
    jam.sendLine("H"); jam.sendLine("C,1,630"); jam.run(900);
    jam.require("E,CAL,1,0,4"); assert(!jam.duty);
    Rig r(right);
    r.sendLine("C,1,630"); r.require("E,STOP,3"); assert(!r.duty);
    r.sendLine("H"); r.sendLine("C,2,350"); r.require("E,STOP,8");
    r.calibrate();
    r.sendLine("L,470,1000"); r.axis = 230; r.run(10);
    r.require("S,FREE,0"); assert(r.duty == (right ? 0 : -1));
    r.sendLine("L,380,-900"); r.run(50); r.require("S,WIND,");
    r.run(1000,true,true); r.require("S,FOLLOW,"); assert(r.axis <= 400.01f && r.axis >= 398);
    r.sendLine("R,255,120"); r.run(90,true,true); r.require("S,GRIP,100");
    r.run(40,true,true); r.require("S,FREE,0");
    r.sendLine("R,255,300"); r.axis -= 5; r.run(5,true,true);
    r.require("E,SLIP"); assert(r.duty <= 0);
    r.sendLine("N"); r.require("S,FREE,0");
    r.sendLine("R,255,500"); r.sendLine("X"); r.require("S,OFF,0,0,-1,0,0"); assert(!r.duty);
    r.sendLine("H"); r.sendLine("A,1"); r.require("E,STOP,4");
    Rig budget(right); budget.calibrate();
    for (int i = 0; i < 8; i++) { budget.sendLine("R,255,500"); budget.run(500,true,true); }
    budget.sendLine("R,255,120"); budget.require("E,HEAT");
    budget.run(160); budget.require("E,STOP,7"); assert(!budget.duty);
    for (int reason : {1,2,3}) {
        Rig bad(right); bad.sendLine("H"); bad.sendLine("C,1,630"); bad.run(120);
        assert(bad.duty > 0);
        if (reason != 3) bad.error = reason;
        bad.run(310,false);
        bad.require("E,STOP," + std::to_string(reason)); assert(!bad.duty);
    }
    Rig ratio(right); ratio.sendLine("H"); ratio.sendLine("C,1,630"); ratio.run(1800);
    ratio.sendLine("C,2,350"); ratio.stop = 90; ratio.run(2400);
    ratio.require("E,CAL,2,0,4"); assert(!ratio.duty);
    Rig malformed(right); malformed.calibrate();
    malformed.sendLine("R,255,500junk"); malformed.require("E,STOP,8"); assert(!malformed.duty);
    Rig idle(right); idle.calibrate();
    for (int i=1; i<=40; ++i) {
        idle.axis = 400 - i * 9.7f;
        idle.sendLine("L," + std::to_string(350 + 7*i) + ",700"); idle.run(10);
    }
    idle.require("S,END,100");
    for (int i=0; i<155; ++i) { idle.sendLine("L,620,0"); idle.run(20); }
    idle.require("S,END,0");
    Rig disconnected(right); disconnected.calibrate();
    disconnected.sendLine("R,255,300"); disconnected.ctrl.disconnect();
    disconnected.require("S,OFF,0,0,-1,0,0"); assert(!disconnected.duty);
    std::cout << (right ? "right A4988" : "left L298N") << " controller scenarios PASS\n";
}

// Replay the actual Windows player's event times with a stationary virtual hand at guard.
// The 20 ms hand updates and heartbeats are synthetic. No device or network is opened.
int replay(bool leftOnly) {
    Rig left(false), right(true);
    left.calibrate();
    if (!leftOnly) right.calibrate();
    int at, previous = 0, count[2] = {}, ends[2] = {};
    std::string side, command;
    while (std::cin >> at >> side >> command) {
        if (at < previous || at > 600000 || (side != "Left" && side != "Right")) return 2;
        left.run(at-previous, true, true);
        if (!leftOnly) right.run(at-previous, true, true);
        previous = at;
        int i = side == "Right";
        if (leftOnly && i) continue; // game still logs the right VR hand's actions
        Rig &arm = i ? right : left;
        arm.sendLine(command);
        if (command == "N") {
            arm.require("S,FREE,0,0,350,3,1"); ++ends[i];
        } else {
            arm.require("S,GRIP,100,0,350,3,1"); ++count[i];
        }
    }
    if (!std::cin.eof() || !count[0] || !ends[0] || (!leftOnly && (!count[1] || !ends[1]))) return 3;
    if (leftOnly && (count[1] || ends[1] || right.steps || right.duty)) return 4;
    for (auto arm : {&left, &right}) {
        if (leftOnly && arm == &right) continue;
        arm->sendLine("X"); arm->require("S,OFF,0,0,-1,0,0");
    }
    std::cout << "PASS at " << at << " ms: grip L=" << count[0] << " R=" << count[1]
              << ", N L=" << ends[0] << " R=" << ends[1]
              << (leftOnly ? ", final X left OFF, right unused\n" : ", final X both OFF\n");
    return 0;
}

#ifdef _WIN32
// Optional real-time loopback endpoint for the Unity EditMode integration test.
int serve(bool right, int port) {
    WSADATA w;
    if (WSAStartup(MAKEWORD(2,2), &w)) return 2;
    SOCKET server = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    sockaddr_in local = {};
    local.sin_family = AF_INET; local.sin_port = htons((u_short)port);
    local.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    if (bind(server, (sockaddr*)&local, sizeof local) || listen(server, 1)) return 3;
    SOCKET client = accept(server, nullptr, nullptr);
    if (client == INVALID_SOCKET) return 4;
    u_long nonblocking = 1;
    ioctlsocket(client, FIONBIO, &nonblocking);
    BOOL noDelay = TRUE;
    setsockopt(client, IPPROTO_TCP, TCP_NODELAY, (const char *)&noDelay, sizeof noDelay);
    Rig rig(right);
    auto start = GetTickCount64();
    int report = -100;
    while (GetTickCount64() - start < 30000) {
        int target = (int)(GetTickCount64() - start);
        rig.run(target - (int)rig.now(), false);
        char buf[512];
        int n = recv(client, buf, sizeof buf, 0);
        if (!n || (n < 0 && WSAGetLastError() != WSAEWOULDBLOCK)) break;
        if (n > 0) {
            std::cout.write(buf,n).flush();
            for (int i = 0; i < n; i++) rig.byte(buf[i]);
        }
        if (target - report >= 50) { rig.ctrl.status(); report = target; }
        if (!rig.events.empty()) {
            int size = (int)rig.events.size();
            if (send(client, rig.events.c_str(), size, 0) != size) return 5;
            rig.events.clear();
        }
        Sleep(1);
    }
    rig.ctrl.disconnect();
    closesocket(client); closesocket(server); WSACleanup();
    return rig.duty != 0;
}
#endif

int main(int argc, char **argv) {
    if (argc == 2 && std::string(argv[1]) == "--replay") return replay(false);
    if (argc == 2 && std::string(argv[1]) == "--replay-left") return replay(true);
#ifdef _WIN32
    if (argc == 3) return serve(argv[1][0] == 'R', atoi(argv[2]));
#endif
    test(false); test(true);
}
