#if UNITY_EDITOR || R7_GUARD_BENCH
using UnityEngine;

namespace Anseong.Haptics
{
    public sealed partial class GuardBench
    {
        Font type;
        GUIStyle label, input;
        static readonly Color bg = C(0x101720), panel = C(0x1c2734), ink = C(0xf2f5f8),
            accent = C(0xffb449), muted = C(0xaabacd), green = C(0x6fe1b7), dim = C(0x364655), red = C(0xff877c);
        static Color C(int rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
        void Box(float x,float y,float w,float h,Color col)
        {
            GUI.color=col;
            GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
            GUI.color=Color.white;
        }
        void Text(float x,float y,float w,float h,string str,int size,Color col,bool bold=false,TextAnchor align=TextAnchor.MiddleLeft)
        {
            label.fontSize=size;
            label.normal.textColor=col;
            label.fontStyle=bold ? FontStyle.Bold : FontStyle.Normal;
            label.alignment=align;
            GUI.Label(new Rect(x,y,w,h),str,label);
        }
        bool Button(float x,float y,float w,float h,string str,Color color,bool active=true)
        {
            var rect=new Rect(x,y,w,h);
            bool hover=active && rect.Contains(Event.current.mousePosition);
            Box(x,y,w,h,!active ? dim : hover ? Color.Lerp(color,Color.white,.15f) : color);
            Text(x,y,w,h,str,16,!active ? muted : color==dim ? ink : bg,true,TextAnchor.MiddleCenter);
            if (!active || !GUI.Button(rect,"",GUIStyle.none)) return false;
            GUI.FocusControl(null);
            return true;
        }
        void Stat(int i,string title,int value,string sub,Color color)
        {
            int x=40+i*324;
            Box(x,133,312,143,panel);
            Box(x,133,312,3,color);
            Text(x+20,144,270,28,title,17,muted,true);
            Text(x+17,168,90,70,value.ToString("00"),49,color,true);
            Text(x+96,190,180,36,"/ 05",19,muted);
            Text(x+20,237,280,28,sub,15,ink);
        }
        void SensorPanel()
        {
            bool live=link!=null && ticket!=null && sensorRaw>=0;
            bool stale=!live && sensorRaw>=0;
            Color color=sensorFault ? red : live ? green : stale ? accent : ink;
            string state=sensorFault ? "센서 오류" : live ? (loopPort!=0 ? "가상 수신" : "인식됨") :
                link!=null ? "확인 중" : stale ? "연결 해제" : "연결 대기";
            Box(530,20,470,96,panel);
            Box(530,20,4,96,color);
            Text(550,27,310,30,"엔코더  AS5600    /    "+state,18,color,true);
            Text(820,27,160,30,live ? sensorPort : "수신 중지",16,muted,false,TextAnchor.MiddleRight);
            string reading=sensorRaw<0 ? "USB 연결 후 표시" : (stale ? "마지막 수신  " : "원시값  ")+sensorRaw;
            Text(550,59,265,44,reading,sensorRaw<0 ? 19 : 23,live ? ink : muted,true);
            if (sensorRaw>=0)
                Text(825,59,155,44,(sensorRaw*360f/4096f).ToString("F1")+"°",26,live ? ink : muted,true,TextAnchor.MiddleRight);
        }
        void OnGUI()
        {
            if (label==null)
            {
                type=Font.CreateDynamicFontFromOSFont(new[] {"Malgun Gothic","맑은 고딕","Segoe UI"},20);
                label=new GUIStyle(GUIStyle.none) { font=type,clipping=TextClipping.Clip };
                input=new GUIStyle(GUI.skin.textField) {font=type,fontSize=18,alignment=TextAnchor.MiddleCenter};
            }
            var prev=GUI.matrix;
            Box(0,0,Screen.width,Screen.height,bg);
            float s=Mathf.Min(Screen.width/1040f,Screen.height/660f);
            GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1040*s)/2,(Screen.height-660*s)/2,0),Quaternion.identity,Vector3.one*s);
            bool online=ticket!=null && link!=null;
            string mode=loopPort!=0 ? "가상 보드" : preview ? "판정만 시험  /  모터 명령 없음" :
                online ? "왼손 연결  /  COM"+com : link!=null ? "연결 확인 중" : "USB 미연결";
            Text(40,20,480,24,"안성제철    /    R7    +    LEFT",14,accent,true);
            Text(38,43,480,48,"왼팔 방어 신호 시험",32,ink,true);
            Text(40,90,480,27,mode,17,online ? green : accent,true);
            SensorPanel();
            Stat(0,"방어 성공",blocks,blocks==0 ? "게임 판정 대기" : "보스 내려치기 방어",accent);
            Stat(1,"모터 명령",sent,preview ? "판정 전용  ·  명령 전송 안 함" : "방어 1회당 7.2° 목표",ink);
            Stat(2,"회전 확인",measured,measured==0 ? (sent>0 ? "회전 미확인" : "명령 후 확인된 회전 횟수") :
                "직전 변화  "+(lastDelta*360f/4096f).ToString("+0.0;-0.0")+"°",green);
            Box(40,290,960,118,panel);
            Text(60,298,240,44,last,24,fault?red:ink,true);
            Text(255,298,724,44,info,16,fault?red:muted,false,TextAnchor.MiddleRight);
            for (int i=0;i<5;i++)
            {
                var bar=i<measured ? green : i<blocks ? accent : dim;
                Box(60+186*i,354,176,8,bar);
                if (running && i==blocks && round!=null)
                    Box(60+186*i,354,176*Mathf.Min(.98f,round.Ticks/329f),8,muted);
                Text(60+186*i,367,176,30,"0"+(i+1)+"    "+(i<measured?"회전 확인":i<blocks?"방어 성공":running && i==blocks?"진행 중":"대기"),14,bar==dim?muted:bar);
            }
            Text(40,420,930,37,"실물 시험은 팔과 와이어를 분리한 빈 스풀로만 진행하세요.",17,accent,true);
            Text(40,462,56,42,"COM",16,muted,true);
            if (link==null && !running) com=GUI.TextField(new Rect(96,462,82,42),com,3,input);
            else Text(96,462,82,42,com,18,ink,true,TextAnchor.MiddleCenter);
            if (Button(190,462,153,42,link==null ? "1  USB 연결" : "연결 해제",link==null ? accent : dim,!running && loopPort==0))
            {
                if (link==null) Connect();
                else Stop("USB 연결을 해제했어요.");
            }
            bool edit=!running && loopPort==0;
            if (Button(357,462,145,42,direction<0 ? "기본 방향  −" : "반대 방향  +",dim,edit))
            { direction=-direction; freeSpool=false; }
            if (Button(518,462,246,42,freeSpool ? "[ V ]   빈 스풀 확인함" : "2  빈 스풀 확인",freeSpool?green:accent,edit && online))
            {
                freeSpool=!freeSpool;
                info=freeSpool ? "키를 누른 뒤 첫 방어까지 약 2초 걸려요." : "빈 스풀 확인을 취소했어요.";
                Record("SPOOL",freeSpool ? "CONFIRMED" : "CANCELLED");
            }
            if (Button(779,462,221,42,running ? "정지   ESC" : "판정만 · 모터 명령 0회",running ? red : dim,running || link==null))
            {
                if (running) Stop("사용자 정지");
                else Begin(true);
            }
            bool ready=online && freeSpool;
            Box(40,528,960,70,ready ? green : panel);
            var fg=ready ? bg : ink;
            string step=preview ? "판정 전용" : !online ? "1  USB 연결" : loopPort!=0 ? "가상 시험" :
                !freeSpool ? "2  빈 스풀 확인" : "3  SPACE 길게";
            string guide=preview ? "모터 명령은 0회입니다. 실물 시험은 USB 연결부터 시작하세요." :
                !online ? "왼쪽 보드를 연결하면 오른쪽 위에 엔코더 값이 표시됩니다." :
                !freeSpool && loopPort==0 ? "와이어와 하중을 분리한 뒤 위의 빈 스풀 확인을 누르세요." :
                "방어할 때마다 한 번씩 최대 5회 움직입니다. 키를 놓으면 중단합니다.";
            Text(60,540,195,46,step,21,fg,true);
            Text(255,540,720,46,guide,17,fg);
            Text(40,610,960,30,"왼손 검증 전용 펌웨어 필요    /    창을 벗어나면 실물 시험 중단    /    실행 폴더의 Logs에 기록",14,muted);
            GUI.matrix=prev;
        }
    }
}
#endif
