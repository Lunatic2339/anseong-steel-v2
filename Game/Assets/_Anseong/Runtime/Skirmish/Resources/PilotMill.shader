Shader "Anseong/PilotMill" {
 Properties {
   _Brick ("Wall",2D)="white"{}
   _Shutter ("Door",2D)="white"{}
   _Trim ("Trim",2D)="white"{}
   _Concrete ("Yard",2D)="white"{}
   _Eye ("Origin",Vector)=(0,0,0,0)
 }
 SubShader { Pass {
 Cull Off
 CGPROGRAM
 #pragma target 3.5
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 sampler2D _Brick,_Trim,_Concrete,_Shutter;
 #pragma multi_compile_instancing
 float3 _Eye;
 struct Output {float4 pos:SV_POSITION;float3 world:TEXCOORD0;float3 n:TEXCOORD1;float2 uv:TEXCOORD2; nointerpolation float surface:TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO};
 Output vert(appdata_full i) {
   Output o;
   UNITY_SETUP_INSTANCE_ID(i);
   UNITY_INITIALIZE_OUTPUT(Output,o);
   UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
   o.surface=i.texcoord1.x;
   o.pos=UnityObjectToClipPos(i.vertex);
   o.world=i.vertex.xyz+_Eye;
   o.n=i.normal;
   o.uv=i.texcoord;return o;
 }
 float lamp(float2 p) {
    float d=max(0,-p.y);
    float h=smoothstep(-.22,.08,-p.y);
    float axial=exp(-abs(p.x)*1.7/(.51+d*.25))*h/(1.+.13*d*d);
    float pool=(1.-smoothstep(.1,1.4,abs(p.x)/(.86+d*.45)))*h/(1.+.18*d*d);
    return axial*.32+pool*.33+.22*exp(-length(p)*1.6);
 }
 float4 frag(Output i):SV_Target{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float surface=i.surface;
    float3 p=i.world;
    float x=abs(p.x),y=p.y,z=p.z;
    float3 n=normalize(i.n);
    float2 uv=abs(n.y)>.7?p.xz:abs(n.x)>.6?p.zy:p.xy;
    float3 b=tex2D(_Trim,uv*.22).rgb*float3(.75,.74,.74)+.026;
    float3 orange=float3(1,.395,.105);
    float grime=tex2D(_Concrete,uv*.14).r;
    float2 nearLamp=float2(x-16.34,y-33.6);
    float fac=exp(-abs(z+3.12)*.2);
    float pool=lamp(nearLamp)+lamp(nearLamp+float2(0,10.2));
    float top=lamp(float2(x-8.72,y-37.28));
    float3 glow=orange*(fac*pool*1.66+top*.95);
    float3 amb=float3(.049,.054,.063)*(.7+.5*saturate(y/32));
    amb*=.68+.33*abs(n.z)+.55*max(n.y,0);
    if(surface==1)b=float3(.6,.285,.047)*(.52+2.25*grime);
    if(surface==2){
      b=tex2D(_Brick,i.uv).rgb;
      b*=.63+.3*smoothstep(12.65,15.2,x);
    }
    if(surface==3)b=tex2D(_Trim,i.uv).rgb;
    if(surface==4) {
      b=tex2D(_Shutter,i.uv).rgb;
      float rib=smoothstep(.02,.17,frac(y*2.4));
      b*=(.54+.44*rib)*(.49+.48*(1-smoothstep(10.33,12.49,x)));
      b*=.71+.65*grime;
      glow=orange*(top*.6+.079*exp(-abs(y-29)*.21)*smoothstep(8.,13.,x));
      amb*=.75;
    }
    if(surface==5) {
      b=tex2D(_Concrete,p.xz*.19).rgb;
      glow=orange*.64*exp(-abs(z+.5)*.48)*(1-smoothstep(10,14,x));
    }
    if(surface==6)return float4(1,.68,.28,1);
    if(surface==7)b=float3(.36,.055,.018);
    if(surface==8)return float4(1,.22,.046,1);
    float3 color=b*(amb+glow);
    if(surface==0||surface==1)color+=pow(saturate(1-abs(dot(normalize(p-_Eye),n))),4)*(.01+glow*.067);
    color+=orange*(exp(-length(float2(x-12.84,y-30.62))*4.9)*.084*fac + .018*fac*exp(-length(float2(x-16.34,y-33.6))*.78));
    color+=float3(.0025,.0022,.0018)*saturate(length(_Eye-p)*.026);
    return float4(color,1);
 }
 ENDCG
 } } }
