// R7 USB diagnostic monitor. Never sends commands. Requires the as5600_check sketch.
using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Collections.Generic;
using Anseong.Haptics;

internal sealed class EncoderMonitor : Form
{
    static readonly Color Back=Color.FromArgb(15,23,34), Card=Color.FromArgb(28,40,55),
        White=Color.FromArgb(242,246,250), Dim=Color.FromArgb(164,184,206),
        Green=Color.FromArgb(93,227,175), Orange=Color.FromArgb(255,185,79), Red=Color.FromArgb(255,130,126);
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly Timer timer=new Timer {Interval=50};
    readonly NumericUpDown port=new NumericUpDown {Minimum=1, Maximum=999, Value=14, Bounds=new Rectangle(621,37,76,34)};
    readonly Button toggle=new Button {Text="USB 연결", Bounds=new Rectangle(711,29,141,42),FlatStyle=FlatStyle.Flat,BackColor=Orange,ForeColor=Back};
    readonly Queue<Color> history=new Queue<Color>();
    GuardBenchLink link;
    StreamWriter log;
    long last, received, detected, read;
    string connection="연결 대기", sensor="대기", magnet="대기", angle="—", flags="", extra="", advice="왼쪽 보드에 센서 진단판을 설치한 뒤 USB를 연결하세요.";
    Color connColor=Dim, sensorColor=Dim, magColor=Dim;

