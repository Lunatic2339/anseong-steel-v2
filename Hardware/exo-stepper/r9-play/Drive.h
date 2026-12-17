#pragma once
#include <esp_timer.h>
#include <driver/gpio.h>

// 17HS3430S + L298N. 코일을 켠 채 루프가 80ms 넘게 멈추면 타이머가 끈다.
class Drive {
    const int pins[4]={25,26,27,14};
    int phase=0, dir=7;             // 7: 원래 방향, 1: 반대
    bool ready=false, dragging=false;
    volatile bool trip=false;
    portMUX_TYPE gate=portMUX_INITIALIZER_UNLOCKED;
    int64_t expires=0;
    esp_timer_handle_t timer=nullptr;
    static void enable(int on) { gpio_set_level(GPIO_NUM_32,on); gpio_set_level(GPIO_NUM_33,on); }
    static void timeout(void* arg) {
        auto& m=*static_cast<Drive*>(arg);
        portENTER_CRITICAL(&m.gate);
        if (m.expires && esp_timer_get_time()>=m.expires) { enable(0); m.expires=0; m.trip=true; }
        portEXIT_CRITICAL(&m.gate);
    }
    bool apply(uint8_t power) {
        static const uint8_t pattern[8]={5,4,6,2,10,8,9,1};
        for (int i=0;i<4;++i)
            if (!ledcWrite(pins[i],(pattern[phase]&(1<<i)) ? power : 0)) return false;
        return true;
    }
public:
    uint8_t duty=0;
    void begin() {
        pinMode(32,OUTPUT); pinMode(33,OUTPUT); enable(0);
        for (int pin : pins) if (!ledcAttach(pin,20000,8) || !ledcWrite(pin,0)) return;
        esp_timer_create_args_t args{};
        args.callback=timeout; args.arg=this; args.name="PlayOff";
        ready=esp_timer_create(&args,&timer)==ESP_OK && esp_timer_start_periodic(timer,5000)==ESP_OK;
    }
    bool tripped() const { return trip; }
    bool reversed() const { return dir==1; }
    void setReversed(bool r) { dir=r ? 1 : 7; }
    void reverse() { dir=8-dir; }
    void off() {
        portENTER_CRITICAL(&gate);
        enable(0); expires=0;
        portEXIT_CRITICAL(&gate);
        dragging=false; duty=0;
        for (int pin : pins) ledcWrite(pin,0);
    }
    void drive(uint8_t) { off(); }  // 무선 업데이트가 부르는 것: 끄기만 한다
    void feed() {
        portENTER_CRITICAL(&gate);
        if (expires) expires=esp_timer_get_time()+80000;
        portEXIT_CRITICAL(&gate);
    }
    // 코일에 힘을 넣는다(지금 상 그대로). 타이머가 끊었던 것은 여기서 다시 푼다.
    bool start() {
        if (!ready || !apply(255)) return false;
        portENTER_CRITICAL(&gate);
        trip=false; expires=esp_timer_get_time()+80000; enable(1);
        portEXIT_CRITICAL(&gate);
        dragging=false; duty=255;
        return true;
    }
    // 지금 상을 줄인 힘으로 붙잡는다. 팽팽한 줄을 천천히 놓을 때 쓴다.
    bool hold(uint8_t power) {
        if (!ready || !apply(power)) return false;
        portENTER_CRITICAL(&gate);
        trip=false; expires=esp_timer_get_time()+80000; enable(1);
        portEXIT_CRITICAL(&gate);
        dragging=false; duty=power;
        return true;
    }
    bool step() {
        if (duty!=255) return false;
        phase=(phase+dir)&7;
        return apply(255);
    }
    // 코일을 묶어 둔다. 전류는 축이 돌 때만 흘러서, 팔을 뻗을 때 약한 끌림이 된다.
    void drag() {
        if (dragging) return;
        for (int pin : pins) ledcWrite(pin,0);
        portENTER_CRITICAL(&gate);
        expires=0; enable(1);
        portEXIT_CRITICAL(&gate);
        dragging=true; duty=0;
    }
} motor;
