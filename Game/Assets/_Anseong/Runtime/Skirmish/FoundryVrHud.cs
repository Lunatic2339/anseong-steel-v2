using System;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Anseong.Skirmish
{
    /// <summary>전방 유리 너머에 맺히는 양안 안내. 위치와 각도는 기체 좌석 기준이다.</summary>
    public sealed class FoundryVrHud : IDisposable
    {
        const float Depth = 5f, Width = 1360f, TextWidth = Width - 88f;
        static readonly Quaternion Tilt = Quaternion.Euler(14.5f, 0f, 0f);
        static readonly Color Cyan = new Color(.42f, .94f, 1f);
        readonly RectTransform panel;
        readonly Text headline, instruction;
        readonly Image track, fill, rearLimit;
        readonly Font font;
        readonly SteelGlassHud instruments;
        readonly Transform cockpit;

        public FoundryVrHud(Transform parent, Transform cockpit = null, SkirmishMechArms arms = null)
        {
            this.cockpit = cockpit;
            if (cockpit) instruments = SteelGlassHud.Create(cockpit, arms);
            var canvas = new GameObject("Foundry | cockpit guidance", typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            panel = (RectTransform)canvas.transform;
            panel.sizeDelta = new Vector2(Width, 168f);
            panel.localScale = Vector3.one * .0026f;
            panel.SetParent(parent, true);
            panel.gameObject.SetActive(false);

            // 기존 조종석 계기와 같은 OS 글꼴 순서. 5m에서 제목 약 1.7도, 설명 약 1도.
            font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Arial" }, 58);
            Color accent = instruments == null ? Cyan : new Color(1f,.81f,.54f);
            Element<Image>("Glass", panel, 0f, 0f, Width, 168f, new Color(.014f, .024f, .032f, .78f));
            Element<Image>("Left", panel, -Width / 2 + 3, 0f, 6f, 94f, accent);
            Element<Image>("Right", panel, Width / 2 - 3, 0f, 6f, 94f, accent);
            var caution = new Color(1f,.73f,.34f);
            rearLimit = Element<Image>("Rear limit", panel, 0f, 140f, 938f, 86f, new Color(.085f,.036f,.007f,.94f));
            var notice = Label("Rear warning", 49, caution);
            notice.rectTransform.SetParent(rearLimit.rectTransform, false);
            notice.text = "뒤가 막혔어요   ·   옆으로 이동하세요";
            rearLimit.gameObject.SetActive(false);
            headline = Label("Action", 66, accent);
            instruction = Label("Controls", 49, Color.white);
            track = Element<Image>("Charge", panel, 0f, -75f, TextWidth, 9f, new Color(.16f, .32f, .37f));
            fill = Element<Image>("Fill", track.rectTransform, 0f, 0f, TextWidth, 9f, Cyan);
            fill.rectTransform.pivot = new Vector2(0f, .5f);
            fill.rectTransform.anchoredPosition = new Vector2(-TextWidth / 2, 0f);
        }

        static T Element<T>(string name, RectTransform parent, float x, float y, float w, float h, Color tint)
            where T : Graphic
        {
            var item = new GameObject(name, typeof(RectTransform)).AddComponent<T>();
            item.rectTransform.SetParent(parent, false);
            item.rectTransform.anchoredPosition = new Vector2(x, y);
            item.rectTransform.sizeDelta = new Vector2(w, h);
            item.raycastTarget = false;
            item.color = tint;
            return item;
        }

        Text Label(string name, int size, Color tint)
        {
            var label = Element<Text>(name, panel, 0f, 0f, TextWidth, size * 1.5f, tint);
            label.font = font;
            label.fontSize = size;
            label.alignment = TextAnchor.MiddleCenter;
            label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            return label;
        }

        static void SetLine(Text label, string value, float y)
        {
            value ??= string.Empty;
            if (label.text != value)
            {
                label.text = value;
                // 긴 문구도 줄바꿈 없이 한 줄로 유지한다.
                float width = label.preferredWidth;
                label.rectTransform.localScale = Vector3.one * (width > TextWidth ? TextWidth / width : 1f);
            }
            label.rectTransform.anchoredPosition = new Vector2(0f, y);
        }

        public void UpdateGlass(FoundryDuel duel, Vector3 chest, FinishPose hands, float boost, float dt)
        {
            instruments?.ShowDuel(duel, chest, hands, boost, dt);
        }

        public void Show(Vector3 origin, Quaternion body, string title, string detail, float progress, bool rearBlocked = false)
        {
            bool hasTitle = !string.IsNullOrEmpty(title), hasDetail = !string.IsNullOrEmpty(detail);
            bool visible = hasTitle || hasDetail || rearBlocked;
            if (rearLimit.gameObject.activeSelf != rearBlocked) rearLimit.gameObject.SetActive(rearBlocked);
            if (panel.gameObject.activeSelf != visible) panel.gameObject.SetActive(visible);
            if (!visible) return;

            if (instruments != null && cockpit)
            {
                // 두 계기 사이, 반격 표식 아래에 같은 깊이로 놓아 양안 시차를 줄인다.
                panel.localScale = Vector3.one * .00054f;
                panel.SetPositionAndRotation(cockpit.TransformPoint(0, .96f, 1.045f), cockpit.rotation);
            }
            else
            {
                var rotation = body * Tilt;
                panel.SetPositionAndRotation(origin + rotation * Vector3.forward * Depth, rotation);
            }
            SetLine(headline, title, hasDetail ? 31f : 0f);
            SetLine(instruction, detail, hasTitle ? -37f : 0f);
            bool charging = progress >= 0f;
            if (track.gameObject.activeSelf != charging) track.gameObject.SetActive(charging);
            if (charging)
            {
                fill.rectTransform.sizeDelta = new Vector2(TextWidth * Mathf.Clamp01(progress), 9f);
                fill.color = progress >= 1f ? new Color(.52f, 1f, .61f) : Cyan;
            }
        }

        public void Dispose()
        {
            instruments?.Dispose();
            if (panel) Release(panel.gameObject);
            if (font) Release(font);
        }

        static void Release(Object item)
        {
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }
    }
}
