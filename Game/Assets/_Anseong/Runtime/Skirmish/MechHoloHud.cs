using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Anseong.Skirmish
{
    /// <summary>
    /// P1 조종석의 홀로그램 HUD(선·원형 계기·글자, 전부 코드로 그린다). 얼굴에 붙어 따라다니는 것은 하나도 없다:
    /// 헤드셋에서는 고개를 따라오는 화면이 눈을 피로하게 하고 멀미를 부른다.
    /// <list type="bullet">
    /// <item>유리 패널(조종석에 고정): 왼쪽 = 내 로봇(내구도·차폐판), 오른쪽 = 상대와 P2(적 체력·상태·미사일).</item>
    /// <item>표적 테두리(세상에 고정): 적 둘레의 모서리 표시. 공격이 오는 쪽 변이 굵어지고, 가드를 굳히면 포격을 요청한다.</item>
    /// <item>순간 알림(조종석 위쪽에 고정): 막음·피격·격파가 잠깐 떴다 사라진다.</item>
    /// </list>
    /// 화면은 처음 보여 줄 때 만든다(씬·프리팹에 UI를 저장하지 않음).
    /// </summary>
    public class MechHoloHud : MonoBehaviour, Anseong.Core.ITunable
    {
        public void AddTuning(Anseong.Core.TuningList list)
        {
            const string Group = "교전: 계기";
            list.Describe(Group, "양옆 유리 패널의 글자를 읽어 보고, 적을 볼 때 표적 테두리가 몸을 가리는지 본다.");
            list.AddFloat(Group, "sk.hud.bracketSize", "표적 테두리 크기(적 키 배수)", () => bracketSize, v => bracketSize = v, 0.2f, 1.3f, 0.05f);
            list.AddFloat(Group, "sk.hud.bracketRaise", "표적 테두리 높이(적 키 배수)", () => bracketRaise, v => bracketRaise = v, -0.3f, 0.5f, 0.02f);
            list.AddCheck(Group, "sk.hudRead", "양옆 패널의 글자와 숫자가 읽힌다");
            list.AddCheck(Group, "sk.hudBracket", "표적 테두리가 적의 몸을 가리지 않는다");
        }

        [SerializeField, Tooltip("P1 조종석(원점 = 발밑). 유리 패널과 알림이 여기에 붙는다.")] Transform cockpit;
        [SerializeField, Tooltip("머리(카메라). 표적 테두리가 이쪽을 본다.")] Transform head;
        [SerializeField, Tooltip("차폐판 상태를 읽을 로봇 팔(없으면 표시하지 않음).")] SkirmishMechArms arms;
        [SerializeField] string[] osFontNames = { "Malgun Gothic", "맑은 고딕", "Arial" };

        [Header("자리(조종석 기준 m). 눈은 대략 (0, 1.6, 0)")]
        [SerializeField] Vector3 leftPanel = new Vector3(-0.62f, 1.36f, 1f);
        [SerializeField, Tooltip("패널이 안쪽을 보도록 돌린 각도(°).")] float panelYaw = 28f;
        [SerializeField] Vector3 alertPosition = new Vector3(0f, 1.95f, 1f);
        [SerializeField, Min(0.1f), Tooltip("알림이 떠 있는 시간(초).")] float alertSeconds = 0.8f;
        [SerializeField, Range(0.2f, 1.3f), Tooltip("표적 테두리의 크기(적의 키 배수).")] float bracketSize = 0.5f;
        [SerializeField, Range(-0.3f, 0.5f), Tooltip("표적 테두리를 적의 몸 가운데에서 위로 올리는 정도(적의 키 배수).")] float bracketRaise = 0.22f;
        [SerializeField, Min(0f), Tooltip("혼자 할 때 속임 베기: 예고가 시작되고 이 시간(초) 동안 불 셋이 차례로 켜진 뒤에 진짜 쪽이 나온다. 0이면 바로 나온다.")] float feintReadSeconds = 0.9f;
        [SerializeField, Tooltip("보스전: 양옆 패널, 순간 알림, 표적 테두리의 모서리와 거리 숫자를 그리지 않는다(체력과 상태는 보스전 화면 표시가 맡는다). 보스 둘레에 뜨는 표시(속임 베기의 쪽, 딱 맞춰 막을 때)만 남긴다.")] bool cuesOnly;

        /// <summary>보스전 장면을 만드는 메뉴가 켠다.</summary>
        public void SetCuesOnly(bool value) => cuesOnly = value;
        /// <summary>보스 둘레의 표시만 그리는가(보스전).</summary>
        public bool CuesOnly => cuesOnly;

        [Header("색")]
        [SerializeField] Color main = new Color(0.35f, 0.95f, 1f, 0.9f);
        [SerializeField] Color warn = new Color(1f, 0.72f, 0.2f, 0.95f);
        [SerializeField] Color danger = new Color(1f, 0.28f, 0.2f, 0.95f);
        [SerializeField] Color strike = new Color(1f, 1f, 1f, 0.95f);
        [SerializeField, Tooltip("패널 뒷판. 밝은 하늘이나 바닥 위에서도 글자가 읽히게 한다.")] Color backing = new Color(0.01f, 0.07f, 0.09f, 0.42f);

        [Header("빛 번짐")]
        [SerializeField, Tooltip("빛을 더하는 UI 셰이더(Anseong/HoloUI). 메뉴가 채운다. 비면 번짐 없이 선만 그린다.")] Shader glowShader;
        [SerializeField, Range(0f, 1f), Tooltip("번짐의 세기.")] float glowStrength = 0.38f;
        [SerializeField, Min(0.05f), Tooltip("패널이 켜지는 시간(초).")] float bootSeconds = 0.45f;

        Font font;
        Sprite ring, softRing, softBox, scanline;
        Material glowMaterial;
        readonly List<(Graphic core, Graphic glow)> glows = new List<(Graphic, Graphic)>();
        readonly List<Transform> spinners = new List<Transform>();
        Image hullFlash;
        Text targetDistance;
        float boot, lastNow, shownHull = -1f, hullFlashUntil, lastHull = -1f;
        bool wasPilot;

        public void BindGlow(Shader shader) => glowShader = shader;
        Transform left, right, alert, target;
        Image hullRing, enemyRing, sideBar;
        Text hullNumber, shieldLine, enemyTitle, enemyNumber, enemyState, partnerLine, alertText, targetText;
        readonly List<Graphic> targetLines = new List<Graphic>();
        float alertUntil;
        readonly Image[] feintLamps = new Image[3];
        Image timingRing;
        [SerializeField, Min(0.2f), Tooltip("딱 맞춰 막아야 하는 공격(모아 쏘기, 혼자 할 때의 큰 내려베기): 닿기 이 시간(초) 전부터 표적 테두리 둘레의 고리가 줄어든다.")] float timingLead = 1.5f;

        /// <summary>
        /// 딱 맞춰 막아야 하는 것이 로봇에 닿을 때까지 남은 시간(초, 순수). 해당하는 것이 없으면 -1.
        /// 모아 쏜 포탄: 날아오는 중이면 남은 거리로, 아직 모으는 중이면 쏘기까지 남은 시간에 날아올 시간을 더한다.
        /// 큰 내려베기: 혼자 할 때만(둘이 할 때는 P2가 때를 불러 준다).
        /// </summary>
        public static float PerfectContactIn(SkirmishState st, SkirmishSettings s)
        {
            if (!st.GruntAlive) return -1f;
            var chest = SkirmishSession.Chest(st, s);
            for (int i = 0; i < st.shells.Count; i++)
                if (st.shells[i].kind == ShellKind.ChargedShell)
                    return Vector3.Distance(st.shells[i].position, chest) / Mathf.Max(1f, st.shells[i].velocity.magnitude);
            bool telegraph = st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike;
            if (!telegraph) return -1f;
            if (st.gruntAttack == GruntAttack.ChargedShot)
            {
                var muzzle = st.gruntAiming ? st.gruntMuzzle : st.gruntPosition + Vector3.up * (s.gruntHeight * 0.6f);
                return st.gruntImpactIn + Vector3.Distance(muzzle, chest) / Mathf.Max(1f, s.bossChargedSpeed);
            }
            return st.gruntAttack == GruntAttack.BigSlam && s.singlePlayer ? st.gruntImpactIn : -1f;
        }

        /// <summary>남은 시간 → 때를 알리는 고리의 크기(순수). 1이면 표적 테두리에 딱 붙었고(지금 막아라), 멀수록 크다(가장 클 때 2.2).</summary>
        public static float TimingRingScale(float contactIn, float lead) => 1f + 1.2f * Mathf.Clamp01(contactIn / Mathf.Max(0.01f, lead));
        float feintSince = -1f;

        /// <summary>
        /// 혼자 할 때 속임 베기의 판독(순수): 예고가 시작되고 지난 시간으로 켜진 불의 수(0~3).
        /// 셋이 다 켜지면 계기가 진짜 쪽을 보여 준다. 보스의 몸은 끝까지 반대쪽으로 드는 척한다.
        /// </summary>
        public static int FeintLamps(float sinceTelegraph, float readSeconds)
            => readSeconds <= 0f ? 3 : Mathf.Clamp(Mathf.FloorToInt(sinceTelegraph / readSeconds * 3f), 0, 3);

        public void Bind(Transform cockpitRoot, Transform headTransform, SkirmishMechArms mechArms)
        {
            cockpit = cockpitRoot; head = headTransform; arms = mechArms;
        }

        // ── 만들기 ──

        Transform NewCanvas(string name, Transform parent, Vector2 size, float metersPerUnit)
        {
            var go = new GameObject(name);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = size;
            rect.localScale = Vector3.one * metersPerUnit;
            return rect;
        }

        Image Line(Transform parent, Vector2 position, Vector2 size)
        {
            var image = new GameObject("Line").AddComponent<Image>();
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            image.color = main;
            image.raycastTarget = false;
            // 패널의 가는 선은 번짐을 좁게, 멀리 있는 표적 테두리는 넓게.
            Glow(image, softBox, Vector2.one * (parent == target ? 18f : 6f), true);
            return image;
        }

        /// <summary>선·고리 뒤에 깔리는 부드러운 빛. 색은 매번 본체를 따라간다.</summary>
        void Glow(Image core, Sprite sprite, Vector2 spread, bool sliced)
        {
            if (glowMaterial == null) return;
            var image = new GameObject("Glow").AddComponent<Image>();
            var rect = image.rectTransform;
            rect.SetParent(core.rectTransform, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = -spread; rect.offsetMax = spread;
            image.sprite = sprite;
            if (sliced) image.type = Image.Type.Sliced;
            image.material = glowMaterial;
            image.raycastTarget = false;
            glows.Add((core, image));
        }

        Image Ring(Transform parent, Vector2 position, float size, float alpha)
        {
            var image = Line(parent, position, new Vector2(size, size));
            // 고리는 채워지는 양이 바뀌므로 번짐은 고리 전체가 아니라 같은 모양의 부드러운 고리로 따로 둔다.
            if (glows.Count > 0 && glows[glows.Count - 1].core == image)
            {
                var soft = (Image)glows[glows.Count - 1].glow;
                soft.sprite = softRing; soft.type = Image.Type.Filled; soft.fillMethod = Image.FillMethod.Radial360;
                soft.fillOrigin = (int)Image.Origin360.Top; soft.fillClockwise = true;
                soft.rectTransform.offsetMin = new Vector2(-size * 0.12f, -size * 0.12f);
                soft.rectTransform.offsetMax = new Vector2(size * 0.12f, size * 0.12f);
            }
            image.sprite = ring;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Radial360;
            image.fillOrigin = (int)Image.Origin360.Top;
            image.fillClockwise = true;
            image.color = new Color(main.r, main.g, main.b, main.a * alpha);
            return image;
        }

        Text Label(Transform parent, Vector2 position, Vector2 size, int fontSize, TextAnchor anchor, string value = "")
        {
            var text = new GameObject("Text").AddComponent<Text>();
            var rect = text.rectTransform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            text.font = font;
            text.fontSize = fontSize;
            text.alignment = anchor;
            text.color = main;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = value;
            return text;
        }

        /// <summary>가장자리가 부드러운 흰 고리(원형 계기용).</summary>
        static Sprite MakeRing(int size, float inner, float outer) => MakeRing(size, inner, outer, 1.5f / (size * 0.5f));

        /// <summary>가운데가 진하고 가장자리로 갈수록 옅어지는 네모(늘려 쓰는 번짐용).</summary>
        static Sprite MakeSoftBox(int size, int border)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float ax = Mathf.Clamp01(Mathf.Min(x + 0.5f, size - x - 0.5f) / border);
                    float ay = Mathf.Clamp01(Mathf.Min(y + 0.5f, size - y - 0.5f) / border);
                    float a = Mathf.SmoothStep(0f, 1f, ax) * Mathf.SmoothStep(0f, 1f, ay);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a * a);
                }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * border);
        }

        /// <summary>가로 줄무늬(패널에 깔리는 주사선).</summary>
        static Sprite MakeScanline()
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[16];
            for (int i = 0; i < 16; i++) pixels[i] = new Color(1f, 1f, 1f, i / 4 == 0 ? 1f : 0f);
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
        }

        static Sprite MakeRing(int size, float inner, float outer, float soft)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float r = new Vector2(x + 0.5f - half, y + 0.5f - half).magnitude / half;
                    float a = Mathf.Clamp01((r - inner) / soft) * Mathf.Clamp01((outer - r) / soft);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        void Build()
        {
            font = Font.CreateDynamicFontFromOSFont(osFontNames, 48);
            ring = MakeRing(256, 0.78f, 0.96f);
            softRing = MakeRing(256, 0.52f, 1f, 0.2f);
            softBox = MakeSoftBox(32, 12);
            scanline = MakeScanline();
            if (glowShader != null) glowMaterial = new Material(glowShader) { name = "Holo glow" };

            // 왼쪽: 내 로봇.
            left = NewCanvas("Holo left (내 로봇)", cockpit, new Vector2(400f, 320f), 0.001f);
            left.localPosition = leftPanel;
            left.localRotation = Quaternion.Euler(8f, -panelYaw, 0f);
            Frame(left, 400f, 320f);
            Label(left, new Vector2(0f, 128f), new Vector2(360f, 40f), 26, TextAnchor.MiddleLeft, "기체");
            Dial(left, new Vector2(-80f, 10f), 170f);
            Ring(left, new Vector2(-80f, 10f), 170f, 0.2f);
            hullRing = Ring(left, new Vector2(-80f, 10f), 170f, 1f);
            hullNumber = Label(left, new Vector2(-80f, 10f), new Vector2(170f, 80f), 54, TextAnchor.MiddleCenter);
            Label(left, new Vector2(90f, 40f), new Vector2(160f, 40f), 24, TextAnchor.MiddleLeft, "내구도");
            shieldLine = Label(left, new Vector2(0f, -122f), new Vector2(360f, 44f), 28, TextAnchor.MiddleLeft);

            // 오른쪽: 상대와 P2.
            right = NewCanvas("Holo right (상대)", cockpit, new Vector2(400f, 320f), 0.001f);
            right.localPosition = new Vector3(-leftPanel.x, leftPanel.y, leftPanel.z);
            right.localRotation = Quaternion.Euler(8f, panelYaw, 0f);
            Frame(right, 400f, 320f);
            enemyTitle = Label(right, new Vector2(0f, 128f), new Vector2(360f, 40f), 26, TextAnchor.MiddleLeft);
            Dial(right, new Vector2(80f, 10f), 170f);
            Ring(right, new Vector2(80f, 10f), 170f, 0.2f);
            enemyRing = Ring(right, new Vector2(80f, 10f), 170f, 1f);
            enemyNumber = Label(right, new Vector2(80f, 10f), new Vector2(170f, 80f), 54, TextAnchor.MiddleCenter);
            enemyState = Label(right, new Vector2(-100f, 30f), new Vector2(170f, 90f), 30, TextAnchor.MiddleLeft);
            partnerLine = Label(right, new Vector2(0f, -122f), new Vector2(360f, 44f), 28, TextAnchor.MiddleLeft);
            // 속임 베기 판독의 불 셋(혼자 할 때만 켜진다).
            for (int i = 0; i < feintLamps.Length; i++)
            {
                feintLamps[i] = Line(right, new Vector2(-160f + i * 40f, -52f), new Vector2(26f, 26f));
                feintLamps[i].enabled = false;
            }

            // 알림.
            alert = NewCanvas("Holo alert", cockpit, new Vector2(900f, 120f), 0.001f);
            alert.localPosition = alertPosition;
            alert.localRotation = Quaternion.Euler(-18f, 0f, 0f);
            alertText = Label(alert, Vector2.zero, new Vector2(900f, 120f), 72, TextAnchor.MiddleCenter);

            // 표적 테두리: 1000 단위 = 적의 키보다 조금 큰 정사각형.
            target = NewCanvas("Holo target bracket", null, new Vector2(1000f, 1000f), 0.03f);
            const float c = 430f, arm = 150f, thick = 14f;
            foreach (int sx in new[] { -1, 1 })
                foreach (int sy in new[] { -1, 1 })
                {
                    targetLines.Add(Line(target, new Vector2(sx * (c - arm * 0.5f), sy * c), new Vector2(arm, thick)));
                    targetLines.Add(Line(target, new Vector2(sx * c, sy * (c - arm * 0.5f)), new Vector2(thick, arm)));
                }
            sideBar = Line(target, Vector2.zero, new Vector2(34f, 520f));
            // 때를 알리는 고리: 가는 고리가 표적 테두리로 줄어들어 딱 붙는 순간이 막을 때다.
            // 번짐은 붙이지 않는다(번짐이 보스의 몸을 덮는다).
            timingRing = new GameObject("Timing ring").AddComponent<Image>();
            timingRing.rectTransform.SetParent(target, false);
            timingRing.rectTransform.sizeDelta = new Vector2(1000f, 1000f);
            timingRing.sprite = MakeRing(512, 0.95f, 0.995f);
            timingRing.raycastTarget = false;
            timingRing.enabled = false;
            targetText = Label(target, new Vector2(0f, -520f), new Vector2(1000f, 110f), 84, TextAnchor.MiddleCenter);
            targetDistance = Label(target, new Vector2(330f, 495f), new Vector2(300f, 80f), 60, TextAnchor.MiddleRight);
        }

        /// <summary>원형 계기 둘레의 눈금과, 천천히 도는 가는 호 두 개.</summary>
        void Dial(Transform panel, Vector2 center, float size)
        {
            float radius = size * 0.5f + 12f;
            for (int i = 0; i < 36; i++)
            {
                float angle = i * 10f * Mathf.Deg2Rad;
                bool major = i % 9 == 0;
                var tick = new GameObject("Tick").AddComponent<Image>();
                tick.rectTransform.SetParent(panel, false);
                tick.rectTransform.anchoredPosition = center + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * (radius + (major ? 4f : 0f));
                tick.rectTransform.sizeDelta = new Vector2(2f, major ? 14f : 6f);
                tick.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -i * 10f);
                tick.color = new Color(main.r, main.g, main.b, major ? 0.8f : 0.4f);
                tick.raycastTarget = false;
            }
            foreach (var (scale, fill, alpha) in new[] { (1.34f, 0.16f, 0.55f), (1.48f, 0.07f, 0.35f) })
            {
                var arc = Ring(panel, center, size * scale, alpha);
                arc.fillAmount = fill;
                spinners.Add(arc.rectTransform);
                // 도는 호는 가늘게 보여야 하므로 번짐을 떼어 낸다.
                if (glows.Count > 0 && glows[glows.Count - 1].core == arc)
                {
                    if (Application.isPlaying) Destroy(glows[glows.Count - 1].glow.gameObject); else DestroyImmediate(glows[glows.Count - 1].glow.gameObject);
                    glows.RemoveAt(glows.Count - 1);
                }
            }
        }

        /// <summary>패널 위아래의 가는 선과 모서리 표시.</summary>
        void Frame(Transform panel, float width, float height)
        {
            float w = width * 0.5f, h = height * 0.5f;
            var back = new GameObject("Backing").AddComponent<Image>();
            back.rectTransform.SetParent(panel, false);
            back.rectTransform.sizeDelta = new Vector2(width, height);
            back.color = backing;
            back.raycastTarget = false;
            if (glowMaterial != null)
            {
                var lines = new GameObject("Scanlines").AddComponent<Image>();
                lines.rectTransform.SetParent(panel, false);
                lines.rectTransform.sizeDelta = new Vector2(width, height);
                lines.sprite = scanline;
                lines.type = Image.Type.Tiled;
                lines.material = glowMaterial;
                lines.color = new Color(main.r, main.g, main.b, 0.07f);
                lines.raycastTarget = false;
            }
            if (panel == left)
            {
                // 내구도가 깎이는 순간 패널 전체가 잠깐 붉게 번쩍인다.
                hullFlash = new GameObject("Hit flash").AddComponent<Image>();
                hullFlash.rectTransform.SetParent(panel, false);
                hullFlash.rectTransform.sizeDelta = new Vector2(width, height);
                hullFlash.color = Color.clear;
                hullFlash.raycastTarget = false;
            }
            Line(panel, new Vector2(0f, h), new Vector2(width, 2f));
            Line(panel, new Vector2(0f, -h), new Vector2(width, 2f));
            foreach (int s in new[] { -1, 1 })
            {
                Line(panel, new Vector2(s * w, h - 14f), new Vector2(3f, 30f));
                Line(panel, new Vector2(s * w, -h + 14f), new Vector2(3f, 30f));
            }
            Line(panel, new Vector2(-w + 80f, h - 58f), new Vector2(120f, 4f));
        }

        // ── 보여 주기 ──

        /// <param name="now">알림을 끄는 데 쓰는 현재 시각(초).</param>
        public void Show(SkirmishState st, SkirmishSettings s, IReadOnlyList<SkirmishEvent> events, bool asPilot, float now)
        {
            if (cockpit == null) return;
            if (left == null) Build();
            // 보스전에서는 조종석이 켜져 있어도 패널을 그리지 않으니, 자리에 앉지 않았을 때도 먼저 꺼 둔다.
            if (left.gameObject.activeSelf == cuesOnly)
            {
                left.gameObject.SetActive(!cuesOnly); right.gameObject.SetActive(!cuesOnly); alert.gameObject.SetActive(!cuesOnly);
                foreach (var line in targetLines) line.enabled = !cuesOnly;
                targetDistance.enabled = !cuesOnly;
                // 글자는 보스의 머리 위에 띄운다(아래쪽은 방패와 보스 체력 줄, 자막이 차지한다).
                targetText.rectTransform.anchoredPosition = new Vector2(0f, cuesOnly ? 640f : -520f);
            }
            if (target.gameObject.activeSelf && !asPilot) target.gameObject.SetActive(false);
            if (!asPilot) { wasPilot = false; return; }   // 패널과 알림은 조종석의 자식이라 조종석과 함께 꺼진다.

            float dt = Mathf.Clamp(now - lastNow, 0f, 0.1f);
            lastNow = now;
            // 켜질 때: 가운데에서 옆으로 펼쳐진다. 에디터에서 찍을 때는 바로 다 켠다.
            if (!wasPilot) { boot = 0f; shownHull = lastHull = st.hull; }
            wasPilot = true;
            boot = Application.isPlaying ? Mathf.MoveTowards(boot, 1f, dt / bootSeconds) : 1f;
            float open = Mathf.SmoothStep(0f, 1f, boot);
            left.localScale = right.localScale = new Vector3(Mathf.Lerp(0.02f, 1f, open), Mathf.Lerp(0.6f, 1f, open), 1f) * 0.001f;
            for (int i = 0; i < spinners.Count; i++) spinners[i].localRotation = Quaternion.Euler(0f, 0f, (i % 2 == 0 ? -35f : 22f) * now + i * 70f);

            // 내 로봇. 숫자와 고리는 깎인 값으로 미끄러지듯 따라간다.
            if (st.hull < lastHull - 0.01f) hullFlashUntil = now + 0.35f;
            lastHull = st.hull;
            shownHull = Mathf.MoveTowards(shownHull, st.hull, 80f * dt + (Application.isPlaying ? 0f : 1000f));
            if (hullFlash != null) hullFlash.color = new Color(danger.r, danger.g, danger.b, 0.45f * Mathf.Clamp01((hullFlashUntil - now) / 0.35f));
            float hull = Mathf.Clamp01(shownHull / Mathf.Max(1f, s.mechHull));
            var hullColor = hull > 0.5f ? main : hull > 0.25f ? warn : danger;
            hullRing.fillAmount = hull;
            hullRing.color = hullNumber.color = hullColor;
            hullNumber.text = Mathf.CeilToInt(shownHull).ToString();
            if (st.shieldBroken) { shieldLine.text = "차폐판  파손"; shieldLine.color = warn; }
            else if (arms == null) shieldLine.text = "";
            else
            {
                bool ready = arms.ShieldReady;
                shieldLine.text = ready ? (st.guarding ? "차폐판  막는 중" : "차폐판  펴짐") : "차폐판  접힘";
                shieldLine.color = ready ? main : warn;
            }

            // 상대.
            bool present = st.gruntIndex >= 0 && s.grunts != null && st.gruntIndex < s.grunts.Length;
            bool alive = present && st.gruntStep != GruntStep.Dead;
            var stateColor = main;
            string state = "";
            // 혼자 할 때 속임 베기: 쪽을 불러 줄 사람이 없으니 계기가 읽어 준다. 불 셋이 차례로 켜지고, 다 켜지면 진짜 쪽이 나온다.
            bool feint = alive && s.singlePlayer && st.gruntAttack == GruntAttack.Feint
                         && (st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike);
            if (!feint) feintSince = -1f;
            else if (feintSince < 0f) feintSince = now;
            int lamps = !feint ? 0 : Application.isPlaying ? FeintLamps(now - feintSince, feintReadSeconds) : 3;
            bool feintKnown = lamps >= 3;
            bool feintLeft = st.gruntSide == Pilot.PilotSide.Left;
            for (int i = 0; i < feintLamps.Length; i++)
            {
                feintLamps[i].enabled = feint;
                feintLamps[i].color = i >= lamps ? new Color(main.r, main.g, main.b, 0.22f) : feintKnown ? danger : warn;
            }
            if (alive)
                switch (st.gruntStep)
                {
                    case GruntStep.Rise: case GruntStep.Hold: case GruntStep.Strike:
                        // 속임 베기의 쪽과 큰 내려베기의 때는 P2가 불러 줘야 한다. 여기서는 알려 주지 않는다.
                        switch (st.gruntAttack)
                        {
                            case GruntAttack.Feint:
                                state = !s.singlePlayer ? "속임수\n지원을 들어라" : !feintKnown ? "속임수\n판독 중" : feintLeft ? "속임수\n왼쪽 막아라" : "속임수\n오른쪽 막아라";
                                break;
                            case GruntAttack.Kick: state = "발차기\n막아라"; break;
                            case GruntAttack.Sweep: state = "회전 베기\n뒤로 빠져라"; break;
                            case GruntAttack.JumpSlam: state = "뛰어 내려찍기\n벗어나라"; break;
                            case GruntAttack.Slide: state = "쫓아온다\n왼쪽 막아라"; break;
                            case GruntAttack.Shot: state = "포격\n막거나 걸어라"; break;
                            case GruntAttack.ChargedShot: state = "모아 쏘기\n맞춰 막아라"; break;
                            case GruntAttack.AimHeli: state = "헬기 조준\n오른쪽 막아라"; break;
                            case GruntAttack.CallSwarm: state = "드론 떼\n온다"; break;
                            case GruntAttack.BigSlam: state = "큰 일격\n맞춰 막아라"; break;
                            case GruntAttack.Thrust: state = "돌진\n옆으로 비켜라"; break;
                            case GruntAttack.Rush: state = st.gruntRed ? "모아 돌진\n옆으로 걸어라" : "모아 돌진\n맞춰 쳐내라"; break;
                            case GruntAttack.Quake: state = "땅 울림\n방패로 버텨라"; break;
                            case GruntAttack.Throw: state = "던진다\n벗어나거나 쳐라"; break;
                            // 쪽은 보스가 정한 막는 쪽(줄 파일의 일격은 동작에 맞춘 쪽, GruntDuel.Side).
                            default: state = st.gruntSide == Pilot.PilotSide.Left ? "왼쪽\n막아라" : "오른쪽\n막아라"; break;
                        }
                        stateColor = danger; break;
                    case GruntStep.Stagger: case GruntStep.Frozen: state = "빈틈\n쳐라"; stateColor = strike; break;
                    case GruntStep.Guard: state = "가드\n포격 요청"; stateColor = warn; break;
                    case GruntStep.Approach: state = "접근 중"; break;
                    default: state = "대치"; break;
                }
            if (present)
            {
                float maxHp = Mathf.Max(1f, s.grunts[st.gruntIndex].spec.hp);
                enemyTitle.text = SkirmishSettings.IsBoss(s, st.gruntIndex) ? "보스" : $"상대 {st.gruntIndex + 1} / {s.grunts.Length}";
                enemyRing.fillAmount = alive ? Mathf.Clamp01(st.gruntHp / maxHp) : 0f;
                enemyNumber.text = alive ? Mathf.CeilToInt(st.gruntHp).ToString() : "격파";
            }
            else
            {
                enemyTitle.text = s.grunts != null && st.gruntsDown >= s.grunts.Length && s.grunts.Length > 0 ? "상대 없음" : "탐색 중";
                enemyRing.fillAmount = 0f;
                enemyNumber.text = "";
            }
            enemyRing.color = enemyNumber.color = enemyState.color = stateColor;
            enemyState.text = state;
            partnerLine.text = $"공중포대  미사일 {st.missiles}";

            // 표적 테두리.
            bool showTarget = alive && head != null;
            if (target.gameObject.activeSelf != showTarget) target.gameObject.SetActive(showTarget);
            if (showTarget)
            {
                // 키 전체가 아니라 머리와 가슴 둘레만 두른다(가까이 붙으면 키 전체는 화면 밖으로 나간다).
                var center = SkirmishSession.GruntCenter(st, s) + Vector3.up * (s.gruntHeight * bracketRaise);
                var toward = head.position - center;
                // 적의 몸에 가리지 않게 조종사 쪽으로 조금 당겨 놓는다.
                target.position = center + toward.normalized * (s.gruntRadius + 2f);
                target.rotation = Quaternion.LookRotation(-toward, Vector3.up);
                target.localScale = Vector3.one * (s.gruntHeight * bracketSize / 1000f);
                foreach (var line in targetLines) line.color = stateColor;
                bool telegraph = st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike;
                // 보스전에서는 보통 베기의 쪽을 보스전 화면 표시(시야 가장자리의 붉은 호)가 맡는다. 여기서는 속임 베기만 알린다.
                telegraph &= feint ? feintKnown : !cuesOnly && (st.gruntAttack == GruntAttack.Slam || st.gruntAttack == GruntAttack.Swing || st.gruntAttack == GruntAttack.AimHeli);
                sideBar.enabled = telegraph;
                if (telegraph)
                {
                    bool fromLeft = feint ? feintLeft : st.gruntSide == Pilot.PilotSide.Left;
                    sideBar.rectTransform.anchoredPosition = new Vector2(fromLeft ? -470f : 470f, 0f);
                    sideBar.color = danger;
                }
                // 속임 베기는 보스를 보고 있는 눈앞(표적 테두리)에도 같은 것을 띄운다: 판독하는 동안은 불 셋, 끝나면 막을 쪽.
                targetText.text = feint ? (feintKnown ? (feintLeft ? "◀ 왼쪽 막아라" : "오른쪽 막아라 ▶") : "판독 " + new string('●', lamps) + new string('○', 3 - lamps))
                    : cuesOnly ? "" : st.gruntStep == GruntStep.Guard ? "가드 — 포격 요청" : st.gruntStep == GruntStep.Stagger ? "빈틈" : "";
                targetText.color = feint && !feintKnown ? warn : stateColor;
                // 딱 맞춰 막아야 하는 것(모아 쏜 포탄, 혼자 할 때의 큰 내려베기): 고리가 줄어들어 테두리에 붙을 때 방패를 든다.
                // 방패를 미리 들고 있으면 되받아치지 못하므로, 아직 멀 때는 "기다려라"고 적는다.
                float contactIn = PerfectContactIn(st, s);
                bool timing = contactIn >= 0f && contactIn <= timingLead * 2f;
                timingRing.enabled = timing;
                if (timing)
                {
                    bool nowIsIt = contactIn <= s.grunt.perfectWindow;
                    timingRing.rectTransform.localScale = Vector3.one * TimingRingScale(contactIn, timingLead);
                    timingRing.color = nowIsIt ? strike : warn;
                    targetText.text = nowIsIt ? "지금 막아라!" : st.guarding ? "방패를 내려라" : "기다려라";
                    targetText.color = nowIsIt ? strike : warn;
                }
                targetDistance.text = $"{Vector2.Distance(new Vector2(st.gruntPosition.x, st.gruntPosition.z), new Vector2(st.mech.x, st.mech.z)):0}m";
                targetDistance.color = stateColor;
            }

            // 알림.
            for (int i = 0; events != null && i < events.Count; i++)
            {
                string message = null;
                var color = main;
                switch (events[i].Kind)
                {
                    case SkirmishEventKind.GruntPerfectBlock: message = "완벽 막기"; color = strike; break;
                    case SkirmishEventKind.GruntBlocked: message = "막음"; break;
                    case SkirmishEventKind.MechHit: message = "피격"; color = danger; break;
                    case SkirmishEventKind.GuardClosed: message = "가드 굳힘"; color = warn; break;
                    case SkirmishEventKind.GuardBroken: message = "가드 파괴"; color = strike; break;
                    case SkirmishEventKind.PunchBounced: message = "튕겨남"; color = warn; break;
                    case SkirmishEventKind.GruntDown: message = "격파"; color = strike; break;
                }
                if (message == null) continue;
                alertText.text = message;
                alertText.color = color;
                alertUntil = now + alertSeconds;
            }
            float leftover = alertUntil - now;
            var fade = alertText.color;
            fade.a = Mathf.Clamp01(leftover / 0.25f) * 0.95f;
            alertText.color = fade;

            // 번짐은 본체의 색과 채워진 양을 따라간다.
            foreach (var (core, glow) in glows)
            {
                var c = core.color;
                glow.color = new Color(c.r, c.g, c.b, c.a * glowStrength);
                glow.enabled = core.enabled;
                if (core is Image from && glow is Image to && to.type == Image.Type.Filled) to.fillAmount = from.fillAmount;
            }
            if (!Application.isPlaying) Canvas.ForceUpdateCanvases();
        }
    }
}
