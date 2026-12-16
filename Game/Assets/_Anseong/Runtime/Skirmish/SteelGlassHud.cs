using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 안성제철 조종석 A안. 한 아틀라스의 눈금, 바늘, 팔 마디, 경고등을 유리 면 위에 그린다.
    /// 카메라 대신 실제 조종석을 부모로 삼아 양쪽 눈에 같은 위치를 보인다.
    /// </summary>
    internal sealed class SteelGlassHud
    {
        enum Pane { Front, Left, Right, Roof }

        // 시안 좌표는 1600x1000, 세로 90도. 아틀라스는 아래 좌표의 2배 해상도로 제작했다.
        readonly struct Tile
        {
            public readonly float w, h, u, v, du, dv;
            public Tile(float x, float y, float width, float height)
            {
                w = width; h = height;
                u = x / 2048f; v = 1f - y / 2048f;
                du = w / 2048f; dv = -h / 2048f;
            }
        }
        static readonly Tile Glass = new(0, 0, 1040, 840);
        static readonly Tile Wave = new(1870, 860, 24, 28);
        static readonly Tile Cue = new(1710, 860, 146, 56);
        static readonly Tile Ladder = new(1410, 860, 270, 524);
        static readonly Tile Left = new(1060, 0, 220, 820), Right = new(1300, 0, 220, 820);
        static readonly Tile Upper = new(1540, 0, 90, 90), Lower = new(1640, 0, 90, 90);
        static readonly Tile Rotor = new(1750, 0, 146, 146), Segment = new(1920, 0, 22, 36), Needle = new(1960, 0, 32, 36);
        static readonly Tile Tracker = new(1540, 165, 470, 348), Opportunity = new(1020, 1270, 364, 192);
        static readonly Tile Chevron = new(1920, 540, 72, 100), Flare = new(1540, 666, 348, 138);
        static readonly Tile Boost = new(1908, 668, 74, 33), Dot = new(1910, 730, 40, 60);
        static readonly Tile Link = new(0, 860, 1000, 110), Health = new(0, 995, 490, 62), Stance = new(510, 995, 490, 62);
        static readonly Tile Arc = new(586, 1080, 380, 372), Warning = new(0, 1080, 560, 820);
        static readonly Tile BlockRight = new(1020, 860, 370, 145), BlockLeft = new(594, 1480, 370, 145);
        static readonly Color Silver = Color.white, Gold = new Color(1f, .49f, .18f), Mint = new Color(.07f, .90f, .46f);
        static readonly Color Red = new Color(1.25f, .115f, .055f);
        readonly List<Vector3> vertices = new(1024), uv = new(1024);
        readonly List<Color> colors = new(1024);
        readonly List<int> indices = new(1536);
        readonly Transform cockpit;
        readonly SkirmishMechArms arms;
        readonly GameObject surface;
        readonly Material material;
        readonly Mesh mesh;
        readonly Vector2[] joints = new Vector2[2];
        float clock;
        int epoch = -1;
        bool active;
        Camera monitor;
        float normalFov;

        public static SteelGlassHud Create(Transform cockpit, SkirmishMechArms pilot = null)
        {
            if (!cockpit) return null;
            var shader = Resources.Load<Shader>("SteelGlass");
            var atlas = Resources.Load<Texture2D>("SteelGlassAtlas");
            if (shader && shader.isSupported && atlas) return new SteelGlassHud(cockpit, shader, atlas, pilot);
            Debug.LogWarning("SteelGlass: 계기 재질을 불러오지 못해 기존 조종석 표시를 사용합니다.");
            return null;
        }

        SteelGlassHud(Transform root, Shader shader, Texture2D atlas, SkirmishMechArms pilot)
        {
            cockpit = root;
            arms = pilot ? pilot : Object.FindAnyObjectByType<SkirmishMechArms>(FindObjectsInactive.Include);
            surface = new GameObject("Steel glass | instruments");
            surface.transform.SetParent(root, false);
            mesh = new Mesh { name = "Cockpit glass | moving parts" };
            mesh.MarkDynamic();
            surface.AddComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(shader) { mainTexture = atlas };
            var renderer = surface.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.allowOcclusionWhenDynamic = false;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        void RestoreCamera()
        {
            if (monitor) monitor.fieldOfView = normalFov;
            monitor = null;
        }

        public void Hide()
        {
            if (!active) return;
            active = false;
            if (surface) surface.SetActive(false);
            RestoreCamera();
        }

        public void Dispose()
        {
            Hide();
            Release(surface);
            Release(material);
            Release(mesh);
        }

        static void Release(Object obj)
        {
            if (!obj) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }

        // 시안의 각 점을 조종석 기준 광선으로 바꿔 해당 유리와 만나는 곳에 둔다.
        // 기울어진 면에서 사각형의 대각선이 꺾여 보이지 않도록 투영 거리도 UV에 보관한다.
        void Corner(Vector2 point, Pane pane, float u, float v, Color tint)
        {
            float x = (point.x - 800f) * .002f, y = (500f - point.y) * .002f;
            float z = pane switch
            {
                Pane.Front => 1.018f / (1f + .10638f * y),
                Pane.Roof => .805f / y,
                _ => 1.018f / Mathf.Abs(x)
            };
            vertices.Add(new Vector3(x * z, 1.6f + y * z, z));
            uv.Add(new Vector3(u * z, v * z, z));
            colors.Add(tint);
        }

        // 시안의 계기판과 동일한 순서로 좌우 반전, 가로 95%, 전단 5도, 회전 6도를 적용한다.
        // 회전하는 바늘까지 이 좌표계를 공유해야 외곽 눈금과 계속 같은 반경을 유지한다.
        static Vector2 DialAxis(Vector2 v, int side) =>
            new(side * (.94480f * v.x + .01752f * v.y), -.09930f * v.x + 1.00367f * v.y);

        void Draw(Tile tile, float x, float y, Color tint, float opacity = 1f, float angle = 0f,
                  float sx = 1f, float sy = 1f, Pane pane = Pane.Front, float fill = 1f, int dial = 0)
        {
            if (opacity <= 0f || fill <= 0f) return;
            tint.a *= opacity;
            var p = new Vector2(x, y);
            float a = angle * Mathf.Deg2Rad;
            var right = angle == 0 ? Vector2.right : new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            var halfX = right * (.5f * tile.w * sx);
            var halfY = new Vector2(-right.y, right.x) * (.5f * tile.h * sy);
            if (dial != 0)
            {
                p = new Vector2(800 + dial * 316, 750) + DialAxis(p, dial);
                halfX = DialAxis(halfX, dial);
                halfY = DialAxis(halfY, dial);
            }
            var start = p - halfX;
            var end = p + (fill * 2f - 1f) * halfX;
            int i = vertices.Count;
            float u1 = tile.u + tile.du * fill;
            Corner(start - halfY, pane, tile.u, tile.v, tint);
            Corner(end - halfY, pane, u1, tile.v, tint);
            Corner(end + halfY, pane, u1, tile.v + tile.dv, tint);
            Corner(start + halfY, pane, tile.u, tile.v + tile.dv, tint);
            indices.Add(i); indices.Add(i+1); indices.Add(i+2);
            indices.Add(i); indices.Add(i+2); indices.Add(i+3);
        }

        // 짧은 3연속 점등 후 잔광이 사라진다. 계기 수치 자체는 흔들지 않는다.
        float Ping(float shift)
        {
            float t = (clock + shift) % 4.8f;
            return t < .63f ? Mathf.Pow(.5f + .5f * Mathf.Sin(t * 30f), 3f) * (1f - .65f * t) : 0f;
        }

        void LinkPulse()
        {
            Draw(Link, 800, 16, Silver, 1f, pane: Pane.Roof);
            for (int i = 0; i < 43; ++i)
            {
                float y = 22f - i * i * .0056f;
                float crest = Mathf.Max(0, 1f - Mathf.Abs((clock * 35f % 60f) - i) / 8f);
                float wave = Mathf.Abs(Mathf.Sin(i * .68f + clock * 5f) * Mathf.Cos(i * .19f - clock * 2f));
                float h = 2 + wave * ((i < 31 ? 11f : 6f) + 5f * crest + 4f * Ping(0));
                float alpha = .86f + .14f * crest;
                Draw(Wave, 686 - i * 5, y - h / 2, Silver, alpha, 0, 1, h / 16, Pane.Roof);
                Draw(Wave, 914 + i * 5, y - h / 2, Silver, alpha, 0, 1, h / 16, Pane.Roof);
            }
        }

        static Vector2 Radial(float degrees, float radius)
        {
            float a = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * radius;
        }

        void Dial(int side, float value, bool flash, bool deployment = false)
        {
            float p = Mathf.Clamp01(value);
            Color color = deployment ? (p >= .99f ? Mint : Silver) :
                flash || p < .2f ? Red : p < .38f ? Gold : Silver;
            float pulse = Ping(side > 0 ? 1.65f : 0f);
            float spin = clock * (side > 0 ? 36 : 29) + 8 * Mathf.Sin(clock * 1.6f);
            Draw(Rotor, 0, 0, color, .95f, spin, dial: side);
            // 눈금은 회전하지 않는다. 안쪽 주광과 외측 반사광만 서로 다른 속도로 움직인다.
            var dot = Radial(spin, 56);
            Draw(Flare, dot.x, dot.y, color, .14f + .27f * pulse, spin, .31f, .25f, dial: side);
            // 긴 호를 따라 다른 속도로 지나가는 짧은 세 눈금.
            float sweep = Mathf.Repeat(clock * .27f + (side > 0 ? .4f : 0), 1);
            for (int i = 0; i < 3; ++i)
            {
                float a = 130 - 260 * sweep + i * 3;
                var tick = Radial(a, 97);
                Draw(Dot, tick.x, tick.y, color,
                    Mathf.Sin(sweep * Mathf.PI) * (1 - .26f * i), a, .09f, .16f, dial: side);
            }
            for (int i = 0; i < 24; i++)
            {
                float angle = -139f + i * 11.58f + 5.15f;
                Vector2 pos = Radial(angle, 73);
                float alpha = Mathf.Clamp01(p * 24f - i);
                Color tint = i >= Mathf.CeilToInt(p * 24f) - 2 ? color : color * new Color(.77f, .79f, .78f);
                Draw(Segment, pos.x, pos.y, tint, .13f + .84f * alpha, angle, dial: side);
            }
            float needle = -139f + p * 278f;
            var at = Radial(needle, 93);
            Draw(Needle, at.x, at.y, color, 1, needle, dial: side);
            Draw(Flare, 0, 91, color, .06f + .38f * pulse, 0, .44f, .22f, dial: side);
        }
        void Arm(int side, float dt, bool hit, bool reset, bool charged = false)
        {
            bool right = side > 0;
            int index = right ? 1 : 0;
            Pane pane = right ? Pane.Right : Pane.Left;
            float x = 800 + side * 689;
            Draw(right ? Right : Left, 800 + side * 690, 465, Silver, .85f, pane: pane);
            var pose = Vector2.zero;
            if (arms && arms.ReadArmPose(right, out var a, out var b))
            {
                a = cockpit.InverseTransformDirection(a);
                b = cockpit.InverseTransformDirection(b);
                // 작은 도식 안에 실제 양팔의 굽힘과 좌우 움직임을 축약한다.
                pose.x = Mathf.Clamp(-8 * a.x - side * 4f * a.z, -9f, 9f);
                pose.y = Mathf.Clamp(-13 * b.x + side * (8 * b.y + 3 * b.z), -14f, 14f);
            }
            var joint = joints[index] = reset ? pose : Vector2.Lerp(joints[index], pose, 1 - Mathf.Exp(-14 * dt));
            var elbow = new Vector2(x, 323) - Radial(joint.x, 70);
            var shoulder = elbow + Radial(joint.x, 45);
            var wrist = elbow - Radial(joint.y, 45);
            Color color = charged ? Gold : hit ? Red : Silver;
            if (charged) Draw(Flare, wrist.x, wrist.y, Gold, .82f, 0, .72f, .56f, pane);
            float ping = Ping(right ? 1.65f : 0);
            Draw(Upper, shoulder.x, shoulder.y, color, .61f, joint.x, -side * .93f, 1, pane);
            Draw(Lower, wrist.x, wrist.y, color, .60f, joint.y, -side * .93f, 1, pane);
            float t = ((clock + (right ? 2.2f : 0)) % 3.8f) / 1.5f;
            if (t < 1)
                Draw(Flare, x, 309 + t * 170, color, .72f * Mathf.Sin(t * Mathf.PI), 0, .45f, .23f, pane);
            Draw(Flare, x, 523, color, .08f + .31f * ping, 0, .42f, .32f, pane);
        }

        void Threat(int side, bool heavy, bool directional)
        {
            Color color = heavy ? new Color(1.28f, .17f, .19f) : Silver;
            float glow = .91f + .09f * Mathf.Sin(clock * 9);
            Draw(Warning, 800 + side * 240, 540, color, glow * .83f, 0, side);
            Draw(Arc, 800 + side * 324, 467, color, glow, 0, side);
            if (!directional) return;
            Draw(side > 0 ? BlockRight : BlockLeft, 800 + side * 326, 550, Silver);
            for (int i = 0; i < 3; i++)
            {
                float phase = clock * 8 - i * 1.35f;
                Draw(Chevron, 800 + side * (349 + 38 * i + 6 * Mathf.Sin(phase)), 467,
                    heavy ? Red : i == 2 ? new Color(1, .87f, .61f) : Gold, (.84f + .16f * Mathf.Cos(phase)) * (.81f + .095f * i), 0, side);
            }
        }

        void Bars(float hp, float opening, float posture)
        {
            // 두 곡선은 다른 반경을 쓴다. 아틀라스의 투명 여백을 빼고 왼쪽 끝부터 자른다.
            float fraction = Mathf.Clamp01(hp);
            if (fraction > 0) Draw(Health, 800, 238, Silver, fill: .033f + .934f * fraction);
            float balance = opening > 0 ? opening : Mathf.Clamp01(posture);
            if (balance > 0)
                Draw(Stance, 800, 254, opening > 0 ? Mint : Silver, fill: .069f + .862f * balance);
        }

        void PhaseMark(float remaining)
        {
            float angle = Mathf.Lerp(-11f, 11f, remaining);
            var p = Radial(angle, 1200);
            Draw(Dot, 800 + p.x, -951 - p.y, Silver, .94f, -angle, .093f, .34f);
        }

        void Enemy(SkirmishState st, SkirmishSettings s, float hp, float opening)
        {
            Bars(hp, opening, st.finale == FinaleStep.None ? st.gruntPosture : 0f);
            if (s.grunts != null && st.gruntIndex < s.grunts.Length)
            {
                var wave = s.grunts[st.gruntIndex];
                if (wave?.acts != null && wave.spec != null && wave.spec.hp > 0f)
                    foreach (var act in wave.acts)
                        PhaseMark(act.belowHp / wave.spec.hp);
            }
            var target = cockpit.InverseTransformPoint(SkirmishSession.GruntCenter(st, s));
            target.y += s.gruntHeight * .34f;
            LockOn(target, opening);
        }

        void LockOn(Vector3 target, float opening)
        {
            if (target.z > 0)
            {
                float x = 500 * target.x / target.z;
                float y = 500 * (target.y - 1.6f) / target.z;
                if (Mathf.Abs(x) < 460 && Mathf.Abs(y) < 450)
                    Draw(Tracker, 800 + Mathf.Clamp(x, -240, 240), 500 - Mathf.Clamp(y, -170, 72),
                        opening > 0 ? Mint : Gold, .82f + .14f * Mathf.Sin(clock * 4));
            }
            if (opening > 0)
                Draw(Opportunity, 800, 705, new Color(.50f, .79f, .90f), .98f + .02f * Mathf.Sin(clock * 9));
        }

        bool BeginFrame(int round, Transform head, bool vr, float dt)
        {
            bool reset = !active || epoch != round;
            if (reset)
            {
                epoch = round;
                active = true;
                surface.SetActive(true);
                clock = 0;
            }
            // 모니터에서만 앞유리 전체가 보이게 한다. XR 투영과 추적에는 관여하지 않는다.
            if (vr) RestoreCamera();
            else if (head && !monitor && head.TryGetComponent<Camera>(out var cam) && !cam.stereoEnabled)
            {
                monitor = cam;
                normalFov = cam.fieldOfView;
                // 16:10 시안은 세로 90도. 폭이 좁은 모니터에서도 양쪽 팔 계기를 남긴다.
                monitor.fieldOfView = Mathf.Max(normalFov, 2 * Mathf.Rad2Deg * Mathf.Atan(Mathf.Max(1, 1.6f / Mathf.Max(1, cam.aspect))));
            }
            clock += dt;
            vertices.Clear(); colors.Clear(); uv.Clear(); indices.Clear();
            return reset;
        }

        void Frame(float dt, bool reset, bool finishing, bool charged, float opening,
                   bool left, bool right, bool leftHit, bool rightHit)
        {
            Draw(Glass, 800, 540, Silver, finishing ? .38f : .98f);
            if (!finishing) Draw(Cue, 800, 282, opening > 0 ? Mint : Gold);
            if (!left) Draw(Ladder, 425, 424, Silver, .9f, sx: -1);
            if (!right) Draw(Ladder, 1175, 424, Silver, .9f);
            LinkPulse();
            Arm(-1, dt, leftHit, reset, charged);
            Arm(1, dt, rightHit, reset, charged);
        }

        void Charge(FinishPose hands, float p, bool armed)
        {
            // 두 손이 모이면 양쪽 눈금이 호를 따라 동시에 차오른다.
            for (int side = -1; side <= 1; side += 2)
            {
                bool ready = (hands & (side < 0 ? FinishPose.LeftBack : FinishPose.RightBack)) != 0;
                Color color = armed ? Silver : Gold;
                float x = 800 + side * 266;
                for (int k = 0; k < 18; k++)
                {
                    float a = (k - 8.5f) * 5f;
                    var pt = Radial(a, 177f);
                    float fill = Mathf.Clamp01(p * 18 - k);
                    Draw(Segment, x + side * (pt.y + 177), 559 - pt.x, color,
                        (ready ? .31f : .11f) + .69f * fill, 90 + side * a, .68f, .72f);
                }
                Draw(Rotor, x, 559, color, ready || p > 0 ? .98f : .25f, side * clock * (45 + p * 90), .52f, .52f);
                Draw(Flare, x, 559, color, p * (.72f + .19f * Mathf.Sin(clock * 14)), 0f, .54f, .5f);
            }
        }

        public void Show(SkirmishState st, SkirmishSettings s, Transform head, bool vr, float dt,
                         float hp, float opening, bool left, bool right, bool bodyHit, bool leftHit, bool rightHit)
        {
            bool reset = BeginFrame(st.epoch, head, vr, dt);
            bool finishing = s.Exhibition && st.finale != FinaleStep.None;
            Frame(dt, reset, finishing, s.Exhibition && st.FistsCharged, opening, left, right, leftHit, rightHit);
            if (st.finale == FinaleStep.Charge || st.finale == FinaleStep.Armed)
                Charge(st.finishPose, st.finaleProgress, st.finale == FinaleStep.Armed);
            if (!finishing)
            {
                Dial(-1, st.hull / Mathf.Max(1, s.mechHull), bodyHit || leftHit || rightHit);
                Dial(1, st.shieldBroken ? 0 : st.guardEnergy, leftHit);
                if (st.gruntIndex >= 0 && st.gruntStep != GruntStep.Dead) Enemy(st, s, hp, opening);
                if (left) Threat(-1, st.gruntRed, !right);
                if (right) Threat(1, st.gruntRed, !left);
                float ready = s.dashCooldown > 0 ? Mathf.Clamp01(1 - st.dashCool / s.dashCooldown) : 1;
                BoostLamps(ready, s.dashDistance > 0, left, right);
            }
            Upload();
        }

        void BoostLamps(float ready, bool enabled, bool left, bool right)
        {
            for (int i = -1; i <= 1; ++i)
                Draw(Boost, 800 + i * 53, 878 - Mathf.Abs(i) * 2, Silver,
                    enabled ? .12f + .88f * Mathf.Clamp01(ready * 3 - i - 1) : .06f, -4 * i);
            for (int i = -1; i <= 1; i += 2)
            {
                float u = Mathf.Repeat(.22f * clock + i * .25f, 1f);
                Draw(Flare, 800 + i * (442 + 34 * Mathf.Sin(Mathf.PI * u)), 236 + 384 * u,
                     Silver, Mathf.Sin(u * Mathf.PI) * ((i < 0 ? left : right) ? .11f : .66f), 90, .74f, .46f);
            }
        }

        // 새 VR 보스전은 서버의 전시판 상태가 멈춘 뒤에도 진행된다.
        // 판정에 쓰는 같은 시간, 보스 본, 양손 추적값으로 유리 계기를 갱신한다.
        float damageFlash;
        public void ShowDuel(FoundryDuel duel, Vector3 chest, FinishPose hands, float boost, float dt)
        {
            if (duel.Finished || duel.Clip == "break" || duel.Clip == "fall")
            {
                Hide();
                return;
            }
            bool reset = BeginFrame(0, null, true, dt);
            damageFlash = duel.Struck ? .25f : reset ? 0 : Mathf.Max(0, damageFlash - dt);
            bool warning = duel.NextHit < 1.3f || (duel.HitIndex > 0 && !float.IsInfinity(duel.NextHit));
            float opening = duel.CounterRemaining;
            Frame(dt, reset, duel.Finishing, duel.Finishing && duel.FinishTime > 0,
                opening, warning, warning, false, false);
            if (duel.Finishing)
                Charge(hands, Mathf.Clamp01(duel.FinishTime / FoundryDuel.FinishCharge), duel.VRArmed);
            else
            {
                // 이 모드에는 기체 HP 소모가 없고, 방패는 실제 전개량으로 판정한다.
                Dial(-1, 1f, damageFlash > 0);
                Dial(1, arms ? arms.ShieldDeployment : 0f, false, deployment: true);
                Bars(duel.Health / 100f, opening, 0);
                PhaseMark(.4f);
                LockOn(cockpit.InverseTransformPoint(chest), opening);
                // 방어 방향은 구분하지 않으므로 좌우 지시 문구는 넣지 않는다.
                if (warning)
                {
                    Threat(-1, true, false);
                    Threat(1, true, false);
                }
                BoostLamps(boost, true, warning, warning);
            }
            Upload();
        }

        void Upload()
        {
            mesh.Clear(false);
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
        }
    }
}
