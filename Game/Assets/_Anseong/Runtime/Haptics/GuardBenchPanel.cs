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
        void Reading(int index,string title,string value,string detail,Color color)
        {
            int x=32+index*257;
            Box(x,88,245,121,panel);
            Box(x,88,245,3,color);
            Text(x+15,99,216,25,title,15,muted,true);
            Text(x+14,124,221,45,value,27,color,true);
            Text(x+15,170,218,28,detail,14,ink);
        }

        void Result(int i,string title,int value,string detail,Color color)
        {
            int x=32+i*342;
            Box(x,442,330,92,panel);
            Text(x+14,452,211,27,title,16,muted,true);
            Text(x+13,484,228,34,detail,15,ink);
            Text(x+228,453,84,66,value.ToString("00"),37,color,true,TextAnchor.MiddleRight);
        }

        void SetNumber(int x,bool power,bool editable)
        {
            int n=power ? chosenPower : chosenSteps;
            int min=power || MotorOnly ? 1 : 4;
            string value=power ? pwmText : angleText;
            Text(x,435,98,41,power ? "PWM (%)" : "회전각 (°)",16,ink,true);
            bool down=Button(x+97,435,39,41,"−",dim,editable && n>min);
            string next=value;
            if (editable) next=GUI.TextField(new Rect(x+142,435,87,41),value,8,input);
            else Text(x+142,435,87,41,value,17,muted,false,TextAnchor.MiddleCenter);
            bool up=Button(x+235,435,39,41,"+",dim,editable && n<100);
            if (down || up)
            {
                n=Mathf.Clamp(n+(up ? 1 : -1),min,100);
                next=power ? n.ToString() : (n*.9).ToString("0.#",System.Globalization.CultureInfo.InvariantCulture);
            }
            if (next==value) return;
            if (MotorOnly) SetOpenSettings(power ? angleText : next,power ? next : pwmText);
            else SetCustom(power ? angleText : next,power ? next : pwmText);
        }

        void OnGUI()
        {
            if (label==null)
            {
                type=Font.CreateDynamicFontFromOSFont(new[] {"Malgun Gothic","맑은 고딕","Segoe UI"},20);
                label=new GUIStyle(GUIStyle.none) {font=type,clipping=TextClipping.Clip};
                input=new GUIStyle(GUI.skin.textField) {font=type,fontSize=17,alignment=TextAnchor.MiddleCenter};
            }
            var prev=GUI.matrix;
            Box(0,0,Screen.width,Screen.height,bg);
            float scale=Mathf.Min(Screen.width/1080f,Screen.height/836f);
            GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1080*scale)/2,(Screen.height-836*scale)/2,0),
                Quaternion.identity,Vector3.one*scale);
            bool edit=!running && loopPort==0 && !finishing;
            bool online=link!=null && ticket!=null && known;
            bool live=Fresh;
            bool readOk=live && statusBits>=0 && field!="STATUS_INVALID";
            bool old=online && !station && !monitorOnly;
            bool signal=Good || old;
            int angle=old ? sensorRaw : rawField;
            string profile=loopPort!=0 ? "가상 보드" : link==null ? "미연결" : station ? "통합 보드" :
                monitorOnly ? "진단 전용" : known ? (quarter ? "G9" : fixture ? "G8" : "G7")+" 기존 보드" : "응답 대기";
            Text(32,13,186,22,"안성제철  /  R7  /  v7.2",14,accent,true);
            Text(30,34,186,43,HandName+" 장치 점검",22,ink,true);
            bool switchable=link==null && edit;
            if (Button(222,24,70,41,"왼손",!right ? accent : dim,switchable)) ChooseHand(false);
            if (Button(299,24,76,41,"오른손",right ? accent : dim,switchable)) ChooseHand(true);
            if (!switchable) Box(right ? 299 : 222,65,right ? 76 : 70,3,accent);
            Text(380,24,110,41,wrongHand ? "좌우 불일치" : profile,15,wrongHand ? red : live || old ? green : muted,true,TextAnchor.MiddleCenter);
            Text(510,24,48,41,"COM",15,muted,true);
            if (link==null && edit) com=GUI.TextField(new Rect(561,24,74,41),com,3,input);
            else Text(562,24,72,41,com,18,ink,true,TextAnchor.MiddleCenter);
            if (Button(649,24,132,41,link==null ? "USB 연결" : "연결 해제",link==null ? accent : dim,edit))
            {
                if (link==null) Connect(); else Stop("USB 연결을 해제했어요.",disconnect:true);
            }
            if (Button(792,24,121,41,"기록 폴더",dim,edit))
                Application.OpenURL(new System.Uri(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath),"Logs")).AbsoluteUri);
            if (Button(924,24,122,41,"정지  ESC",red,(running || benchConfirmed) && loopPort==0))
                Stop("사용자 정지");
            string mag=field switch {
                "MAG_OK"=>"정상 감지", "FIELD_WEAK"=>"너무 약함", "FIELD_STRONG"=>"너무 강함",
                "NO_MAGNET"=>"미감지", _=>"판단 불가"
            };
            string usb=link==null ? "미연결" : live || old ? "수신 중" :
                lostResponse || seen>0 ? "수신 중단" : "응답 대기";
            Reading(0,"01   USB · ESP32",usb,seen>0 ? "수신 "+seen+"회    ·    누락 구간 "+missing :
                old ? "기존 보드 연결됨" : HandName+" 보드  /  115200 bps",live || old ? green : link!=null ? accent : muted);
            Reading(1,"02   엔코더 · AS5600",readOk || old ? "응답 정상" : !live ? "대기" :
                ack==2 ? "응답 없음" : ack==5 ? "시간 초과" : "읽기 오류",
                live ? (readOk ? "0x36    ·    "+khz+" kHz    ·    "+readable+"회" :
                    $"SDA {dataPin}    SCL {clockPin}    I²C {ack}") : "SDA 21    /    SCL 22",
                readOk || old ? green : live ? red : muted);
            Reading(2,"03   자석 · 자기장",live ? mag : old ? "세부 정보 없음" : "대기",
                readOk ? $"MD {(statusBits>>5)&1}   ML {(statusBits>>4)&1}   MH {(statusBits>>3)&1}    ·    0x{statusBits:X2}" :
                "감지  /  약함  /  강함",Good ? green : live ? accent : muted);
            int change=zero<0 ? 0 : ((angle-zero+6144)&4095)-2048;
            Reading(3,"04   유효 각도",signal ? (angle*360f/4096f).ToString("F1")+"°" : "—",
                signal ? "원시값 "+angle+(zero<0 ? "" : $"    기준 대비 {change*360f/4096f:+0.0;-0.0;0.0}°") :
                "유효한 측정값만 표시",signal ? ink : muted);

            Box(32,221,1014,95,panel);
            Text(48,229,241,26,"최근 100회   ·   누적 정상 "+good+"회",14,muted,true);
            for(int i=0;i<100;i++) {
                int n=seen-100+i;
                int value=n<0 ? -1 : history[n%100];
                Box(48+i*5,268,4,26,value<0 ? dim : value==2 ? green : value==1 ? accent : red);
            }
            Text(297,229,250,26,"정상     /     자기장     /     통신 오류",13,muted,false,TextAnchor.MiddleRight);
            Text(574,232,310,26,live ? "AGC  "+(agc<0?"—":agc.ToString())+"      MAG  "+(magnitude<0?"—":magnitude.ToString()) :
                "센서 상태 수신 대기",16,ink,true);
            Text(574,266,305,32,zero>=0 ? "기준  "+(zero*360f/4096f).ToString("F1")+"°    ·    최단 각도 차이" :
                "기준은 이 앱에만 적용됩니다.",14,muted);
            if (Button(877,246,151,44,zero<0 ? "현재 각도 기준" : "기준 지우기",dim,edit && signal))
            { zero=zero<0 ? angle : -1; Record("ZERO",zero.ToString()); }

            Text(32,327,228,33,"점검 모드",18,ink,true);
            string directionNote=right && station && link!=null ? (encoderSign==0 ? "방향 미확인 · 짧게 7.2°부터" :
                encoderSign>0 ? "기본 방향에서 센서 값 감소" : "기본 방향에서 센서 값 증가") : "센서 점검 중 구동 없음";
            bool suggestOpen=OpenAvailable && live && !Good && driveReady;
            Text(231,327,815,33,MotorOnly ? "무부하 전용     /     펀치 판정·각도 측정·위치 유지 없음" :
                right && link!=null && station && Fresh && driveReady && !running && !awaitingIdle && seen>=10 && !OpenAvailable ?
                "‘모터만 시험’에는 오른손 v7.2 펌웨어가 필요합니다." :
                suggestOpen ? "엔코더 없이 무부하 구동을 확인하려면 오른쪽 끝 ‘모터만 시험’을 선택하세요." :
                directionNote+"     /     "+HandName+" "+Cue+" 판정    /    손 변경은 연결 해제 후",15,
                MotorOnly || suggestOpen ? accent : muted,false,TextAnchor.MiddleRight);
            string[] codes={"","S","F","Q","C","T","O"};
            string[] names={"센서 점검","짧게 7.2° · 35%","최대 9° · 80%","90° · 35%","직접 설정","30° 유지 80%","모터만 시험"};
            bool editable=edit && station && link!=null && !awaitingIdle && !wrongHand;
            int pitch=right ? 146 : 170;
            for(int i=0;i<(right ? 7 : 6);i++) {
                bool chosen=station ? mode==codes[i] : i==0 && !old;
                if (Button(32+pitch*i,365,pitch-7,50,names[i],chosen?accent:i==6 && suggestOpen ? green : dim,
                    editable && (i!=4 || Adjustable) && (i!=5 || TurnAvailable) && (i!=6 || OpenAvailable))) {
                    if (i==5) SetCustom("30",pwmText);
                    else if (i==4) SetCustom(SingleTurn ? "7.2" : angleText,pwmText);
                    else SelectMode(codes[i]);
                }
                if (chosen) Box(32+pitch*i,414,pitch-7,4,accent);
            }
            Box(32,425,1014,62,panel);
            SetNumber(47,false,editable && (MotorOnly ? OpenAvailable : Adjustable));
            SetNumber(352,true,editable && (MotorOnly ? OpenAvailable : Adjustable));
            Text(651,429,380,27,MotorOnly ? !CustomValid ? "각도와 PWM 범위를 확인하세요" :
                $"명령각 {TargetAngle}   ·   {chosenSteps}반스텝   ·   1회 출력" :
                !Adjustable ? "직접 설정은 통합 보드 연결 후 사용 가능" :
                !CustomValid ? "입력 범위를 확인하세요" :
                SingleTurn ? $"30°까지 {chosenPower}%   ·   도달 후 80% 고정" :
                Custom ? $"명령각 {TargetAngle}   ·   PWM {chosenPower}%   ·   횟수 무제한" :
                "숫자를 바꾸면 직접 설정으로 전환합니다",16,!CustomValid ? red : ink,true);
            Text(651,456,380,24,MotorOnly ? "0.9~90°   /   0.9° 단위 반올림   /   PWM 1~100%" :
                SingleTurn ? "스페이스를 놓으면 해제   /   준비부터 최대 30초" :
                TurnAvailable ? "3.6~90°   /   30° 입력 시 80% 유지   /   PWM 1~100%" :
                "3.6~90°   /   PWM 1~100%   /   L298N",14,SingleTurn ? accent : muted);
            GUI.matrix=GUI.matrix*Matrix4x4.Translate(new Vector3(0,76,0));
            bool senseOnly=monitorOnly || station && mode=="";
            bool unload=Custom ? chosenSteps>10 || chosenPower>80 : MotorOnly || quarter || !fixture || station && mode=="S";
            string target=quarter || SingleTurn ? "목표 "+TargetAngle : station && mode=="F" || canExtend ? "최대 9°" : "목표 7.2°";
            if (MotorOnly) {
                Result(0,"모터 명령",sent,"스페이스로 1회만 요청",accent);
                Result(1,"보드가 보고한 반스텝",lastSteps,openDone ? $"{TargetAngle} 명령 출력 종료" :
                    running ? $"전체 {chosenSteps}반스텝 중" : sent>0 ? "출력 완료 미확인" : "출력 대기",ink);
                Box(716,442,330,92,panel);
                Text(730,452,290,27,"실제 회전",16,muted,true);
                Text(730,484,290,34,"미측정   ·   직접 확인 필요",18,accent,true);
            } else {
                Result(0,HandName+" "+Cue+" 판정",blocks,blocks==0 ? right ? "오른손 반격 대기" : "보스 내려치기 대기" :
                    right ? "오른손 펀치 적중" : "방어 성공",accent);
                Result(1,"모터 명령",sent,preview || senseOnly || !known ? "출력 요청 없음" :
                    target+(lastSteps>0 ? "  ·  "+lastSteps+" 반스텝" : ""),ink);
                Result(2,holding ? "30° 도달 · 유지 중" : "회전 확인",measured,SingleTurn && (reached.HasValue || lastSteps>0 || fault) ? TurnSummary :
                    quarter && parts>0 ? $"실측 {turnNet*360f/4096f:+0.0;-0.0}°  ·  {parts}구간" :
                    measured>0 ? $"직전 {lastDelta*360f/4096f:+0.0;-0.0}°" : sent>0 ? "회전 미확인" : "구동 후 엔코더로 확인",green);
            }
            float progress=MotorOnly ? lastSteps/(float)Mathf.Max(1,chosenSteps) :
                running && round!=null ? Mathf.Min(.98f,round.Ticks/329f) :
                quarter && running && waiting ? Mathf.Min(1,Mathf.Abs(turnNet)/(float)Mathf.Max(1,TargetCounts)) : measured>0 || blocks>0 ? 1 : 0;
            Box(32,542,1014,5,dim);
            if(progress>0) Box(32,542,1014*progress,5,running ? accent : measured>0 ? green : muted);

            string note=info, title=last;
            Color tone=fault ? red : ink;
            if (wrongHand && link!=null) {
                title="좌우 불일치"; tone=red;
                note="연결 해제 후 실제 보드와 같은 손과 COM 번호를 선택하세요.";
            } else if (live && !Good && !MotorOnly) {
                title=readOk ? "자기장 확인" : "센서 통신 확인"; tone=readOk ? accent : red;
                note=!readOk ? "자석 상태는 판단할 수 없어요. 센서 전원·GND·SDA·SCL을 확인하세요." :
                    field=="FIELD_STRONG" ? "자기장이 너무 강해요. 센서와 자석 사이 간격을 확인하세요." :
                    (statusBits&32)==0 ? "엔코더가 응답하지만 자석을 감지하지 못해요. 자석 위치와 간격을 확인하세요." :
                    "자기장이 약해요. 자석과 센서의 중심과 간격을 확인하세요.";
            } else if (live && station && !driveReady) { title="출력 초기화 실패"; note="배선 및 펌웨어를 확인하세요."; tone=red; }
            else if (live && monitorOnly) { title="센서 전용"; note="현재 보드는 진단 전용입니다. 통합 펌웨어에서 모터 시험이 열립니다."; }
            else if (station && link!=null && !live && seen>0) { title="수신 중단"; note="진단값을 기다립니다. 구동 준비가 해제됐어요."; tone=red; }
            else if (link!=null && NeedsDirection && !running) {
                title="방향 확인 필요"; tone=accent;
                note="오른손은 ‘짧게 7.2°’로 실제 엔코더 방향을 먼저 확인해야 30° 유지가 열려요.";
            }
            Text(32,553,209,44,title,20,tone,true);
            Text(235,553,811,44,note,15,tone,false,TextAnchor.MiddleRight);
            string condition=link==null ? "USB를 연결하거나 판정만 시험하세요." : senseOnly && OpenAvailable ?
                "센서 점검 중  ·  각도 시험에는 정상 자석 신호가 필요합니다. ‘모터만 시험’은 무부하 전용입니다." : senseOnly ?
                "센서 점검 중  ·  모터 시험은 유효한 자석 신호와 시험대 확인이 필요합니다." :
                SingleTurn ? "착용 금지  ·  무부하 고정 시험대와 덮개 확인  ·  도달 후 PWM 80% 유지  ·  키 해제 또는 시간 만료 시 풀림" :
                unload ? "착용 금지  ·  와이어와 하중을 분리하고 고정 시험대의 회전부 덮개를 닫으세요." :
                "착용 금지  ·  고정 시험대에서 남은 줄 길이를 확인하고 와이어와 회전부를 덮개로 가리세요.";
            Text(32,597,1014,31,condition,16,accent,true);
            bool enable=edit && MayConfirm;
            if (Button(32,641,179,48,direction<0 ? "기본 방향  −" : "반대 방향  +",dim,enable))
            { direction=-direction; benchConfirmed=false; info="방향을 바꿨어요. 시험 준비를 다시 확인하세요."; }
            if (awaitingIdle)
            {
                if (Button(223,641,239,48,"정지 후 재확인",dim,edit && known && now-lastStatus>1))
                    WaitForIdle(true);
            }
            else if (Button(223,641,239,48,benchConfirmed ? "시험대 확인 취소" : !MayConfirm ? LockLabel : MotorOnly ? "무부하 · 덮개 확인" :
                SingleTurn ? "무부하 · 80% 유지 확인" : unload ? "분리·덮개 확인" : "고정·덮개 확인",benchConfirmed?green:accent,enable))
            {
                if (benchConfirmed) { benchConfirmed=false; info="시험 준비를 취소했어요."; }
                else ConfirmBench();
                Record(fixture ? "FIXTURE" : "SPOOL",benchConfirmed ? "CONFIRMED" : "CANCELLED");
            }
            if (Button(474,641,210,48,Cue+" 판정만 시험",dim,edit && !MotorOnly)) CheckBlockOnly();
            string action=holding ? $"80% 유지   ·   자동 해제까지 {Mathf.Max(0,(float)(deadline-now)):F1}초" :
                releasing ? "해제 후 각도 확인 중" : running ? (preview ? "게임 판정 중" : "키를 놓으면 중단") :
                !benchConfirmed ? "모터 정지" : needRelease ? "스페이스 놓기" : Cooling ? $"재입력 대기 {retryAt-now:F1}초" :
                MotorOnly ? $"스페이스 길게   ·   {TargetAngle} 1회 출력" :
                station ? $"스페이스 길게   ·   {measured+1}회차   /   무제한" : $"스페이스 길게   ·   {measured+1} / {Limit}회";
            Box(696,641,350,48,benchConfirmed ? green : panel);
            Text(696,641,350,48,action,17,benchConfirmed ? bg : muted,true,TextAnchor.MiddleCenter);
            Text(32,706,1014,33,"키를 놓거나 창을 벗어나면 구동 중단    /    전압·장력은 측정하지 않습니다    /    USB 수신 및 결과는 Logs에 기록",14,muted);
            GUI.matrix=prev;
        }
    }
}
#endif
