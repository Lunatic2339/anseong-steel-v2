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
        readonly Image track, fill;
        readonly Font font;

        public FoundryVrHud(Transform parent)
        {
            var canvas = new GameObject("Foundry | cockpit guidance", typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            panel = (RectTransform)canvas.transform;
            panel.sizeDelta = new Vector2(Width, 168f);
            panel.localScale = Vector3.one * .0026f;
            panel.SetParent(parent, true);
            panel.gameObject.SetActive(false);

            // 기존 조종석 계기와 같은 OS 글꼴 순서. 5m에서 제목 약 1.7도, 설명 약 1도.
            font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Arial" }, 58);
            Element<Image>("Glass", panel, 0f, 0f, Width, 168f, new Color(.015f, .065f, .085f, .86f));
            Element<Image>("Left", panel, -Width / 2 + 3, 0f, 6f, 94f, Cyan);
            Element<Image>("Right", panel, Width / 2 - 3, 0f, 6f, 94f, Cyan);
            headline = Label("Action", 58, Cyan);
            instruction = Label("Controls", 34, Color.white);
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

        public void Show(Vector3 origin, Quaternion body, string title, string detail, float progress)
        {
            bool hasTitle = !string.IsNullOrEmpty(title), hasDetail = !string.IsNullOrEmpty(detail);
            bool visible = hasTitle || hasDetail;
            if (panel.gameObject.activeSelf != visible) panel.gameObject.SetActive(visible);
            if (!visible) return;

            var rotation = body * Tilt;
            panel.SetPositionAndRotation(origin + rotation * Vector3.forward * Depth, rotation);
            SetLine(headline, title, hasDetail ? 27f : 0f);
            SetLine(instruction, detail, hasTitle ? -36f : 0f);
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
