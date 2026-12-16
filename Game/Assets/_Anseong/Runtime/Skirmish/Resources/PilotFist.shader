Shader "Anseong/PilotFist"
{
 Properties
 {
   _MainTex ("v066", 2D) = "white" {}
   _Link ("Link", Range(0,1)) = 1
   _Solid ("Armor", Range(0,1)) = 0
   _ScanTime ("Time", Float) = 0
   _Example ("Example hand", Float) = 0
 }
 SubShader
 {
  Tags { "Queue"="Transparent" "RenderType"="Transparent" }
  Cull Back
  CGINCLUDE
  #include "UnityCG.cginc"
  sampler2D _MainTex;
  float _Link, _Solid, _ScanTime, _Example;
  struct Input {
    float4 vertex:POSITION;
    float3 normal:NORMAL;
    float2 tex:TEXCOORD0;
    float3 bary:TEXCOORD1;
    UNITY_VERTEX_INPUT_INSTANCE_ID
  };
  struct Output {
    float4 pos:SV_POSITION;
    float3 p:TEXCOORD0;
    float3 N:TEXCOORD1;
    float3 V:TEXCOORD2;
    float3 b:TEXCOORD3;
    float2 tex:TEXCOORD4;
    UNITY_VERTEX_OUTPUT_STEREO
  };
  Output vert(Input v)
  {
    Output o;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_OUTPUT(Output,o);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.pos=UnityObjectToClipPos(v.vertex);
    o.p=v.vertex.xyz*float3(1,1,-1);
    o.V=-UnityObjectToViewPos(v.vertex.xyz);
    o.N=normalize(mul((float3x3)UNITY_MATRIX_IT_MV,v.normal));
    o.b=v.bary;
    o.tex=v.tex;
    return o;
  }
  float4 depthOnly(Output i):SV_Target {return 0;}
  float drawLine(float x,float width){
     return 1-smoothstep(width,width+max(.00001,fwidth(x)),abs(x));
  }
  float4 frag(Output i):SV_Target {
     UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
     float3 p=i.p,b=i.b;
     float3 N=normalize(i.N),V=normalize(i.V),R=reflect(-V,N);
     float3 paint=tex2D(_MainTex,i.tex).rgb;
     float tick=_ScanTime,link=_Link;
     float metal=dot(paint,float3(.25,.65,.10));
     float fres=pow(max(0.,1.-abs(dot(N,V))),2.1);
     float top=.50+.48*N.y;
     float key=smoothstep(.05,.88,R.y);
     float strip=1.-smoothstep(.028,.18,abs(R.y-.57));
     float side=pow(abs(R.x),8.);
     float spec=pow(max(.0,dot(R,normalize(float3(.24,.81,-.48)))),22.);
     float highlights=.12*key+.45*strip+.83*spec+.12*side;
     float3 white=float3(1.,.969,.902);
     float3 gold=float3(1.,.445,.097);
     float3 steel=paint*(.33+1.5*top)+float3(.018,.019,.022)*top;
     steel+=float3(.97,.97,1.)*(.17+sqrt(metal))*highlights+white*(fres*.23);
     steel+=gold*(side*.085+.041*max(0.,-N.y));
     steel=steel/(.92+steel*.80);
     float3 px=b/max(float3(.0001,.0001,.0001),fwidth(b));
     float etch=1.-smoothstep(0.,.66,min(min(px.x,px.y),px.z));
     if(_Example>0)
     {
         float ink=.18+.72*fres+.24*etch;
         return float4(.035,.91,1.0,saturate(ink)*_Example);
     }
     float joint=1.-smoothstep(.65,1.7,min(min(px.x+px.y,px.y+px.z),px.x+px.z));
     float pulse=.19+.81*link;
     float s=p.z-(.37-.59*frac(tick*.42));
     float beam=drawLine(s,.00062);
     float trail=exp(-abs(s)*77.);
     float wrist=drawLine(p.z-.038,.00057);
     float rib=drawLine(p.z-.043,.00015);
     float wash=.5+.5*cos(tick*2.2+32.*p.z);
     float3 glass=white*(.012+.076*top*top+metal*.56+highlights*(.15+sqrt(metal)*.51));
     glass+=white*(fres*.88+etch*(.063+.094*wash)+joint*.14);
     glass+=lerp(white,gold,.36+link*.52)*(beam*.74+.31*trail);
     // Keep the v066 illuminated inlays, warming them on acquisition.
     float inlay=smoothstep(.055,.31,min(paint.b,paint.g)-paint.r);
     glass+=gold*(wrist+.56*rib)*pulse;
     glass=lerp(glass,float3(1.,.465,.097)*(.54+.62*link),inlay);
     steel=lerp(steel,gold*.76,inlay);
     float opacity=clamp(.47+fres*.61+.19*metal+.23*etch+.24*joint+.54*beam+.17*trail+wrist*.67+rib*.45,.0,1.);
     opacity+=inlay*.35;
     opacity*=1.-smoothstep(.144,.262,p.z)*.87;
     opacity*=smoothstep(.036,.121,i.V.z);
     return float4(lerp(glass,steel,_Solid),lerp(saturate(opacity),1,_Solid));
  }
  ENDCG
  Pass
  {
   ColorMask 0
   ZWrite On
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment depthOnly
   #pragma multi_compile_instancing
   ENDCG
  }
  Pass
  {
   ZTest LEqual
   ZWrite Off
   Blend SrcAlpha OneMinusSrcAlpha
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   ENDCG
  }
 }
}
