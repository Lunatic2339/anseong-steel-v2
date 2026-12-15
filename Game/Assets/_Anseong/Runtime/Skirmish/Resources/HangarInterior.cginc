// 셰이더 입력은 좌석 기준이다. 눈별 화면 좌표에 의존하지 않아 고개를 돌려도 설비가 따라오지 않는다.
sampler2D _Steel, _Print, _Mech;
float _Clock;

float glowLine(float x, float width)
{
    return 1-smoothstep(width, width+max(fwidth(x),.0004), abs(x));
}

float3 diagnostic(float2 uv)
{
    float2 q=(uv-.5)*float2(2,1);
    float2 bodyUV = saturate(q+float2(.5,.46));
    float3 model = tex2D(_Mech,bodyUV).rgb;
    float2 offset = max(fwidth(bodyUV)*.72,.0014);
    float3 dx = tex2D(_Mech,bodyUV+float2(offset.x,0)).rgb-model;
    float3 dy = tex2D(_Mech,bodyUV+float2(0,offset.y)).rgb-model;
    float ink=saturate(dot(abs(dx)+abs(dy),float3(1.25,4.1,.95)));
    float2 cell=abs(frac(q*18+.5)-.5)/max(fwidth(q*18),.001);
    float grid=1-smoothstep(.12,.79,min(cell.x,cell.y));
    float r=length(q);
    float track=glowLine(r-.349,.0011)+glowLine(r-.363,.00081);
    float3 glyphs=tex2D(_Print,float2(uv.x,.5+.5*uv.y)).rgb;
    float sweep=.67-1.34*frac(_Clock*.189);
    float scan=exp(-48*abs(q.y-sweep));
    float wash=scan*saturate(1-abs(q.x)*3.0);
    float3 display=float3(.005,.009,.011)+grid*.021+track*.061;
    display+=float3(1,.918,.79)*(model.r*.44+ink*.70);
    display+=float3(1,.41,.086)*wash*(.53+ink*1.4);
    display+=glyphs*.77;
    display+=float3(1,.48,.16)*.12*exp(-6*r);
    float reflection=smoothstep(.94,1.,sin(6.1*q.x+4.2*q.y+.34));
    return display+reflection*.013;
}

float3 turbine(float2 uv)
{
    float2 p=2*uv-1;
    float r=length(p);
    float a=atan2(p.y,p.x+.00001);
    float dr=max(.002,fwidth(r));
    float radial=smoothstep(.18,.83,r);
    float angle=9*(a-_Clock*.61-.68*r);
    float blade=smoothstep(-.34,-.21,cos(angle));
    float highlight=pow(saturate(.5+.5*sin(angle)),10.);
    float3 metal=float3(.19,.215,.235)*(.27+.73*highlight)*(.35+.65*radial);
    float3 gas=float3(.19,.054,.006)*(.19+.81*radial);
    gas+=float3(1,.38,.056)*glowLine(r-.727,.012)*.82;
    metal*=.53+.64*pow(saturate(.5+p.y*.54),2.);
    metal+=float3(.145,.086,.052)*pow(saturate(1.-abs(p.y-.4)),6.);
    float3 disk=lerp(gas,metal,blade);
    disk*=.24+.76*(1-smoothstep(.58,.89,r));
    float3 hub=float3(.062,.068,.071)*(.8+.4*sin(a+1.1));
    hub+=float3(1,.384,.06)*glowLine(r-.132,.013)*.82;
    hub*=.48+.52*smoothstep(-dr,dr,r-.08);
    disk=lerp(hub,disk,smoothstep(.19,.19+dr,r));
    float2 mesh=abs(frac(float2(p.x+p.y,p.y-p.x)*16+.5)-.5);
    disk*=.53+.47*smoothstep(.019,.18,min(mesh.x,mesh.y));
    disk+=float3(.35,.19,.07)*glowLine(r-.895,.012);
    return disk*(1-smoothstep(.9,.95,r))+.004;
}

float3 dial(float2 uv)
{
    float2 p=uv*2-1;
    float r=length(p);
    float a=atan2(p.x,p.y+.00001);
    float3 panel=float3(.018,.022,.024);
    float3 face=float3(.53,.474,.34)*(.71+.23*p.y);
    float tick=(1-smoothstep(.14,.47,abs(sin(14*a))))*step(.56,r)*step(abs(a),2.45);
    face*=1-.93*tick;
    face=lerp(face,float3(.68,.122,.011),glowLine(a-.77-.036*sin(2*_Clock),.043)*step(r,.65));
    face*=smoothstep(.10,.13,r);
    panel+=float3(.27,.232,.19)*glowLine(r-.925,.023);
    return lerp(panel,face,1-smoothstep(.766,.81,r));
}

