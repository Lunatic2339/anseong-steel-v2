using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Anseong.Skirmish
{
    // 최종 격납고 패스가 일반 캔버스를 덮으므로 글자와 진행 막대를 같은 양안 패스에 그린다.
    internal sealed class PilotPrompt
    {
        const int Size = 64;
        const FontStyle Style = FontStyle.Bold;
        static readonly Color Gold = new Color(1f,.56f,.17f);
        static readonly Color Mint = new Color(.22f,1f,.74f);
        static readonly Color Ink = new Color(.009f,.014f,.021f,.93f);
        static readonly Color Pale = new Color(.78f,.86f,.91f);
        static readonly string[] Topics = { "01 / 05    이동", "02 / 05    회피", "03 / 05    방패", "04 / 05    검 반격", "05 / 05    주먹" };
        static readonly string[] Actions = { "왼손 엄지로 스틱을 밀어 보세요", "오른손 엄지로 B를 누르세요",
            "왼손을 턱 앞으로 올리고 그립을 쥐세요", "오른손을 어깨 앞에 두고 트리거를 당기세요", "주먹을 가슴 앞에 두고 트리거를 당기세요" };
        static readonly string[] Tips = { "몸은 제자리에 두고 엄지만 움직이세요", "스틱을 놓고 B만 누르면 뒤로 피합니다",
            "왼손 중지로 옆 버튼을 쥐고 마지막 공격까지 유지하세요", "파란 손처럼 왼쪽 아래로 한 번에 20cm 이상 휘두르세요",
            "파란 손처럼 앞으로 뻗고 거두세요. 최대 3번 연속으로 칠 수 있어요" };
        readonly Mesh mesh = new Mesh { name = "Pilot | live instructions" };
        readonly List<Vector3> points = new List<Vector3>(512);
        readonly List<Vector2> uv = new List<Vector2>(512);
        readonly List<Color> colors = new List<Color>(512);
        readonly List<int> triangles = new List<int>(768);
        readonly Font font;
        readonly Material material;
        string lastHeader, lastAction, lastNote;
        int lastFill = -1, lastSkip = -1;
        int lastControl, lastPressed;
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
            Object.Destroy(mesh);
            if (material) Object.Destroy(material);
            if (font) Object.Destroy(font);
        }

        internal void Title(CommandBuffer buffer, Matrix4x4 room, Vector3 center)
        {
            Draw(buffer, room, center + Vector3.down * .53f, .00246f, null, "아무 버튼이나 눌러 시작하세요", null);
        }

        internal void Calibration(CommandBuffer buffer, Matrix4x4 frame, int step, bool paused,
            bool tracked, bool aligned, bool lt, bool rt)
        {
            string action = step == 0 ? "어깨 높이에서 두 팔을 앞으로 뻗으세요" : "팔꿈치를 굽혀 두 주먹을 턱 앞으로 당기세요";
            string note = paused ? "일시 정지" : !tracked ? "양손 컨트롤러를 헤드셋 앞에 보이게 해 주세요" :
                SkirmishLocalInput.CalibrationDeviceWait ? "장치 조정 중입니다. 자세를 유지하세요" :
                SkirmishLocalInput.CalibrationRelease ? "양쪽 검지 트리거를 모두 놓으세요" :
                SkirmishLocalInput.CalibrationRetry && !aligned ? "각 손 옆의 화살표를 따라 위치를 다시 맞추세요" :
                !aligned ? (step == 0 ? "어깨너비로 벌리고 파란 손에 맞추세요" : "팔꿈치를 내리고 파란 손에 맞추세요") :
                lt && rt ? "그대로 잠시 유지하세요" : lt ? "오른쪽 트리거도 당기세요" : rt ? "왼쪽 트리거도 당기세요" :
                "양쪽 검지로 앞쪽 트리거를 함께 당기세요";
            Draw(buffer, frame, new Vector3(0,.26f,1.35f), .00162f,
                step == 0 ? "팔 길이 보정    01 / 02" : "방어 자세 보정    02 / 02", action, note,
                aligned ? (lt ? .5f : 0) + (rt ? .5f : 0) : 0, aligned && !paused,
                control: -1, pressed: (lt ? 1 : 0) + (rt ? 2 : 0));
        }

        internal void Practice(CommandBuffer buffer, Matrix4x4 frame, PilotTraining lesson, bool paused,
            bool tracked, bool lt, bool rt, bool guard)
        {
            int i = (int)lesson.Step;
            string action = paused ? "일시 정지" : !tracked ? "두 손을 헤드셋 앞에 보여 주세요" :
                lesson.Success ? (i == 4 ? "연습 완료" : "성공") :
                lesson.Release ? (i == 0 ? "양쪽 검지와 스틱을 놓으세요" : "버튼과 그립을 먼저 놓으세요") :
                i == 4 && guard ? "왼손 그립을 놓으세요" :
                i == 3 && rt ? "트리거를 쥔 채 왼쪽 아래로 휘두르세요" :
                i == 4 && (lt || rt) ? "트리거를 당긴 손을 앞으로 빠르게 뻗으세요" : Actions[i];
            Draw(buffer,frame,new Vector3(0,.15f,1.35f),.00166f,Topics[i],action,Tips[i],
                lesson.Progress,lesson.Success,lesson.SkipProgress,i+1,(lt ? 1 : 0) + (rt ? 2 : 0));
        }

        void Draw(CommandBuffer buffer, Matrix4x4 frame, Vector3 at, float scale, string header,
            string action, string note, float progress = 0, bool success = false, float skip = -1,
            int control = 0, int pressed = 0)
        {
            if (!Available) return;
            int fill = Mathf.RoundToInt(816 * progress), hold = Mathf.RoundToInt(240 * skip);
            if (header != lastHeader || action != lastAction || note != lastNote || lastFill != fill ||
                lastSkip != hold || success != lastSuccess || control != lastControl || pressed != lastPressed)
            {
                if (header != lastHeader || action != lastAction || note != lastNote || lastFill < 0 || control != lastControl)
                    font.RequestCharactersInTexture(header + action + note + "조작 연습A 길게 눌러 건너뛰기ABXY왼손오른손검지중지스틱그립트리거",Size,Style);
                lastHeader = header; lastAction = action; lastNote = note;
                lastControl = control; lastPressed = pressed;
                lastFill = fill; lastSkip = hold; lastSuccess = success;
                points.Clear(); colors.Clear(); uv.Clear(); triangles.Clear();
                Color accent = success ? Mint : Gold;
                if (header == null)
                {
                    Box(0,0,770,116,Ink);
                    Box(0,58,770,4,Gold);
                    Box(0,-58,770,4,Gold);
                    Label(action,0,0,46,718,Color.white);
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
                    Label(header,0,59,26,340,accent);
                    Label(action,0,3,41,776,success ? Mint : Color.white);
                    Label(note,0,-54,27,772,Pale);
                    if (control == -1 || control == 5)
                    {
                        Trigger(-72,"왼 검지",(pressed & 1) != 0);
                        Trigger(72,"오른 검지",(pressed & 2) != 0);
                    }
                    else if (control > 0) Controller(control,success || fill > 0 || (control == 4 && (pressed & 2) != 0));
                }
                mesh.Clear(false);
                mesh.SetVertices(points); mesh.SetUVs(0,uv); mesh.SetColors(colors);
                mesh.SetTriangles(triangles,0);
                material.mainTexture = font.material.mainTexture;
            }
            buffer.DrawMesh(mesh,frame * Matrix4x4.TRS(at,Quaternion.identity,Vector3.one * scale),material,0,0);
        }

        void Trigger(float x, string text, bool held)
        {
            Box(x,-149,130,58,held ? Mint : Ink);
            Box(x,-120,130,4,held ? Mint : Gold);
            Label(text,x,-149,23,114,held ? Ink : Pale);
        }

        // 컨트롤러를 위에서 내려다본 방향. 주황색 부분이 이번에 누를 버튼이다.
        void Controller(int control, bool active)
        {
            bool right = control == 2 || control == 4;
            float sign = right ? 1 : -1;
            Color accent = active ? Mint : Gold;
            var body = new Color(.11f,.145f,.18f);
            var quiet = new Color(.30f,.34f,.4f);
            Box(0,-307,83,83,Ink);
            Disc(0,-346,41,Ink);
            Disc(0,-227,84,Ink);
            Disc(0,-227,77,body);
            Box(0,-145,68,30,control == 4 ? accent : quiet);
            Box(-sign*47,-311,18,55,control == 3 ? accent : quiet);
            Disc(sign*33,-217,31,control == 1 ? accent : quiet);
            Disc(sign*33,-217,23,Ink);
            Disc(sign*33,-217,16,control == 1 ? accent : quiet);
            Disc(-sign*31,-199,23,control == 2 ? accent : Ink);
            Disc(-sign*25,-252,21,Ink);
            Label(right ? "B" : "Y",-sign*31,-199,30,38,control == 2 ? Ink : Pale);
            Label(right ? "A" : "X",-sign*25,-252,26,38,Pale);
            Label(right ? "오른손" : "왼손",0,-345,22,71,Pale);
            float y = control == 1 ? -217 : control == 2 ? -199 : control == 3 ? -311 : -145;
            float side = control == 3 ? 1 : -1;
            float inner = control == 1 ? 69 : control == 2 ? 59 : control == 3 ? 61 : 39;
            Box((125+inner)*.5f*side,y,125-inner,3,accent);
            Box(side*187,y,124,51,Ink);
            Label(control == 1 ? "스틱" : control == 2 ? "B" : control == 3 ? "그립" : "트리거",
                side*187,y,27,108,accent);
        }

        void Disc(float x, float y, float radius, Color color)
        {
            int start = points.Count;
            const int slices = 32;
            for (int i=0; i<slices; i++)
            {
                float a = i * (2f*Mathf.PI/slices);
                points.Add(new Vector3(x+Mathf.Cos(a)*radius,y+Mathf.Sin(a)*radius));
                colors.Add(color);
                uv.Add(Vector2.left);
                if (i<2) continue;
                triangles.Add(start); triangles.Add(start+i); triangles.Add(start+i-1);
            }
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
