#include "Contact.h"
#include <assert.h>
#include <string.h>
#include <stdio.h>
int main(){
    for(char hand : "LR"){
        if (!hand) break;
        atlas::Model a(hand);
        unsigned now=1,id=0;
        auto advance=[&](unsigned n){
            for(unsigned j=0;j<n;j+=5){ now+=5; a.observe(now,1234,true); }
        };
        auto send=[&](int kind,int mm,int ms=0){
            advance(20);
            uint8_t m[12]={uint8_t(kind),uint8_t(ms),uint8_t(mm),uint8_t(mm>>8)};
            ++id;memcpy(m+4,&id,4);memcpy(m+8,&now,4);
            return a.receive(m,now);
        };
        assert(send(1,680));
        assert(send(2,280));
        assert(a.valid);
        for(int i=0;i<10;i++) assert(send(8,280));
        assert(!send(hand=='L'?5:4,280,hand=='L'?90:120));
        assert(send(hand=='L'?4:5,280,hand=='L'?120:90));
        assert(send(8,280) && !strcmp(a.request,"100"));
        for(int i=0;i<16;i++) assert(send(8,280));
        assert(!strcmp(a.state,"HOLD"));
        for(int i=1;i<=40;i++) assert(send(8,280+i*10));
        for(int i=0;i<10;i++) assert(send(8,680));
        bool recovered=false;
        for(int i=1;i<=40;i++){
            assert(send(8,680-i*10));
            recovered|=!strcmp(a.request,"80");
        }
        assert(recovered);
        for(int i=0;i<30;i++) assert(send(8,280));
        assert(!strcmp(a.state,"HOLD"));
        advance(85);
        assert(!strcmp(a.state,"CHECK_HOLD"));
        assert(send(3,0));
        assert(send(9,0));
        assert(!strcmp(a.state,"HOLD") && a.latched);
        assert(send(8,280));
        assert(a.latched && !strcmp(a.request,"-"));
        a.observe(now+5,100,false);
        assert(!strcmp(a.state,"CHECK_HOLD"));
        printf("PASS %c impact=100 recover=80 idle=HOLD gap=CHECK_HOLD endLatched=yes sensorFault=CHECK_HOLD\n",hand);
    }
}
