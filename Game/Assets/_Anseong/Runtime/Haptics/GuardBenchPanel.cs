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
            Text(40,22,700,23,"안성제철    /    R7    +    LEFT",14,accent,true);
            Text(38,49,720,50,"왼팔 방어 신호 시험",34,ink,true);
            string conn=loopPort!=0 ? "가상 보드" : link!=null ? known ? "왼손 연결   COM"+com : "연결 확인 중" : "USB 미연결";
            Text(731,32,268,34,conn,17,known ? green : muted,true,TextAnchor.MiddleRight);
            Text(40,95,830,25,"보스 내려치기를 자동으로 막습니다. 방어 판정 한 번에 8반스텝씩 최대 5회 동작합니다.",16,muted);
            Stat(0,"방어 성공",blocks,blocks==0 ? "게임 판정 대기" : "GruntBlocked",accent);
            Stat(1,"회전 명령",sent,preview ? "판정만 시험 중" : "1회 목표  7.2°",ink);
            Stat(2,"엔코더 확인",measured,measured==0 ? "AS5600 측정 대기" : "직전 변화  "+(lastDelta*360f/4096f).ToString("+0.0;-0.0")+"°",green);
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
            if (Button(190,462,153,42,link==null ? "USB 연결" : "연결 해제",dim,!running && loopPort==0))
            {
                if (link==null) Connect();
                else Stop("USB 연결을 해제했어요.");
            }
            bool edit=!running && loopPort==0;
            if (Button(357,462,145,42,direction<0 ? "기본 방향  −" : "반대 방향  +",dim,edit))
            { direction=-direction; freeSpool=false; }
            if (Button(518,462,246,42,freeSpool ? "[ V ]   빈 스풀 확인함" : "[    ]   빈 스풀 확인",freeSpool?green:dim,edit && known))
                freeSpool=!freeSpool;
            if (Button(779,462,221,42,running ? "정지   ESC" : "장치 없이 판정 시험",running ? red : accent,running || link==null))
            {
                if (running) Stop("사용자 정지");
                else Begin(true);
            }
            Box(40,528,960,70,freeSpool ? green : panel);
            var fg=freeSpool ? bg : ink;
            Text(60,540,195,46,"SPACE  길게",21,fg,true);
            Text(245,540,735,46,"누르는 동안 방어를 반복합니다. 키를 놓으면 바로 중단합니다.",17,fg);
            Text(40,610,960,30,"왼손 검증 전용 펌웨어 필요    /    창을 벗어나면 실물 시험 중단    /    실행 폴더의 Logs에 기록",14,muted);
            GUI.matrix=prev;
        }
    }
}
#endif