float3 hardware(float2 uv, float3 p, float layer, float3 normal)
{
    UNITY_BRANCH if (layer==19) return diagnostic(uv);
    UNITY_BRANCH if (layer==20) return turbine(uv);
    UNITY_BRANCH if (layer==22) return dial(uv);
    if(layer==16) return float3(1,.46,.098)+float3(0,.175,.25)*sin(uv.x*3.14159)*sin(uv.y*3.14159);
    if(layer==17) return float3(1,.889,.698);
    if(layer==21) return float3(1,.396,.063)*(.55+.44*sin(3*_Clock+floor((p.z+p.y)*10)*1.34));
    // 왼쪽 위부터 문, 배전반, 철판, 환기구 순으로 한 텍스처를 나눠 쓴다.
    float2 cell=float2(fmod(layer,2),1-step(9.5,layer));
    float2 atlas=(lerp(.012,.988,uv)+cell)*.5;
    float2 nearEdge=min(uv,1-uv);
    float joint=min(nearEdge.x,nearEdge.y);
    float3 n=normalize(normal);
    if(dot(n,p)>0) n=-n;
    float3 axis=abs(n);
    float2 st=float2(dot(p,float3(.53,.012,.69)),dot(p,float3(.081,.89,.192)));
    float2 grain=abs(frac(st*.52)*2.-1.);
    float3 base=tex2D(_Steel,layer<11.5 ? atlas : grain*.362+.062).rgb;
    float dust=lerp(.57,1.25,saturate(base.r*3.7));
    float bevel=1-smoothstep(.002,.008,joint);
    float3 material=base*float3(.71,.807,.882);
    if(layer>=11.5) {
        material=float3(.066,.075,.086);
        if(layer>12.5) material=float3(.20,.215,.238);
        if(layer>13.5) material=float3(.56,.19,.022);
        if(layer>14.5) material=float3(.017,.019,.021);
        material*=dust;
    }
    if(abs(layer-18)<.5)
    {
        float count=p.y < -1.6 && p.z<0 ? 16 : (p.y > 1.6 || p.y < -1.6 ? 9 : 5);
        float stripe=smoothstep(.39,.48,frac(uv.x*count+uv.y*.47));
        material=lerp(float3(.017,.017,.016),float3(.893,.413,.052),stripe)*dust;
    }
    float2 bay=abs(float2(abs(p.x)-2.87,frac((p.z-2.63)/2.14+.5)*2.14-1.07));
    float wallDist=length(float3(bay,max(0,abs(p.y-.35)-.304)));
    float ceilingDist=length(float2(abs(p.x)-1.68,p.y-1.75));
    float rear=length(float2(abs(abs(p.x)-1.73),p.z+3.625));
    float3 orange=float3(1,.325,.056);
    float3 light=float3(.184,.218,.256)*(.78+.52*smoothstep(-3,2.1,p.z));
    light+=float3(.55,.63,.71)*smoothstep(-.9,3.8,p.z)*(.57+.56*axis.z);
    light+=float3(.55,.536,.5)*exp(-ceilingDist*1.27);
    light+=orange*1.77*exp(-wallDist*3.05);
    light+=orange*1.34*exp(-rear*3.4);
    light+=float3(.84,.80,.73)*exp(-length(float3(p.x*.51,p.y-1.6,p.z+3.7))*1.35);
    light+=float3(.73,.73,.715)*exp(-length(float3(abs(p.x)-3.12,p.y-1.0,p.z-1.56))*1.95);
    float shape=.47+.60*abs(dot(n,normalize(float3(.5,1,.32))));
    float3 reflection=reflect(normalize(p),n);
    float side=pow(saturate(abs(reflection.x)),16);
    float band=1-smoothstep(.028,.185,abs(reflection.y-.55));
    float slit=1-smoothstep(.025,.18,abs(.72-reflection.z));
    float spec=.14*side+.38*band+.36*slit;
    float wallLight=length(float3(abs(p.x)-3.04,p.y-.99,p.z-1.56));
    float workLight=length(float3(abs(p.x)-3.08,p.y-.73,p.z+.58));
    float ceiling=length(float2(p.y-1.75,abs(p.x)-1.685));
    float ao=(.56+.44*smoothstep(-1.62,-.71,p.y))*(1-.20*smoothstep(3.17,3.46,abs(p.x)));
    float3 outputColor=(material*shape+.033*bevel)*light*ao;
    float3 spill=orange*(.134*exp(-wallDist*3.8)+.128*exp(-rear*5));
    float sun=exp(-max(0.,ceiling-.09)*8.);
    spill+=float3(1,.82,.60)*(.135*sun+.173*exp(-wallLight*4.6)+.097*exp(-workLight*4.6));
    if(layer>=12 && layer<=15) {
        float3 sheen=spec*float3(.62,.75,.86)*(.28+.72*smoothstep(-2.8,2.9,p.z));
        sheen+=orange*(.142*pow(saturate(abs(reflection.y)),8)+.23*side);
        float edgeLight=pow(saturate(1.-abs(dot(n,normalize(p)))),3);
        outputColor+=((sheen*.65+edgeLight*.074)*ao*dust)*(layer==15?.18:(layer==12?.51:1.));
    }
    else if(layer<12) {
        float trim=smoothstep(.018,.11,joint);
        float edgeWear=saturate(material.r*4)*(.82+spec*.48);
        outputColor=outputColor*(.57+.43*trim)+edgeWear*light*.043;
    }
    if(layer>23.5)
    {
        float k=layer-24;
        float2 mark=float2((uv.x+fmod(k,2))*.5,.5-(floor(k*.5)+1-uv.y)*.125);
        float3 decal=tex2D(_Print,mark).rgb;
        if(layer==28) clip(decal.r-.14);
        outputColor=(.009+decal*(.37+light*.51))*dust;
    }
    return outputColor+spill;
}
