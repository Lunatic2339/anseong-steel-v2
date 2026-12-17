using System.Collections.Generic;
using Anseong.Haptics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Anseong.Skirmish
{
    // 최종 격납고 패스가 일반 캔버스를 덮으므로 글자와 진행 막대를 같은 양안 패스에 그린다.
    internal sealed partial class PilotPrompt
    {
        const int Size = 64;
        const FontStyle Style = FontStyle.Bold;
        static readonly Color Gold = new Color(1f,.56f,.17f);
        static readonly Color Mint = new Color(.22f,1f,.74f);
        static readonly Color Ink = new Color(.009f,.014f,.021f,.93f);
        static readonly Color Pale = new Color(.78f,.86f,.91f);
        static readonly string[] Topics = { "01 / 03    방패", "02 / 03    검 반격", "03 / 03    펀치" };
        static readonly string[] Actions = { "왼손을 턱 앞에 올리고 옆 그립을 쥐세요", "오른손을 어깨 앞에 두고 트리거를 당기세요", "주먹을 가슴 앞에 두고 트리거를 당기세요" };
        static readonly string[] Tips = { "왼손 중지로 그립을 쥐고 막대가 찰 때까지 유지하세요",
            "파란 손을 따라 왼쪽 아래로 20cm 이상 빠르게 휘두르세요", "검지로 트리거를 당긴 채 앞으로 빠르게 뻗고 거두세요" };
        readonly Mesh mesh = new Mesh { name = "Pilot | live instructions" };
        readonly List<Vector3> points = new List<Vector3>(512);
        readonly List<Vector2> uv = new List<Vector2>(512);
        readonly List<Color> colors = new List<Color>(512);
        readonly List<int> triangles = new List<int>(768);
        readonly Font font;
        readonly Material material;
        string lastHeader, lastAction, lastNote;
        int lastFill = -1, lastSkip = -1;
        int lastControl, lastPressed, lastPose;
        bool lastSuccess;
        internal bool Available => material && font;

        internal PilotPrompt()
        {
            var shader = Resources.Load<Shader>("AnseongPilotPrompt");
            if (!shader || !shader.isSupported) return;
            material = new Material(shader) { hideFlags = HideFlags.DontSave };
            font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Arial" }, Size);
            mesh.MarkDynamic();
            Font.textureRebuilt += Invalidate;
        }

        void Invalidate(Font changed) { if (changed == font) lastFill = -1; }

        internal void Dispose()
        {
            Font.textureRebuilt -= Invalidate;
            void Release(Object item)
            {
                if (!item) return;
                if (Application.isPlaying) Object.Destroy(item); else Object.DestroyImmediate(item);
            }
            Release(mesh);
            Release(material);
            Release(font);
        }

        internal const float TitleScale = .00246f;
        const float StartWidth = 480, StartHeight = 108;
        internal static bool OnStart(Vector2 p) =>
            Mathf.Abs(p.x) <= StartWidth / 2 && Mathf.Abs(p.y) <= StartHeight / 2;

        Vector2? leftCursor, rightCursor;
        internal void Title(CommandBuffer buffer, Matrix4x4 room, Vector3 center, Vector2? left, Vector2? right)
        {
            leftCursor = left;
            rightCursor = right;
            bool hover = (left.HasValue && OnStart(left.Value)) || (right.HasValue && OnStart(right.Value));
            Draw(buffer, room, center, TitleScale, null, "게임 시작", hover ? "아무 버튼이나 누르세요" : "버튼을 조준하세요", success: hover);
        }

        void Cursor(Vector2? point, Color color)
        {
            if (!point.HasValue) return;
            var p = point.Value;
            Ring(p.x,p.y,7,7,Ink);
            Ring(p.x,p.y,9,3,color);
            Oval(p.x,p.y,3,3,Color.white,Color.white);
        }

        internal void Calibration(CommandBuffer buffer, Matrix4x4 frame, int step, bool paused,
            bool tracked, bool aligned, bool lt, bool rt, bool follow=false)
        {
            string action = step == 0 ? "어깨 높이에서 두 팔을 앞으로 뻗으세요" : "팔꿈치를 굽혀 두 주먹을 턱 앞으로 당기세요";
            string note = paused ? "일시 정지" : !tracked ? "양손 컨트롤러를 헤드셋 앞에 보이게 해 주세요" :
                SkirmishLocalInput.CalibrationDeviceWait ? "장치 조정 중입니다. 자세를 유지하세요" :
                SkirmishLocalInput.CalibrationRelease ? "양쪽 검지 트리거를 모두 놓으세요" :
                SkirmishLocalInput.CalibrationRetry && !aligned ? "각 손 옆의 화살표를 따라 위치를 다시 맞추세요" :
                !aligned ? (step == 0 ? "어깨너비로 벌리고 파란 손에 맞추세요" : "팔꿈치를 내리고 파란 손에 맞추세요") :
                lt && rt ? "그대로 잠시 유지하세요" : lt ? "오른쪽 트리거도 당기세요" : rt ? "왼쪽 트리거도 당기세요" :
                "양쪽 검지로 앞쪽 트리거를 함께 당기세요";
            if (follow && tracked && !paused && !aligned)
                note=step==0?"무부하 전용  ·  트리거를 놓으면 회수 시작":"트리거를 놓고 천천히 접으세요  ·  B로 중지";
            Draw(buffer, frame, new Vector3(0,.33f,1.35f), .00162f,
                step == 0 ? "팔 길이 보정    01 / 02" : "방어 자세 보정    02 / 02", action, note,
                aligned ? (lt ? .5f : 0) + (rt ? .5f : 0) : 0, aligned && !paused,
                control: -1-step, pressed: (lt ? 1 : 0) + (rt ? 2 : 0));
        }

        internal void MotorCheck(CommandBuffer buffer, Matrix4x4 frame, AtlasFit fit, bool paused, bool tracked)
        {
            string hand=fit.Right?"오른팔":"왼팔";
            string header=$"무부하  ·  {hand}  {(fit.Right?fit.RightReach:fit.LeftReach)/10f:F1} cm";
            string action=fit.Step switch
            {
                AtlasFit.Phase.Sync => "양팔 보정값 확인 중",
                AtlasFit.Phase.Release => "양쪽 트리거와 버튼을 놓으세요",
                AtlasFit.Phase.Reach => hand+"을 뻗고 그쪽 검지 트리거만 당기세요",
                AtlasFit.Phase.Prime => "팔을 뻗은 채 잠깐 유지하세요",
                AtlasFit.Phase.Fold => "트리거를 쥔 채 팔을 살짝 접으세요",
                AtlasFit.Phase.Settle => "트리거를 놓으세요  ·  회전 확인 중",
                AtlasFit.Phase.Review => "양쪽 모두 감기는 방향인가요?",
                _ => fit.Reason
            };
            string note="장치 착용 금지  ·  와이어 분리  ·  B로 모터 중지";
            if (fit.Step==AtlasFit.Phase.Review)
            {
                header=$"L  {fit.LeftTicks:+0;-0;0}     R  {fit.RightTicks:+0;-0;0}  틱";
                note="실물 방향 확인 시 A  ·  반대이거나 모르면 B로 중지";
            }
            else if (fit.Step==AtlasFit.Phase.Off)
            {
                header="모터 연동 중지";
                note="버튼을 놓은 뒤 A로 모터 없이 계속하세요";
            }
            if (paused || !tracked) action=paused?"일시 정지":"양손을 헤드셋 앞에 보여 주세요";
            Draw(buffer,frame,new Vector3(0,.18f,1.35f),.00166f,header,action,note,
                fit.Step==AtlasFit.Phase.Review?1:fit.Right ? .5f:0,fit.Step==AtlasFit.Phase.Review);
        }

        internal void Practice(CommandBuffer buffer, Matrix4x4 frame, PilotTraining lesson, bool paused,
            bool tracked, bool lt, bool rt, bool guard)
        {
            int i = lesson.Stage - 1;
            bool passed = lesson.Completed == PilotTraining.Required;
            string action = paused ? "일시 정지" : !tracked ? "두 손을 헤드셋 앞에 보여 주세요" :
                lesson.Success ? (passed ? (i == 2 ? "연습 완료" : "성공!") : "성공!  한 번 더 해 보세요") :
                lesson.Release ? "그립과 트리거를 먼저 놓으세요" :
                i == 0 && guard ? (lesson.GuardRaised ? "그대로 방패를 유지하세요" : "왼손을 턱 앞까지 올리세요") :
                i == 2 && guard ? "왼손 그립을 놓으세요" :
                i == 1 && rt ? "트리거를 쥔 채 왼쪽 아래로 휘두르세요" :
                i == 2 && (lt || rt) ? "트리거를 당긴 손을 앞으로 빠르게 뻗으세요" : Actions[i];
            string note = lesson.Success ? "그립과 트리거를 놓고 준비 자세로 돌아오세요" : Tips[i];
            Draw(buffer,frame,new Vector3(0,.15f,1.35f),.00166f,Topics[i] + $"   {lesson.Completed}/{PilotTraining.Required}회",action,note,
                lesson.Progress,lesson.Success,lesson.SkipProgress,(int)lesson.Step+1,(lt ? 1 : 0) + (rt ? 2 : 0) + (guard ? 4 : 0),
                Mathf.FloorToInt(Mathf.Repeat(lesson.PreviewTime,1.85f)*30));
        }

        void Draw(CommandBuffer buffer, Matrix4x4 frame, Vector3 at, float scale, string header,
            string action, string note, float progress = 0, bool success = false, float skip = -1,
            int control = 0, int pressed = 0, int pose = 0)
        {
            if (!Available) return;
            int fill = Mathf.RoundToInt(816 * progress), hold = Mathf.RoundToInt(240 * skip);
            if (header == null || header != lastHeader || action != lastAction || note != lastNote || lastFill != fill ||
                lastSkip != hold || success != lastSuccess || control != lastControl || pressed != lastPressed || pose != lastPose)
            {
                if (header != lastHeader || action != lastAction || note != lastNote || lastFill < 0 || control != lastControl)
                    font.RequestCharactersInTexture(header + action + note + DiagramLetters,Size,Style);
                lastHeader = header; lastAction = action; lastNote = note;
                lastControl = control; lastPressed = pressed; lastPose = pose;
                lastFill = fill; lastSkip = hold; lastSuccess = success;
                points.Clear(); colors.Clear(); uv.Clear(); triangles.Clear();
                Color accent = success ? Mint : Gold;
                if (header == null)
                {
                    // 격납고 로고의 주황색 선과 따뜻한 흰색을 이어 쓴다.
                    var amber = new Color(1f,.59f,.225f);
                    var ivory = new Color(1f,.95f,.85f);
                    var charcoal = new Color(.007f,.011f,.016f,.88f);
                    Box(0,0,StartWidth,StartHeight,success ? amber : charcoal);
                    if (!success)
                    {
                        Box(0,StartHeight/2-2,StartWidth,4,amber);
                        Box(0,2-StartHeight/2,StartWidth,4,amber);
                        Box(2-StartWidth/2,0,4,StartHeight,amber);
                        Box(StartWidth/2-2,0,4,StartHeight,amber);
                    }
                    Label(action,0,0,49,400,success ? Color.black : ivory);
                    Label(note,1,-92,31,460,Color.black);
                    Label(note,0,-89,31,460,ivory);
                    Cursor(leftCursor, ivory);
                    Cursor(rightCursor, amber);
                }
                else
                {
                    Box(0,0,816,194,Ink);
                    Box(0,97,816,3,accent);
                    Box(0,-96,816,6,new Color(.10f,.13f,.15f));
                    if (fill > 0) Box(-408 + fill*.5f,-96,fill,6,Mint);
                    if (skip >= 0)
                    {
                        Label("조작 연습",-311,59,24,150,accent);
                        Label("A 길게 눌러 건너뛰기",253,59,23,272,Pale);
                        if (hold > 0) Box(133+hold*.5f,36,hold,4,Gold);
                    }
                    Label(header,skip >= 0 ? -48 : 0,59,26,skip >= 0 ? 288 : 340,accent);
                    Label(action,0,3,41,776,success ? Mint : Color.white);
                    Label(note,0,-54,27,772,Pale);
                    if (control!=0) Diagram(control,pressed,success || fill > 0,pose / 30f);
                }
                mesh.Clear(false);
                mesh.SetVertices(points); mesh.SetUVs(0,uv); mesh.SetColors(colors);
                mesh.SetTriangles(triangles,0);
                material.mainTexture = font.material.mainTexture;
            }
            buffer.DrawMesh(mesh,frame * Matrix4x4.TRS(at,Quaternion.identity,Vector3.one * scale),material,0,0);
        }

        void Label(string text, float x, float y, float height, float width, Color color)
        {
            int advance = 0, low = Size, high = 0;
            foreach (char c in text)
                if (font.GetCharacterInfo(c,out var g,Size,Style))
                {
                    advance += g.advance;
                    low = Mathf.Min(low,g.minY);
                    high = Mathf.Max(high,g.maxY);
                }
            float scale = Mathf.Min(height/Size,width/Mathf.Max(1,advance));
            x -= advance * scale * .5f;
            y -= (high+low) * scale * .5f;
            foreach (char c in text)
                if (font.GetCharacterInfo(c,out var g,Size,Style))
                {
                    if (c != ' ')
                    {
                        Quad(x+g.minX*scale,y+g.minY*scale,x+g.maxX*scale,y+g.maxY*scale,color);
                        uv.Add(g.uvBottomLeft); uv.Add(g.uvBottomRight); uv.Add(g.uvTopRight); uv.Add(g.uvTopLeft);
                    }
                    x += g.advance*scale;
                }
        }

        void Box(float x, float y, float w, float h, Color color)
        {
            Quad(x-w*.5f,y-h*.5f,x+w*.5f,y+h*.5f,color);
            for (int i=0;i<4;i++) uv.Add(Vector2.left);
        }

        void Quad(float x0, float y0, float x1, float y1, Color color)
        {
            int n = points.Count;
            points.Add(new Vector3(x0,y0)); points.Add(new Vector3(x1,y0));
            points.Add(new Vector3(x1,y1)); points.Add(new Vector3(x0,y1));
            for (int i=0;i<4;i++) colors.Add(color);
            triangles.Add(n); triangles.Add(n+2); triangles.Add(n+1);
            triangles.Add(n); triangles.Add(n+3); triangles.Add(n+2);
        }
    }
}
