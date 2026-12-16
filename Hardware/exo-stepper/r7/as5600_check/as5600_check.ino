#include <Arduino.h>
#include <Wire.h>

// Left board, USB only. No motor enable command, no sensor configuration writes.
constexpr uint8_t address = 0x36;
constexpr int sda = 21, scl = 22;
bool bus = false;
uint32_t sequence = 0;

void setup() {
    for (int pin : {32,33,25,26,27,14}) {
        pinMode(pin,OUTPUT);
        digitalWrite(pin,LOW);
    }
    Serial.begin(115200);
    bus = Wire.begin(sda,scl,100000);
    if (bus) Wire.setTimeOut(10);
}

bool readRegister(uint8_t reg, uint8_t *values, size_t count) {
    Wire.beginTransmission(address);
    Wire.write(reg); // Select the read pointer only.
    if (Wire.endTransmission(false)!=0 || Wire.requestFrom(address,count)!=count) return false;
    for (size_t i=0; i<count; ++i) {
        int value=Wire.read();
        if (value<0) return false;
        values[i]=(uint8_t)value;
    }
    return true;
}

const char *field(int status) {
    if ((status&0x18)==0x18) return "STATUS_INVALID";
    if (status&0x10) return "FIELD_WEAK";
    if (status&0x08) return "FIELD_STRONG";
    return status&0x20 ? "MAG_OK" : "NO_MAGNET";
}

void loop() {
    // Compare standard and fast mode without changing wiring or persisting any settings.
    int khz = ((sequence/20)&1) ? 400 : 100;
    int ack=-1, status=-1, raw=-1, agc=-1, magnitude=-1;
    const char *result="BUS_INIT";
    int dataHigh=digitalRead(sda), clockHigh=digitalRead(scl);
    static bool speedSet=false;
    if (sequence%20==0) speedSet=bus && Wire.setClock(khz*1000);
    if (speedSet) {
        Wire.beginTransmission(address);
        ack=Wire.endTransmission(true);
        result=ack==2 ? "NO_ACK" : ack==5 ? "TIMEOUT" : "BUS_ERROR";
        if (ack==0) {
            uint8_t bytes[3];
            result="READ_ERROR";
            if (readRegister(0x0B,bytes,3)) {
                status=bytes[0];
                raw=((bytes[1]&15)<<8)|bytes[2];
                result=field(status);
                if (readRegister(0x1A,bytes,3)) {
                    agc=bytes[0];
                    magnitude=((bytes[1]&15)<<8)|bytes[2];
                }
            }
        }
    }
    Serial.printf("AS56,L,%lu,%d,%d,%d,%d,%d,%d,%d,%d,%s\n",
        (unsigned long)sequence++,khz,dataHigh,clockHigh,ack,status,raw,agc,magnitude,result);
    delay(100);
}