    EncoderMonitor(int autoPort) {
        Text="R7  |  AS5600 엔코더 진단  ·  수신 전용";
        Font=new Font("Malgun Gothic",11);
        ClientSize=new Size(888,508); BackColor=Back; DoubleBuffered=true;
        FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false; StartPosition=FormStartPosition.CenterScreen;
        Controls.Add(port); Controls.Add(toggle); toggle.FlatAppearance.BorderSize=0;
        toggle.Click+=delegate { if(link==null) Open(); else ClosePort("연결을 해제했어요."); };
        timer.Tick+=delegate { Poll(); }; timer.Start();
        if (autoPort>0) Shown+=delegate { port.Value=autoPort; Open(); };
        FormClosed+=delegate { timer.Stop(); ClosePort(""); };
    }
    void Pending(string title, string note) {
        connection=title; connColor=Orange; sensor=magnet="확인 대기"; sensorColor=magColor=Dim;
        flags=extra=""; angle="—"; advice=note; Invalidate();
    }
    void ClosePort(string note) {
        if(link!=null) { link.Dispose(); link=null; }
        if(log!=null) { log.Dispose(); log=null; }
        toggle.Text="USB 연결"; toggle.BackColor=Orange; port.Enabled=true;
        Pending("연결 해제",note);
    }
    void Open() {
        try {
            link=new GuardBenchLink((int)port.Value,false);
            var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Logs");
            Directory.CreateDirectory(dir);
            log=new StreamWriter(Path.Combine(dir,"Sensor-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".csv"),false,new UTF8Encoding(true));
            log.AutoFlush=true;
            log.WriteLine("pc_time,tag,hand,sequence,kHz,SDA,SCL,ack,status,raw,agc,magnitude,result");
            port.Enabled=false; toggle.Text="연결 해제"; toggle.BackColor=Green;
            history.Clear(); received=read=detected=0; last=clock.ElapsedMilliseconds;
            Pending("응답 대기","센서 진단판의 첫 번째 응답을 기다리고 있어요.");
        } catch(Exception e) { ClosePort("연결 실패  ·  "+e.Message+"  ·  COM 번호와 다른 앱의 포트 사용 상태를 확인하세요."); }
    }
    void Poll() {
        if(link==null) return;
        try {
            link.Poll(Receive);
            if (clock.ElapsedMilliseconds-last>1200 && connection!="수신 중단")
                Pending("수신 중단","유효한 진단 데이터가 없어요. 포트를 유지하며 수신을 기다립니다.");
        } catch(Exception e) { ClosePort("통신 또는 로그 기록 오류  ·  "+e.Message); }
    }
    static string Classify(int ack,int status) {
        if (ack<0) return "BUS_INIT";
        if (ack!=0) return ack==2 ? "NO_ACK" : ack==5 ? "TIMEOUT" : "BUS_ERROR";
        if (status<0) return "READ_ERROR";
        if ((status&24)==24) return "STATUS_INVALID";
        if ((status&16)!=0) return "FIELD_WEAK";
        if ((status&8)!=0) return "FIELD_STRONG";
        return (status&32)!=0 ? "MAG_OK" : "NO_MAGNET";
    }
    void Receive(string text) {
        if (!text.StartsWith("AS56,L,",StringComparison.Ordinal)) return;
        var p=text.Split(',');
        if (p.Length!=12) return;
        int[] v=new int[11];
        for (int i=2;i<11;i++) if (!int.TryParse(p[i],out v[i])) return;
        int ack=v[6], state=v[7], raw=v[8];
        if ((v[3]!=100 && v[3]!=400) || ack< -1 || ack>5 || state< -1 || state>255 ||
            raw< -1 || raw>4095 || (state>=0 && (ack!=0 || raw<0)) ||
            v[9]< -1 || v[9]>255 || v[10]< -1 || v[10]>4095 || p[11]!=Classify(ack,state)) return;
        last=clock.ElapsedMilliseconds;
        log.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+","+text);
        received++; connection="수신 중"; connColor=Green;
        bool valid=state>=0 && p[11]!="STATUS_INVALID";
        if (valid) read++;
        sensor=valid ? "응답 정상" : ack==0 ? "읽기 오류" : ack==2 ? "응답 없음" : ack==5 ? "시간 초과" : "통신 오류";
        sensorColor=valid ? Green : Red;
        magColor=valid ? Orange : Dim; angle="—";
        switch(p[11]) {
            case "MAG_OK": magnet="정상 감지"; magColor=Green; detected++;
                angle=(raw*360.0/4096).ToString("F1")+"°";
                advice="자석 감지 및 각도 수신 정상  ·  초록색 상태가 계속 유지되는지 확인하세요."; break;
            case "FIELD_WEAK": magnet="너무 약함";
                advice=(state&32)==0 ? "센서가 응답하지만 자석은 감지되지 않아요. 자석 유무와 중심 위치, 간격을 확인하세요." :
                    "자석은 감지되지만 자기장이 약해요. 중심 위치와 간격을 확인하세요."; break;
            case "FIELD_STRONG": magnet="너무 강함"; advice="자기장이 강해요. 자석과 센서 사이의 간격을 확인하세요."; break;
            case "NO_MAGNET": magnet="감지 안 됨"; advice="센서가 응답하지만 자석을 찾지 못했어요."; break;
            default: magnet="판단 불가"; advice="통신 상태를 먼저 확인하세요. 센서 전원이나 배선은 전원을 끈 상태에서 점검하세요."; break;
        }
        flags=state<0 ? "SDA "+v[4]+"   SCL "+v[5]+"   I2C "+ack :
            "STATUS 0x"+state.ToString("X2")+"     MD "+((state>>5)&1)+"     ML "+((state>>4)&1)+"     MH "+((state>>3)&1);
        extra=v[3]+" kHz    AGC "+(v[9]<0 ? "—" : p[9])+"    MAG "+(v[10]<0 ? "—" : p[10]);
        history.Enqueue(valid ? magColor : Red);
        if(history.Count>100) history.Dequeue();
        Invalidate();
    }
    static void Box(Graphics g,int x,int y,int w,int h,Color col) {
        using(var b=new SolidBrush(col)) g.FillRectangle(b,x,y,w,h);
    }
    static void LabelAt(Graphics g,int x,int y,int w,int h,string text,int px,Color color,bool bold=false) {
        using(var font=new Font("Malgun Gothic",px,bold ? FontStyle.Bold : FontStyle.Regular,GraphicsUnit.Pixel))
            TextRenderer.DrawText(g,text,font,new Rectangle(x,y,w,h),color,
                TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
    }
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics;
        LabelAt(g,36,17,490,22,"R7     /     왼손     /     AS5600     ·     모터 구동 없음",14,Orange,true);
        LabelAt(g,34,40,460,41,"엔코더와 자석 진단",28,White,true);
        LabelAt(g,562,31,59,37,"COM",16,Dim,true);
        string[] names={"USB  ·  ESP32","엔코더  ·  0x36","자기장","유효 각도"};
        string[] values={connection,sensor,magnet,angle};
        Color[] colors={connColor,sensorColor,magColor,angle=="—" ? Dim : White};
        for (int i=0;i<4;i++) {
            int x=36+i*207;
            Box(g,x,101,195,112,Card); Box(g,x,101,195,3,colors[i]);
            LabelAt(g,x+15,113,171,29,names[i],16,Dim,true);
            LabelAt(g,x+15,145,175,51,values[i],26,colors[i],true);
        }
        LabelAt(g,36,228,820,40,advice,16,White,true);
        Box(g,36,282,816,129,Card);
        LabelAt(g,52,291,277,33,"최근 100회  ·  자기장 상태",16,White,true);
        LabelAt(g,397,291,440,33,"초록  정상       주황  자석 확인       빨강  통신 확인",14,Dim);
        int n=0;
        for(int i=0;i<100;i++) Box(g,52+782*i/100,331,6,24,Back);
        foreach(var color in history) Box(g,52+782*n++/100,331,6,24,color);
        LabelAt(g,52,365,780,33,"수신 "+received+"회       센서 응답 "+read+"회       자석 정상 "+detected+"회",16,Dim);
        LabelAt(g,36,419,420,36,flags,16,White);
        LabelAt(g,515,419,345,36,extra,16,White);
        LabelAt(g,36,462,831,27,"진단 전용    /    USB 수신만 사용    /    실행 폴더의 Logs에 기록    /    다른 앱을 쓰기 전에는 연결 해제",14,Dim);
    }
    [STAThread]
    static int Main(string[] args) {
        if(args.Length==1 && args[0]=="--test") {
            foreach(int ack in new[]{-1,0,2,4,5})
                if(Classify(ack,-1)!=(ack==-1?"BUS_INIT":ack==0?"READ_ERROR":ack==2?"NO_ACK":ack==5?"TIMEOUT":"BUS_ERROR")) return 1;
            if(Classify(0,0x13)!="FIELD_WEAK" || Classify(0,0x23)!="MAG_OK" ||
               Classify(0,0x2B)!="FIELD_STRONG" || Classify(0,0)!="NO_MAGNET" || Classify(0,24)!="STATUS_INVALID") return 2;
            return 0;
        }
        int start=0;
        if(args.Length>0 && (args.Length!=1 || !int.TryParse(args[0],out start) || start<1 || start>999)) return 3;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new EncoderMonitor(start));
        return 0;
    }
}
