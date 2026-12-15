// 대기 격납고. 모든 위치는 좌석 기준이며 조명도 벽과 함께 고정된다.
sampler2D _Brick, _Trim, _Shutter, _Concrete, _Window, _Door;
sampler2D _Steel, _Stencil, _Mech;
float _Clock;

float3 sodium() { return float3(1,.378,.098); }

// 창 아래 작업대와 셔터 위 등갓에서 아래쪽으로만 떨어지는 빛.
float workPool(float3 d)
{
    float h = max(.0,-d.y);
    return smoothstep(-.06,.12,-d.y) * (1-smoothstep(.29,.63,length(d.xz)/(.42+h)))
        / (.32+dot(d,d));
}

float3 yardFloor(float3 p)
{
    float2 uv = p.xz;
    float3 slab = tex2D(_Concrete,uv*.236).rgb;
    float patch = noise(uv*1.65)*.66 + noise(uv*7.4)*.34;
    float ripple = noise(uv*float2(22,92))-.5;
    float wet = smoothstep(.28,.68,patch);
    float x = abs(p.x)+ripple*.02;
    float2 tile=abs(frac(uv/float2(2.5,2.8)+.5)-.5);
    float groove=.37+.63*smoothstep(.0004,.0029,min(tile.x,tile.y));
    // 야드의 낡은 황색선은 문턱 부근에만 남긴다.
    float chalk = (1-smoothstep(.028,.037,abs(x-2.31))) * smoothstep(-1.8,1.85,p.z)
                * smoothstep(.17,.48,patch+ripple*.56);
    slab=lerp(slab,slab*float3(1.62,.79,.11),chalk);
    float opening = smoothstep(-1.65,3.28,p.z)*(1-smoothstep(1.28,3.26,x));
    float3 floorLight=float3(.013,.016,.018) + opening*float3(.084,.097,.113);
    float3 floorColor=slab*floorLight*groove*(.86-.37*wet);
    // 물기에는 바깥 하늘과 셔터 밑의 가느다란 불빛만 비친다.
    float2 reflectUV=float2(.5+p.x*.130,.053+.074*(2.75-p.z))+ripple*float2(.013,.052);
    float3 yard=tex2D(_MainTex,saturate(reflectUV)).rgb;
    floorColor+=yard*(.035+wet*.37)*opening;
    float streak=abs(p.x-.48)+ripple*.39;
    float gap=(1-smoothstep(1.14,1.66,streak))*exp(-abs(p.z+3.79+ripple*.056)*2.9);
    float side=exp(-abs(p.x+2.2+ripple*.18)*4.9-abs(p.z-.08)*1.7);
    floorColor+=sodium()*(.078*gap+.047*side)*(.12+.92*wet)*(.64+ripple*.57);
    float underBench=smoothstep(2.35,2.86,-p.x)*(1-smoothstep(1.1,1.46,abs(p.z+.26)));
    return floorColor*(1-.79*smoothstep(2.54,3.41,x))*(1-.73*underBench);
}

float3 drawing(float2 uv)
{
    float2 q=clamp((uv-.5)*float2(.72,1.20)+float2(.5,.425),.005,.995);
    float3 a=tex2D(_Mech,q).rgb;
    float2 stepSize=max(fwidth(q)*.72,.0014);
    float3 dx=tex2D(_Mech,q+float2(stepSize.x,0)).rgb-a;
    float3 dy=tex2D(_Mech,q+float2(0,stepSize.y)).rgb-a;
    float stroke=saturate(dot(abs(dx)+abs(dy),float3(2,7,1)));
    float ink=saturate(stroke+.13*step(.01,a.g)+.42*a.r);
    float form=tex2D(_Stencil,float2(.5+.5*uv.x,uv.y*.5)).r;
    return float3(.41,.355,.239)*(1-max(ink,form)*.86);
}

