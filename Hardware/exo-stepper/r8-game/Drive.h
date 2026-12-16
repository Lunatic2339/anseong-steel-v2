#pragma once
#include <esp_timer.h>
#include <driver/gpio.h>

// L298N x 2 coils on one unloaded shaft. The ESP timer runs independently
// of loop(), Wi-Fi and I2C. It cannot replace an external power cutoff.
class Drive {
    const int pins[4]={25,26,27,14};
    int phase=0;
    bool ready=false;
    volatile bool trip=false;
    portMUX_TYPE gate=portMUX_INITIALIZER_UNLOCKED;
    int64_t expires=0, hardEnd=0;
    bool parked=false;
    esp_timer_handle_t timer=nullptr;
    void disable() {
        gpio_set_level(GPIO_NUM_32,0); gpio_set_level(GPIO_NUM_33,0);
    }
    static void timeout(void* arg) {
        auto& m=*static_cast<Drive*>(arg);
        portENTER_CRITICAL(&m.gate);
        int64_t now=esp_timer_get_time();
        if (m.expires && (now>=m.expires || now>=m.hardEnd)) {
            m.disable();
            m.expires=0;
            m.trip=true;
        }
        portEXIT_CRITICAL(&m.gate);
    }
    bool apply(bool brake) {
        // Brake = equal inputs on both bridges. No step or powered rewind.
        const uint8_t pattern[8]={5,4,6,2,10,8,9,1};
        for (int i=0;i<4;++i)
            if (!ledcWrite(pins[i],(!brake && (pattern[phase]&(1<<i))) ? 204 : 0)) return false;
        return true;
    }
public:
    uint8_t duty=0;
    void begin() {
        pinMode(32,OUTPUT); pinMode(33,OUTPUT); disable();
        for (int pin : pins) if (!ledcAttach(pin,20000,8) || !ledcWrite(pin,0)) return;
        esp_timer_create_args_t args{};
        args.callback=timeout; args.arg=this; args.name="AtlasOff";
        ready=esp_timer_create(&args,&timer)==ESP_OK && esp_timer_start_periodic(timer,5000)==ESP_OK;
    }
    bool good() const { return ready && !trip; }
    void off() {
        portENTER_CRITICAL(&gate);
        disable();
        parked=false;
        expires=0;
        portEXIT_CRITICAL(&gate);
        if (!duty) return;
        duty=0;
        for (int pin : pins) if (!ledcWrite(pin,0)) ready=false;
    }
    void drive(uint8_t) { off(); } // OTA callbacks may only disable
    void feed() {
        portENTER_CRITICAL(&gate);
        int64_t now=esp_timer_get_time();
        if (expires && !trip && now<expires) expires=now+80000;
        portEXIT_CRITICAL(&gate);
    }
    // Both inputs low on both H bridges. No step or holding current.
    // Keep the independent liveness timer even in passive park.
    bool park() {
        off();
        if (!good() || !apply(true)) { ready=false; off(); return false; }
        portENTER_CRITICAL(&gate);
        hardEnd=INT64_MAX;
        expires=esp_timer_get_time()+80000;
        parked=true;
        if (trip || gpio_set_level(GPIO_NUM_32,1)!=ESP_OK || gpio_set_level(GPIO_NUM_33,1)!=ESP_OK) {
            ready=false; disable();
        }
        portEXIT_CRITICAL(&gate);
        if (!good()) off();
        return good();
    }
    bool start(bool brake) {
        if (!good() || parked || duty || !apply(brake)) { ready=false; off(); return false; }
        portENTER_CRITICAL(&gate);
        int64_t now=esp_timer_get_time();
        hardEnd=now+(brake ? 125000 : 2610000);
        expires=now+80000;
        duty=brake?255:204;
        if (trip || gpio_set_level(GPIO_NUM_32,1)!=ESP_OK || gpio_set_level(GPIO_NUM_33,1)!=ESP_OK) {
            ready=false; disable();
        }
        portEXIT_CRITICAL(&gate);
        if (!good()) off();
        return good();
    }
    bool step() {
        if (!good() || duty!=204) { off(); return false; }
        phase=(phase+7)%8; // existing station default direction, no attached line
        if (!apply(false)) { ready=false; off(); return false; }
        return true;
    }
} motor;
