using System.Collections.Generic;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 검 모델의 꼭짓점에서 손잡이 가운데, 날 끝 쪽, 날 쪽을 찾는다.
    /// 장면을 만드는 메뉴(검을 손에 붙일 때)와 <see cref="SkirmishMechArms"/>(게임이 시작될 때 검을 고쳐 쥘 때)가 같은 규칙을 쓴다.
    /// </summary>
    public static class SwordShape
    {
        const int Slices = 40;

        /// <summary>
        /// 판정 상자용: 칼날(코등이가 끝난 곳 ~ 칼끝)과 자루(자루 끝 ~ 코등이 끝)의 범위(points 좌표의 축 정렬 상자).
        /// 코등이 끝: 코등이(손잡이 쪽 5~45% 안에서 가장 크게 튀어나온 조각)를 지나 굵기가 칼날 굵기의 1.3배 안으로 돌아온 곳.
        /// </summary>
        public static bool Boxes(Vector3[] points, out Bounds blade, out Bounds hilt) => Boxes(points, out blade, out hilt, null, null);

        /// <summary>위와 같고, 칼날과 자루에 든 점을 따로 모아 준다(판정의 겉모양을 만들 때).</summary>
        public static bool Boxes(Vector3[] points, out Bounds blade, out Bounds hilt, List<Vector3> bladePoints, List<Vector3> hiltPoints)
        {
            blade = hilt = default;
            if (points == null || points.Length < 8) return false;
            var min = points[0]; var max = points[0];
            foreach (var p in points) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            var size = max - min;
            int longAxis = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            int a = (longAxis + 1) % 3, b = (longAxis + 2) % 3;
            if (size[longAxis] <= 0f) return false;
            var ext = new float[Slices]; var lo = new Vector2[Slices]; var hi = new Vector2[Slices]; var any = new bool[Slices];
            foreach (var p in points)
            {
                int k = Mathf.Clamp((int)((p[longAxis] - min[longAxis]) / size[longAxis] * Slices), 0, Slices - 1);
                var v = new Vector2(p[a], p[b]);
                if (!any[k]) { lo[k] = hi[k] = v; any[k] = true; } else { lo[k] = Vector2.Min(lo[k], v); hi[k] = Vector2.Max(hi[k], v); }
            }
            for (int k = 0; k < Slices; k++) if (any[k]) { var e = hi[k] - lo[k]; ext[k] = Mathf.Max(e.x, e.y); }
            float T(int k, bool fromMin) { float t = (k + 0.5f) / Slices; return fromMin ? t : 1f - t; }
            float GuardOf(bool fromMin) { float best = 0f; for (int k = 0; k < Slices; k++) { float t = T(k, fromMin); if (t >= 0.05f && t <= 0.45f) best = Mathf.Max(best, ext[k]); } return best; }
            bool gripAtMin = GuardOf(true) >= GuardOf(false);
            // 손잡이 쪽부터 센 조각 번호.
            int FromHilt(int i) => gripAtMin ? i : Slices - 1 - i;
            var bladeExt = new List<float>();
            for (int i = 0; i < Slices; i++) { float t = (i + 0.5f) / Slices; if (t >= 0.4f && t <= 0.9f && any[FromHilt(i)]) bladeExt.Add(ext[FromHilt(i)]); }
            if (bladeExt.Count == 0) return false;
            bladeExt.Sort();
            float bladeWide = bladeExt[bladeExt.Count / 2];
            int guard = 2; float guardExt = 0f;
            for (int i = 2; i < Slices * 45 / 100; i++) if (ext[FromHilt(i)] > guardExt) { guardExt = ext[FromHilt(i)]; guard = i; }
            int guardEnd = guard + 1;
            while (guardEnd < Slices - 1 && ext[FromHilt(guardEnd)] > bladeWide * 1.3f) guardEnd++;
            float cut = (float)guardEnd / Slices;   // 손잡이 끝에서 이만큼까지가 자루
            bool any0 = false, any1 = false;
            foreach (var p in points)
            {
                float t = (p[longAxis] - min[longAxis]) / size[longAxis];
                if (!gripAtMin) t = 1f - t;
                if (t >= cut) { if (!any0) { blade = new Bounds(p, Vector3.zero); any0 = true; } else blade.Encapsulate(p); bladePoints?.Add(p); }
                else { if (!any1) { hilt = new Bounds(p, Vector3.zero); any1 = true; } else hilt.Encapsulate(p); hiltPoints?.Add(p); }
            }
            return any0 && any1;
        }

        /// <summary>
        /// points(검 기준 좌표)에서 손잡이 가운데(hilt, 자루 끝에서 전체 길이의 gripShare만큼), 날 끝 쪽(tip), 날 쪽(edge)을 찾는다. length는 전체 길이.
        /// <para>손잡이 끝: 양 끝에서 5~45% 안에 가장 크게 튀어나온 부분(코등이)이 있는 쪽이다.
        /// 예전에는 "끝 10%의 폭이 좁은 쪽"으로 골랐는데, 로봇 검(Meshy)은 코등이가 날의 두께 방향으로 튀어나와 폭을 재는 축이 엇갈리고
        /// 날이 손잡이보다 좁게 재어져 칼끝 쪽을 손잡이로 알았다(2026-12-06, 로봇이 칼끝을 쥐고 있었다).</para>
        /// <para>날의 폭과 두께: 칼날 부분(손잡이에서 40~90%)만 보고 고른다(전체로 재면 코등이가 폭을 차지한다).</para>
        /// <para>날 쪽: 칼날 부분에서 폭의 양 끝 1/4 가운데 두께가 얇은 쪽. 두께가 같으면 칼끝이 치우친 쪽. 그래도 가려지지 않으면(날이 앞뒤로 같은 검) 폭 축의 +쪽.</para>
        /// </summary>
        public static bool Measure(Vector3[] points, float gripShare, out Vector3 hilt, out Vector3 tip, out Vector3 edge, out float length)
        {
            hilt = tip = edge = default; length = 0f;
            if (points == null || points.Length < 8) return false;
            var min = points[0]; var max = points[0];
            foreach (var p in points) { min = Vector3.Min(min, p); max = Vector3.Max(max, p); }
            var size = max - min;
            int longAxis = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            int a = (longAxis + 1) % 3, b = (longAxis + 2) % 3;
            if (size[longAxis] <= 0f) return false;
            length = size[longAxis];

            int SliceOf(Vector3 p) => Mathf.Clamp((int)((p[longAxis] - min[longAxis]) / size[longAxis] * Slices), 0, Slices - 1);
            var lo = new Vector2[Slices]; var hi = new Vector2[Slices]; var any = new bool[Slices];
            foreach (var p in points)
            {
                int k = SliceOf(p);
                var v = new Vector2(p[a], p[b]);
                if (!any[k]) { lo[k] = hi[k] = v; any[k] = true; }
                else { lo[k] = Vector2.Min(lo[k], v); hi[k] = Vector2.Max(hi[k], v); }
            }
            float T(int k, bool fromMin) { float t = (k + 0.5f) / Slices; return fromMin ? t : 1f - t; }
            float Guard(bool fromMin)
            {
                float best = 0f;
                for (int k = 0; k < Slices; k++)
                {
                    float t = T(k, fromMin);
                    if (!any[k] || t < 0.05f || t > 0.45f) continue;
                    var e = hi[k] - lo[k];
                    best = Mathf.Max(best, Mathf.Max(e.x, e.y));
                }
                return best;
            }
            bool gripAtMin = Guard(true) >= Guard(false);

            // 칼날 부분의 폭과 두께(조각마다 잰 값의 가운데 값).
            var bladeA = new List<float>(); var bladeB = new List<float>();
            for (int k = 0; k < Slices; k++)
            {
                float t = T(k, gripAtMin);
                if (!any[k] || t < 0.4f || t > 0.9f) continue;
                bladeA.Add(hi[k].x - lo[k].x); bladeB.Add(hi[k].y - lo[k].y);
            }
            if (bladeA.Count == 0) return false;
            bladeA.Sort(); bladeB.Sort();
            bool aWide = bladeA[bladeA.Count / 2] >= bladeB[bladeB.Count / 2];
            int wideAxis = aWide ? a : b, thinAxis = aWide ? b : a;

            float wLo = float.MaxValue, wHi = float.MinValue;
            foreach (var p in points)
            {
                float t = (p[longAxis] - min[longAxis]) / size[longAxis];
                if (!gripAtMin) t = 1f - t;
                if (t < 0.4f || t > 0.9f) continue;
                wLo = Mathf.Min(wLo, p[wideAxis]); wHi = Mathf.Max(wHi, p[wideAxis]);
            }
            float width = wHi - wLo;
            float Thick(bool upper)
            {
                float tLo = float.MaxValue, tHi = float.MinValue;
                foreach (var p in points)
                {
                    float t = (p[longAxis] - min[longAxis]) / size[longAxis];
                    if (!gripAtMin) t = 1f - t;
                    if (t < 0.4f || t > 0.9f) continue;
                    float w = width > 0f ? (p[wideAxis] - wLo) / width : 0.5f;
                    if (upper ? w < 0.75f : w > 0.25f) continue;
                    tLo = Mathf.Min(tLo, p[thinAxis]); tHi = Mathf.Max(tHi, p[thinAxis]);
                }
                return tHi > tLo ? tHi - tLo : 0f;
            }
            float thickUp = Thick(true), thickDown = Thick(false);
            float edgeSign;
            if (Mathf.Abs(thickUp - thickDown) > 0.15f * Mathf.Max(thickUp, thickDown)) edgeSign = thickUp < thickDown ? 1f : -1f;
            else
            {
                float tipEnd = gripAtMin ? max[longAxis] : min[longAxis], sum = 0f; int count = 0;
                foreach (var p in points)
                    if (Mathf.Abs(p[longAxis] - tipEnd) < size[longAxis] * 0.02f) { sum += p[wideAxis]; count++; }
                float lean = count > 0 ? sum / count - (wLo + wHi) * 0.5f : 0f;
                edgeSign = Mathf.Abs(lean) > 0.03f * width ? Mathf.Sign(lean) : 1f;
            }

            tip = Vector3.zero; tip[longAxis] = gripAtMin ? 1f : -1f;
            edge = Vector3.zero; edge[wideAxis] = edgeSign;

            // 손잡이 가운데: 자루 끝에서 gripShare, 폭과 두께는 그 둘레 꼭짓점의 가운데.
            float share = gripAtMin ? gripShare : 1f - gripShare;
            hilt = (min + max) * 0.5f;
            hilt[longAxis] = min[longAxis] + size[longAxis] * share;
            var gLo = new Vector2(float.MaxValue, float.MaxValue); var gHi = new Vector2(float.MinValue, float.MinValue);
            foreach (var p in points)
            {
                float t = (p[longAxis] - min[longAxis]) / size[longAxis];
                if (t < share - 0.03f || t > share + 0.03f) continue;
                var v = new Vector2(p[a], p[b]);
                gLo = Vector2.Min(gLo, v); gHi = Vector2.Max(gHi, v);
            }
            if (gHi.x > gLo.x) { hilt[a] = (gLo.x + gHi.x) * 0.5f; hilt[b] = (gLo.y + gHi.y) * 0.5f; }
            return true;
        }
    }
}