float3 exhaust(float2 uv)
{
    float2 q=uv*2-1;
    float r=length(q);
    float a=atan2(q.y,q.x+.00001);
    float blade=cos(6*(a-.47*_Clock-.29*r));
    float louver=.11+.89*smoothstep(-.36,-.26,blade);
    float guard=abs(frac(8*r)-.5);
    float crossbar=1-smoothstep(.012,.028,min(abs(q.x+q.y),abs(q.x-q.y)));
    float3 lit=float3(.035,.028,.019)*(.5+.44*q.y);
    float3 disk=lit*louver*(.14+.86*smoothstep(.14,.19,r))*(.15+.85*smoothstep(.015,.081,guard));
    disk=lerp(disk,.0015,crossbar*.94);
    float shell=1-smoothstep(.883,.91,r);
    return lerp(float3(.002,.0022,.0023),disk,shell)+.009*(1-smoothstep(.005,.017,abs(r-.94)));
}

float3 millSurface(float2 uv, float3 p, float layer, float3 normal)
{
    UNITY_BRANCH if(layer==1) return yardFloor(p);
    UNITY_BRANCH if(layer==13) return exhaust(uv);
    float3 n=normalize(normal);
    if(dot(n,p)>0) n=-n;
    float x=abs(p.x), z=p.z;
    float3 bench=p-float3(-2.86,.81,.08);
    float3 door=p-float3(.48,1.58,-3.58);
    float3 entry=p-float3(-2.12,.77,-3.70);
    float3 ember=sodium();
    if(layer==14) return float3(1,.55,.188)*(.62+.21*sin(uv.x*3.141593));
    if(layer==15) return ember*(.04+.29*noise(float2(p.x*7,_Clock*.48)))*smoothstep(0,.13,min(uv.x,1-uv.x));
    if(layer==16) return float3(.49,.033,.004)*(.89+.11*sin(_Clock*2));
    float2 wall=abs(n.x)>.68?p.zy:p.xy;
    float2 tex=abs(n.y)>.68?p.xz:wall;
    float2 grain=float2(dot(p,float3(.63,.013,.52)),dot(p,float3(.18,.9,.06)));
    float3 wear=tex2D(_Concrete,grain*.6).rgb;
    float rust=saturate(3.2*wear.r+noise(grain*4)*.67-.61);
    float2 edges=min(uv,1-uv);
    float joint=min(edges.x,edges.y);
    float3 base=tex2D(_Trim,tex*float2(.42,.27)).rgb;
    float metal=0;
    UNITY_BRANCH if(layer==2)
    {
        // 출격 격납고의 벽돌 줄눈을 바닥에서부터 양옆으로 잇는다.
        float3 brick=tex2D(_Brick,(wall+float2(0,1.62))*float2(.244,.318)).rgb;
        float soot=saturate(.29+noise(wall*float2(3.5,.66))*.77+noise(wall*8)*.21);
        base=lerp(brick,dot(brick,float3(.31,.56,.13)).xxx,.40)*soot;
        base*=.52+.48*smoothstep(-1.4,-.7,p.y);
    }
    else if(layer==3) base*=.72;
    else if(layer==4)
    {
        // ArenaShutter와 동일한 텍스처의 실제 셔터 구간.
        base=tex2D(_Shutter,float2(uv.x,lerp(.012,.572,uv.y))).rgb;
        base*=.43+.41*smoothstep(.01,.28,joint);
        base*=.84+.16*noise(float2(uv.x*58,uv.y*3));
    }
    else if(layer==5)
    {
        float2 at=float2(lerp(.012,.985,uv.x),lerp(.011,.232,uv.y));
        float3 glass=tex2D(_Window,at).rgb;
        float2 pane=abs(frac(uv*float2(13,2))-.5);
        float clear=(1-smoothstep(.376,.46,pane.x))*(1-smoothstep(.40,.47,pane.y));
        float cloud=noise(float2(z*1.5,p.y*2.2))*.76+.15;
        // 고창 너머 가새 그림자와 위쪽 창틀 밑의 빗물 자국
        float truss=1-.78*(1-smoothstep(.06,.112,abs(frac((z+p.y*1.71)*.37)-.5)));
        float weather=.67+.41*noise(float2(z*34,p.y*1.1));
        float3 sky=tex2D(_MainTex,float2(.73+.11*uv.x,.80+.088*uv.y)).rgb;
        float3 wash=lerp(float3(.018,.019,.021),sky,.16)*smoothstep(-3.7,3.,z);
        float furnace=.66+.21*noise(float2(z*2,_Clock*.7))+.13*sin(z*1.2+_Clock*.24);
        wash+=ember*(p.x>0?.084:.021)*furnace*exp(-abs(z-.32)*.89)*(1-uv.y*.77);
        return glass*(.015+.19*cloud)+wash*(.31+.82*cloud)*clear*truss*weather;
    }
    else if(layer==6)
        base=tex2D(_Door,float2(lerp(.414,.651,uv.x),lerp(.015,.562,uv.y))).rgb*.46;
    else if(layer>=8 && layer<=11)
    {
        float3 paint=layer==8?float3(.079,.084,.082):layer==9?float3(.45,.243,.036):layer==10?float3(.013,.014,.014):float3(.111,.153,.119);
        base=lerp(paint,float3(.178,.072,.026),smoothstep(.67,.94,rust))*(.32+wear.r*3.7);
        metal=layer==10?.18:1.;
    }
    else if(layer==12) base=tex2D(_Steel,uv*.481+float2(.51,.51)).rgb;
    else if(layer==17) base=drawing(uv)*(.55+1.71*wear.r);
    else if(layer==18)
    {
        float mark=tex2D(_Stencil,float2(uv.x,uv.y*.5+.5)).r;
        base=lerp(float3(.035,.109,.064),float3(.74,.719,.57),mark*saturate(wear.r*4.9+.17));
    }
    else if(layer==19) base=wear.rgb*.54;
    else if(layer==20) base=float3(.26,.025,.011)*(.43+wear.r*2.72);

    float open=smoothstep(-1.94,3.48,z);
    float surface=saturate(.39+.51*n.z+.23*n.y);
    float under=smoothstep(-1.65,-.8,p.y);
    float shade=(.52+.48*under)*(1-.65*smoothstep(1.61,2.62,p.y));
    float3 light=float3(.025,.027,.029)+float3(.205,.22,.242)*open*surface;
    light+=ember*(.51*workPool(bench)+.155*workPool(door)+.118*workPool(entry));
    float windowLight=exp(-1.8*abs(x-3.26)-1.74*abs(p.y-1.18));
    light+=float3(.048,.051,.055)*windowLight;
    float3 color=base*light*shade;
    if(layer==2)
    {
        float column=abs(frac((z-2.62)/2.14+.5)-.5)*2.14;
        float frameShadow=1-.68*exp(-max(0,column-.105)*9)*step(3.36,x);
        float sillShadow=.43+.57*smoothstep(.0,.22,abs(p.y-1.05));
        color*=frameShadow*sillShadow;
    }
    if(layer==17) color+=float3(.074,.047,.022)*base;
    if(layer==8 || layer==11)
    {
        float corners=1-smoothstep(.001,.013,joint);
        color+=.011*corners*(.26+open)*saturate(wear.r*5-.33);
    }
    float3 view=normalize(p);
    float3 refl=reflect(view,n);
    float strip=pow(saturate(refl.z),14)*(.20+.80*open);
    float glint=pow(saturate(1-abs(dot(view,n))),4);
    color+=metal*(.38+2.13*wear.r)*(.045*strip+.011*glint+.015*pow(saturate(refl.y),16));
    float lamp=saturate(.028/(.028+dot(bench,bench))+.016/(.021+dot(entry,entry))+.021/(.027+dot(door,door)));
    color+=ember*(.083+.12*metal)*lamp;
    if(layer==8 || layer==11)
        color*=1-.70*step(.86,lamp);
    // 도장면의 좁은 부분에만 고창의 반사를 남긴다.
    float paneShine=pow(saturate(refl.y*.84+abs(refl.x)*.54),28);
    color+=metal*float3(.016,.017,.018)*paneShine;
    if(layer==18) color*=.68;
    if(layer==4)color+=ember*.038*exp(-uv.y*32);
    return color;
}
