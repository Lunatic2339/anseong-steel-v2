using System;
using System.Collections.Generic;
using UnityEngine;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 몸의 판정 상자(2026-12-06). 보스와 로봇이 허공에서 동작만 틀고 결과는 타이머가 정하던 것을, 실제 모양대로 닿았는지 재서 쓰려고 만든다.
    /// <para>몸: 피부(렌더러의 꼭짓점)를 그 꼭짓점을 가장 크게 움직이는 큰 뼈(골반, 허리, 가슴, 머리, 위팔, 아래팔, 손, 허벅지, 정강이, 발)에 나눠 담고,
    /// 뼈마다 그 점들의 주축을 따라 상자를 맞춘다(삐죽 나온 점 0.5%씩은 버린다). 기계 부품이 각져 있어 캡슐보다 상자가 잘 맞는다.</para>
    /// <para>검: 칼날(코등이 끝 ~ 칼끝)과 자루(자루 끝 ~ 코등이) 두 상자. 방패: 렌더러 범위 상자.</para>
    /// <para>상자는 유니티 BoxCollider(트리거, 물리로 밀지 않음)다. 나중에 물리로 반응하는 몸을 들일 때 그대로 쓸 수 있게 했다.
    /// 게임이 시작될 때 한 번 재므로 이미 만든 장면에도 붙는다(모델의 Read/Write가 켜져 있어야 한다).</para>
    /// <para>겉모양(2026-12-09): 상자마다 그 꼭짓점을 감싸는 볼록 껍질(MeshCollider, 볼록)을 하나씩 더 붙인다. 상자는 가장 넓은 곳에 맞춰 칼끝·모서리·관절에서
    /// 모델보다 크다(선우: "너무 멀리서 닿는다"). 닿았는지는 상자로 먼저 걸러 내고 겉모양끼리 실제로 겹쳤을 때만 닿은 것으로 친다(<see cref="HitQuery"/>).</para>
    /// </summary>
    public class HitBody : MonoBehaviour
    {
        public enum Kind : byte { Body, Blade, Shield }

        public sealed class Part
        {
            public string name;
            public Kind kind;
            /// <summary>상자가 붙은 뼈(또는 검·방패).</summary>
            public Transform bone;
            public BoxCollider box;
            /// <summary>검: 쥔 자리(빠르게 도는 날의 사이 자세를 이 자리를 축으로 돌려 잰다). 검이 아니면 bone.</summary>
            public Transform anchor;
            internal Renderer debug;
            /// <summary>검·방패: 이 렌더러가 안 보이면(부러짐, 숨김) 상자도 끈다. 피부 렌더러면 범위도 따라간다(펴고 접는 방패).</summary>
            internal Renderer source;
            internal bool followBounds;
            /// <summary>겉모양: 꼭짓점의 볼록 껍질(뼈마다 하나. 접히는 방패는 여럿). 비었으면 상자로 판정한다.</summary>
            public readonly List<MeshCollider> hulls = new List<MeshCollider>();
        }

        const int IgnoreRaycastLayer = 2;

        /// <summary>찍는 도구가 켜면 새로 만드는 상자를 처음부터 보이게 한다.</summary>
        public static bool ShowNew;
        readonly List<Part> parts = new List<Part>();
        readonly Dictionary<Collider, Part> byCollider = new Dictionary<Collider, Part>();
        bool showBoxes;

        public IReadOnlyList<Part> Parts => parts;
        /// <summary>겉모양의 수(확인용).</summary>
        public int HullCount { get { int n = 0; foreach (var p in parts) n += p.hulls.Count; return n; } }
        public bool TryGet(Collider collider, out Part part) => byCollider.TryGetValue(collider, out part);

        public static HitBody On(GameObject root)
        {
            var body = root.GetComponent<HitBody>();
            return body != null ? body : root.AddComponent<HitBody>();
        }

        /// <summary>판정 상자를 반투명하게 그린다(찍어서 모양에 맞는지 볼 때).</summary>
        public bool ShowBoxes
        {
            get => showBoxes;
            set
            {
                showBoxes = value;
                foreach (var p in parts) if (p.debug != null) p.debug.gameObject.SetActive(value && p.box.enabled);
            }
        }

        /// <summary>상자 하나를 켜고 끈다(보스가 떨쳐 낸 포처럼 몸에서 떨어진 것).</summary>
        public void SetActive(Part part, bool on)
        {
            if (part == null || part.box == null || part.box.enabled == on) return;
            Toggle(part, on);
        }

        /// <summary>상자와 겉모양을 함께 켜고 끈다.</summary>
        void Toggle(Part p, bool on)
        {
            p.box.enabled = on;
            foreach (var h in p.hulls) if (h != null) h.enabled = on;
            if (p.debug != null) p.debug.gameObject.SetActive(showBoxes && on);
        }

        /// <summary>그 종류(방패 등)의 상자를 모두 켜고 끈다(렌더러가 안 보이면 켜도 꺼 둔다). Sync 뒤에 부른다.</summary>
        public void SetKind(Kind kind, bool on)
        {
            foreach (var p in parts)
            {
                if (p.kind != kind) continue;
                bool want = on && (p.source == null || (p.source.enabled && p.source.gameObject.activeInHierarchy));
                if (p.box.enabled != want) Toggle(p, want);
            }
        }

        /// <summary>틱마다 부른다: 검·방패 상자를 그 렌더러가 보일 때만 켜고, 펴고 접는 방패는 범위를 따라간다.</summary>
        public void Sync()
        {
            foreach (var p in parts)
            {
                if (p.source == null) continue;
                bool on = p.source.enabled && p.source.gameObject.activeInHierarchy;
                if (p.box.enabled != on) Toggle(p, on);
                if (on && p.followBounds && p.source is SkinnedMeshRenderer skin)
                {
                    var b = skin.localBounds;
                    p.box.transform.localPosition = b.center;
                    var size = new Vector3(Mathf.Max(b.size.x, 1e-3f), Mathf.Max(b.size.y, 1e-3f), Mathf.Max(b.size.z, 1e-3f));
                    if (p.box.size != size) { p.box.size = size; if (p.debug != null) p.debug.transform.localScale = size; }
                }
            }
        }

        // ── 몸 ──

        static readonly HumanBodyBones[] HumanKeys =
        {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head,
            HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
        };

        /// <summary>사람 뼈 이름표가 없는 모델(Mixamo 이름)의 큰 뼈: 이름이 ":"+이것으로 끝난다.</summary>
        static readonly string[] NamedKeys =
        {
            "Hips", "Spine", "Spine1", "Spine2", "Neck", "Head",
            "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand", "RightShoulder", "RightArm", "RightForeArm", "RightHand",
            "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot",
        };

        /// <summary>
        /// 몸의 상자들을 피부에서 잰다. skip 아래의 렌더러는 몸에 넣지 않는다(검, 방패처럼 따로 상자를 받는 것).
        /// attachments 아래의 렌더러는 그 뿌리마다 상자 하나를 따로 받는다(보스의 포처럼 팔에 붙은 큰 물건). 만든 상자 수.
        /// </summary>
        public int BuildBody(Animator animator, IList<Transform> skip, IList<Transform> attachments)
        {
            var keys = new HashSet<Transform>();
            if (animator != null && animator.isHuman)
            {
                foreach (var b in HumanKeys) { var t = animator.GetBoneTransform(b); if (t != null) keys.Add(t); }
            }
            else
            {
                foreach (var t in GetComponentsInChildren<Transform>(true))
                {
                    int colon = t.name.LastIndexOf(':');
                    string tail = colon >= 0 ? t.name.Substring(colon + 1) : t.name;
                    if (Array.IndexOf(NamedKeys, tail) >= 0 && colon >= 0) keys.Add(t);
                }
            }
            if (attachments != null) foreach (var a in attachments) if (a != null) keys.Add(a);
            if (keys.Count == 0) return 0;

            bool Under(Transform t, IList<Transform> roots)
            {
                if (roots == null) return false;
                for (var c = t; c != null; c = c.parent) for (int i = 0; i < roots.Count; i++) if (roots[i] == c) return true;
                return false;
            }
            Transform KeyOf(Transform t)
            {
                for (var c = t; c != null && c != transform.parent; c = c.parent) if (keys.Contains(c)) return c;
                return null;
            }

            var points = new Dictionary<Transform, List<Vector3>>();
            void Add(Transform key, Vector3 local)
            {
                if (!points.TryGetValue(key, out var list)) points[key] = list = new List<Vector3>();
                list.Add(local);
            }
            // 겉모양은 큰 뼈가 아니라 꼭짓점을 실제로 움직이는 뼈마다 그 뼈 좌표로 모은다. 큰 뼈로 모으면 손가락처럼 큰 뼈 안에서 움직이는 것이
            // 판정을 만들 때의 자세로 굳는다(12-09: 로봇이 방패를 쥐며 손가락을 접자 손의 겉모양이 손 모델과 0.2m쯤 어긋났다).
            var shapes = new Dictionary<Transform, KeyValuePair<Transform, List<Vector3>>>();
            void AddShape(Transform space, Transform key, Vector3 local)
            {
                if (!shapes.TryGetValue(space, out var entry)) shapes[space] = entry = new KeyValuePair<Transform, List<Vector3>>(key, new List<Vector3>());
                entry.Value.Add(local);
            }
            int unreadable = 0, loose = 0;
            foreach (var r in GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r.name.StartsWith("[hit]") || Under(r.transform, skip)) continue;
                if (r is SkinnedMeshRenderer skin)
                {
                    var mesh = skin.sharedMesh;
                    if (skin.TryGetComponent<HitMeshSource>(out var source)) mesh = source.ForBody(mesh);
                    if (mesh == null) continue;
                    if (!mesh.isReadable) { unreadable++; continue; }
                    var bones = skin.bones;
                    var verts = mesh.vertices;
                    var weights = mesh.boneWeights;
                    var binds = mesh.bindposes;
                    if (bones == null || bones.Length == 0 || weights.Length != verts.Length)
                    {
                        var key = KeyOf(skin.rootBone != null ? skin.rootBone : skin.transform);
                        if (key == null) continue;
                        var m = key.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                        foreach (var v in verts) { Add(key, m.MultiplyPoint3x4(v)); AddShape(skin.transform, key, v); }
                        continue;
                    }
                    // 뼈마다: 바인드 자세의 뼈 좌표 → 지금 그 뼈 → 큰 뼈 좌표.
                    var toKey = new Matrix4x4[bones.Length];
                    var keyOf = new Transform[bones.Length];
                    for (int b = 0; b < bones.Length; b++)
                    {
                        if (bones[b] == null || b >= binds.Length) continue;
                        // 큰 뼈 아래에 있지 않은 뼈(머리 뒤 고리 같은 장식이 따로 단 뼈)는 그 뼈를 큰 뼈로 삼는다. 예전에는 버려서 그 부분에 판정이 없었다(12-09).
                        keyOf[b] = Under(bones[b], skip) ? null : KeyOf(bones[b]) ?? bones[b];
                        if (keyOf[b] == bones[b] && !keys.Contains(bones[b])) loose++;
                        if (keyOf[b] != null) toKey[b] = keyOf[b].worldToLocalMatrix * bones[b].localToWorldMatrix * binds[b];
                    }
                    for (int i = 0; i < verts.Length; i++)
                    {
                        int b = weights[i].boneIndex0;
                        if (b < 0 || b >= bones.Length || keyOf[b] == null) continue;
                        Add(keyOf[b], toKey[b].MultiplyPoint3x4(verts[i]));
                        AddShape(bones[b], keyOf[b], binds[b].MultiplyPoint3x4(verts[i]));
                    }
                }
                else if (r is MeshRenderer)
                {
                    var filter = r.GetComponent<MeshFilter>();
                    var mesh = filter != null ? filter.sharedMesh : null;
                    if (mesh == null) continue;
                    if (!mesh.isReadable) { unreadable++; continue; }
                    var key = KeyOf(r.transform);
                    if (key == null) continue;
                    var m = key.worldToLocalMatrix * r.transform.localToWorldMatrix;
                    foreach (var v in mesh.vertices) { Add(key, m.MultiplyPoint3x4(v)); AddShape(r.transform, key, v); }
                }
            }
            if (unreadable > 0) Debug.LogWarning($"[HitBody] {name}: 꼭짓점을 읽을 수 없는 메시 {unreadable}개를 건너뛰었습니다(모델 가져오기의 Read/Write).");
            if (loose > 0) Debug.Log($"[HitBody] {name}: 큰 뼈 아래에 있지 않은 뼈 {loose}개는 그 뼈로 따로 판정을 만든다.");

            int made = 0;
            var partOf = new Dictionary<Transform, Part>();
            foreach (var pair in points)
            {
                if (pair.Value.Count < 30 || !Fit(pair.Value, out var center, out var rotation, out var size)) continue;
                partOf[pair.Key] = AddBox(pair.Key, pair.Key.name, Kind.Body, center, rotation, size, pair.Key);
                made++;
            }
            foreach (var pair in shapes)
                if (partOf.TryGetValue(pair.Value.Key, out var part)) AddHull(part, pair.Key, pair.Value.Value);
            return made;
        }

        // ── 검, 방패 ──

        /// <summary>검(렌더러의 메시에서 칼날과 자루를 가린다). anchor: 검을 쥔 자리(검 뿌리). 만든 칼날 상자(없으면 null).</summary>
        public Part AddBlade(Renderer sword, string label, Transform anchor)
        {
            var filter = sword != null ? sword.GetComponent<MeshFilter>() : null;
            var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null) return null;
            if (!mesh.isReadable) { Debug.LogWarning($"[HitBody] {label}: 검 메시를 읽을 수 없어 상자를 못 만듭니다."); return null; }
            var bladePoints = new List<Vector3>(); var hiltPoints = new List<Vector3>();
            if (!SwordShape.Boxes(mesh.vertices, out var blade, out var hilt, bladePoints, hiltPoints)) return null;
            var a = anchor != null ? anchor : sword.transform;
            var part = AddBox(sword.transform, label + " 날", Kind.Blade, blade.center, Quaternion.identity, blade.size, a, bladePoints);
            part.source = sword;
            AddBox(sword.transform, label + " 자루", Kind.Blade, hilt.center, Quaternion.identity, hilt.size, a, hiltPoints).source = sword;
            return part;
        }

        /// <summary>렌더러의 범위대로 상자 하나(방패 같은 판).</summary>
        public Part AddBounds(Renderer renderer, string label, Kind kind)
        {
            if (renderer == null) return null;
            Transform space; Bounds b;
            if (renderer is SkinnedMeshRenderer skin) { space = skin.rootBone != null ? skin.rootBone : skin.transform; b = skin.localBounds; }
            else
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) return null;
                space = renderer.transform; b = filter.sharedMesh.bounds;
            }
            var part = AddBox(space, label, kind, b.center, Quaternion.identity, b.size, space);
            part.source = renderer;
            part.followBounds = renderer is SkinnedMeshRenderer;
            // 겉모양: 피부 렌더러는 꼭짓점을 가장 크게 움직이는 뼈마다 그 뼈 좌표로 모아 껍질 하나씩, 아니면 메시 하나로.
            // 블렌드 셰이프로 펴고 접는 방패는 처음 모양이 접힌 것이라 여기서 만들지 않는다: 다 펴졌을 때 BakeShape로 만든다(그 전에는 상자로).
            if (NeedsShape(part)) { }
            else if (renderer is SkinnedMeshRenderer s2 && s2.sharedMesh != null && s2.sharedMesh.isReadable && s2.bones != null && s2.bones.Length > 0
                && s2.sharedMesh.boneWeights.Length == s2.sharedMesh.vertexCount)
            {
                var mesh = s2.sharedMesh; var verts = mesh.vertices; var weights = mesh.boneWeights; var binds = mesh.bindposes; var bones = s2.bones;
                var byBone = new Dictionary<int, List<Vector3>>();
                for (int i = 0; i < verts.Length; i++)
                {
                    int bi = weights[i].boneIndex0;
                    if (bi < 0 || bi >= bones.Length || bones[bi] == null || bi >= binds.Length) continue;
                    if (!byBone.TryGetValue(bi, out var list)) byBone[bi] = list = new List<Vector3>();
                    list.Add(binds[bi].MultiplyPoint3x4(verts[i]));
                }
                foreach (var pair in byBone) AddHull(part, bones[pair.Key], pair.Value);
            }
            else if (!(renderer is SkinnedMeshRenderer))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter.sharedMesh.isReadable) AddHull(part, renderer.transform, filter.sharedMesh.vertices);
            }
            return part;
        }

        /// <summary>
        /// 겉모양 하나: points(space 좌표)의 볼록 껍질. 트리거라 물리로 밀지 않고, 판정할 때만 잰다.
        /// 유니티의 볼록 껍질은 면이 255개까지라 아주 잘게 굽은 모양은 조금 뭉툭해지지만 상자보다 훨씬 모델에 붙는다.
        /// </summary>
        /// <summary>블렌드 셰이프로 모양이 바뀌는 피부 렌더러(펴고 접는 방패)라서 겉모양을 펴진 뒤에 만들어야 하나.</summary>
        public static bool NeedsShape(Part part) => part != null && part.source is SkinnedMeshRenderer skin && skin.sharedMesh != null && skin.sharedMesh.blendShapeCount > 0;

        /// <summary>
        /// 그 부분의 겉모양을 피부 렌더러의 지금 모양(블렌드 셰이프까지)으로 새로 만든다. 꼭짓점을 가장 크게 움직이는 뼈마다 하나씩, 그 뼈를 따라간다.
        /// 방패가 처음 다 펴졌을 때 한 번 부른다.
        /// </summary>
        public void BakeShape(Part part)
        {
            if (part == null || !(part.source is SkinnedMeshRenderer skin) || skin.sharedMesh == null || !skin.sharedMesh.isReadable) return;
            foreach (var h in part.hulls)
            {
                if (h == null) continue;
                byCollider.Remove(h);
                var old = h.sharedMesh;
                Kill(h.gameObject);
                if (old != null) Kill(old);
            }
            part.hulls.Clear();
            var baked = new Mesh();
            skin.BakeMesh(baked, true);
            var toWorld = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
            var verts = baked.vertices;
            var weights = skin.sharedMesh.boneWeights;
            var bones = skin.bones;
            bool weighted = bones != null && bones.Length > 0 && weights.Length == verts.Length;
            var fallback = skin.rootBone != null ? skin.rootBone : skin.transform;
            var byBone = new Dictionary<Transform, List<Vector3>>();
            for (int i = 0; i < verts.Length; i++)
            {
                var bone = weighted && weights[i].boneIndex0 >= 0 && weights[i].boneIndex0 < bones.Length && bones[weights[i].boneIndex0] != null
                    ? bones[weights[i].boneIndex0] : fallback;
                if (!byBone.TryGetValue(bone, out var list)) byBone[bone] = list = new List<Vector3>();
                list.Add(bone.InverseTransformPoint(toWorld.MultiplyPoint3x4(verts[i])));
            }
            foreach (var pair in byBone) AddHull(part, pair.Key, pair.Value);
            Kill(baked);
        }

        static void Kill(UnityEngine.Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        /// <summary>지금까지 겉모양을 만드는 데 든 시간(ms, 확인용). 게임이 시작될 때 한 번 만든다.</summary>
        public static double HullMs;

        /// <summary>조각으로 나누는 깊이(2의 이만큼 제곱 조각까지)와, 이보다 점이 많은 조각만 나눈다.</summary>
        const int SplitDepth = 4, SplitAbove = 300;

        /// <summary>
        /// 겉모양: points(space 좌표)를 조각으로 나눠 조각마다 볼록 껍질 하나. 점이 많은 조각은 가장 긴 쪽의 가운데에서 둘로 나눈다(경계 근처의 점은 양쪽에 넣어 틈이 없게).
        /// 유니티의 볼록 껍질은 꼭짓점 255개까지라, 큰 부분을 한 껍질로 감싸면 줄여 만들면서 모델보다 작아졌다(12-09: 대검이 로봇 몸을 지나가는데 겉모양은 안 닿았다).
        /// 조각으로 나누면 오목한 곳(팔과 몸 사이, 손가락 사이)도 덜 메운다.
        /// </summary>
        void AddHull(Part part, Transform space, IList<Vector3> points)
        {
            if (space == null || points == null || points.Count < 4) return;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var stack = new Stack<KeyValuePair<List<Vector3>, int>>();
            stack.Push(new KeyValuePair<List<Vector3>, int>(new List<Vector3>(points), 0));
            while (stack.Count > 0)
            {
                var top = stack.Pop();
                var pts = top.Key;
                if (top.Value < SplitDepth && pts.Count > SplitAbove)
                {
                    var b = new Bounds(pts[0], Vector3.zero);
                    foreach (var q in pts) b.Encapsulate(q);
                    int axis = b.size.x >= b.size.y && b.size.x >= b.size.z ? 0 : b.size.y >= b.size.z ? 1 : 2;
                    float mid = b.center[axis], overlap = b.size[axis] * 0.03f;
                    var lo = new List<Vector3>(); var hi = new List<Vector3>();
                    foreach (var q in pts) { if (q[axis] <= mid + overlap) lo.Add(q); if (q[axis] >= mid - overlap) hi.Add(q); }
                    if (lo.Count >= 4 && hi.Count >= 4 && lo.Count < pts.Count && hi.Count < pts.Count)
                    {
                        stack.Push(new KeyValuePair<List<Vector3>, int>(lo, top.Value + 1));
                        stack.Push(new KeyValuePair<List<Vector3>, int>(hi, top.Value + 1));
                        continue;
                    }
                }
                AddOneHull(part, space, pts);
            }
            HullMs += watch.Elapsed.TotalMilliseconds;
        }

        void AddOneHull(Part part, Transform space, List<Vector3> v)
        {
            var mesh = new Mesh { name = "[hit] hull " + part.name };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v);
            // 볼록 껍질은 점만 쓴다. 메시에 면이 있어야 해서 점을 셋씩 묶어 둔다.
            var tris = new int[v.Count / 3 * 3];
            for (int i = 0; i < tris.Length; i++) tris[i] = i;
            mesh.SetTriangles(tris, 0);
            var go = new GameObject("[hit] hull " + part.name);
            go.layer = IgnoreRaycastLayer;
            go.transform.SetParent(space, false);
            var collider = go.AddComponent<MeshCollider>();
            collider.convex = true;
            collider.isTrigger = true;
            collider.sharedMesh = mesh;
            collider.enabled = part.box.enabled;
            part.hulls.Add(collider);
            byCollider[collider] = part;
        }

        Part AddBox(Transform bone, string label, Kind kind, Vector3 center, Quaternion rotation, Vector3 size, Transform anchor, IList<Vector3> points = null)
        {
            var go = new GameObject("[hit] " + label);
            // 광선(헤드셋의 가리키기, 카메라 등)에 걸리지 않게: 로봇의 상자는 조종석 카메라와 두 손을 감싼다. 판정은 층을 가리지 않고 잰다.
            go.layer = IgnoreRaycastLayer;
            go.transform.SetParent(bone, false);
            go.transform.localPosition = center;
            go.transform.localRotation = rotation;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(Mathf.Max(size.x, 1e-3f), Mathf.Max(size.y, 1e-3f), Mathf.Max(size.z, 1e-3f));
            var part = new Part { name = label, kind = kind, bone = bone, box = box, anchor = anchor };
            parts.Add(part);
            byCollider[box] = part;

            // 찍어 볼 때만 보이는 반투명 상자.
            var look = GameObject.CreatePrimitive(PrimitiveType.Cube);
            look.name = "[hit] look";
            look.layer = IgnoreRaycastLayer;
            var lookCollider = look.GetComponent<Collider>();
            if (lookCollider != null) { if (Application.isPlaying) Destroy(lookCollider); else DestroyImmediate(lookCollider); }
            look.transform.SetParent(go.transform, false);
            look.transform.localScale = box.size;
            var shader = Shader.Find("Sprites/Default");
            var r = look.GetComponent<Renderer>();
            if (shader != null)
            {
                var color = kind == Kind.Body ? new Color(1f, 0.85f, 0.1f, 0.28f) : kind == Kind.Blade ? new Color(1f, 0.15f, 0.1f, 0.4f) : new Color(0.1f, 0.9f, 1f, 0.35f);
                r.sharedMaterial = new Material(shader) { color = color };
            }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            part.debug = r;
            showBoxes |= ShowNew;
            look.SetActive(showBoxes);
            AddHull(part, bone, points);
            return part;
        }

        // ── 상자 맞추기 ──

        /// <summary>점들의 주축(분산이 큰 순서)을 따라 상자를 맞춘다. 축마다 양 끝 0.5%의 점은 버린다(삐죽 나온 꼭짓점).</summary>
        static bool Fit(List<Vector3> pts, out Vector3 center, out Quaternion rotation, out Vector3 size)
        {
            center = default; rotation = Quaternion.identity; size = default;
            int n = pts.Count;
            var mean = Vector3.zero;
            foreach (var p in pts) mean += p;
            mean /= n;
            double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var p in pts)
            {
                var d = p - mean;
                xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z; yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z;
            }
            var m = new double[3, 3] { { xx, xy, xz }, { xy, yy, yz }, { xz, yz, zz } };
            Eigen(m, out var e0, out var e1, out _);
            var e2 = Vector3.Cross(e0, e1).normalized;
            e1 = Vector3.Cross(e2, e0).normalized;
            var axes = new[] { e0, e1, e2 };
            var lo = new float[3]; var hi = new float[3];
            var proj = new float[n];
            for (int k = 0; k < 3; k++)
            {
                for (int i = 0; i < n; i++) proj[i] = Vector3.Dot(pts[i] - mean, axes[k]);
                Array.Sort(proj);
                int cut = Mathf.FloorToInt(n * 0.005f);
                lo[k] = proj[cut]; hi[k] = proj[n - 1 - cut];
            }
            center = mean + e0 * ((lo[0] + hi[0]) * 0.5f) + e1 * ((lo[1] + hi[1]) * 0.5f) + e2 * ((lo[2] + hi[2]) * 0.5f);
            size = new Vector3(hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2]);
            rotation = Quaternion.LookRotation(e2, e1);
            return size.x > 1e-4f && size.y > 1e-4f && size.z > 1e-4f;
        }

        /// <summary>대칭 3x3 행렬의 고유벡터(고윳값이 큰 순서). 야코비 회전.</summary>
        static void Eigen(double[,] a, out Vector3 v0, out Vector3 v1, out Vector3 v2)
        {
            var v = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            for (int sweep = 0; sweep < 50; sweep++)
            {
                double off = a[0, 1] * a[0, 1] + a[0, 2] * a[0, 2] + a[1, 2] * a[1, 2];
                if (off < 1e-18) break;
                for (int p = 0; p < 2; p++)
                    for (int q = p + 1; q < 3; q++)
                    {
                        if (Math.Abs(a[p, q]) < 1e-20) continue;
                        double theta = (a[q, q] - a[p, p]) / (2.0 * a[p, q]);
                        double t = (theta >= 0 ? 1.0 : -1.0) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1.0));
                        double c = 1.0 / Math.Sqrt(t * t + 1.0), s = t * c;
                        for (int k = 0; k < 3; k++)
                        {
                            double kp = a[k, p], kq = a[k, q];
                            a[k, p] = c * kp - s * kq; a[k, q] = s * kp + c * kq;
                        }
                        for (int k = 0; k < 3; k++)
                        {
                            double pk = a[p, k], qk = a[q, k];
                            a[p, k] = c * pk - s * qk; a[q, k] = s * pk + c * qk;
                        }
                        for (int k = 0; k < 3; k++)
                        {
                            double kp = v[k, p], kq = v[k, q];
                            v[k, p] = c * kp - s * kq; v[k, q] = s * kp + c * kq;
                        }
                    }
            }
            var order = new[] { 0, 1, 2 };
            Array.Sort(order, (i, j) => a[j, j].CompareTo(a[i, i]));
            Vector3 Col(int c) => new Vector3((float)v[0, c], (float)v[1, c], (float)v[2, c]).normalized;
            v0 = Col(order[0]); v1 = Col(order[1]); v2 = Col(order[2]);
        }
    }

    /// <summary>
    /// 판정 상자끼리 닿았는지. 한 틱에 수십 도를 도는 날도 건너뛰지 않게 앞 틱과 이번 틱 사이를 쪼개 본다.
    /// 겉모양(볼록 껍질)이 양쪽에 있으면 상자로 걸러 낸 것 가운데 겉모양끼리 실제로 겹친 것만 닿은 것이다(2026-12-09).
    /// </summary>
    public static class HitQuery
    {
        public struct Contact
        {
            public HitBody.Part part;
            /// <summary>닿은 자리(월드).</summary>
            public Vector3 point;
            /// <summary>파고든 깊이(m).</summary>
            public float depth;
            /// <summary>앞 틱(0)과 이번 틱(1) 사이 어디에서 처음 닿았나.</summary>
            public float at;
        }

        /// <summary>겉모양으로 판정한다(끄면 예전처럼 상자끼리. 찍는 도구가 전후를 견줄 때 끈다).</summary>
        public static bool Shapes = true;
        /// <summary>상자로 걸러 낼 때 움직이는 쪽 상자에 더하는 여유(m). 겉모양이 상자의 삐죽 나온 점을 버린 곳 밖으로 조금 나올 수 있다.</summary>
        const float Margin = 0.3f;
        static readonly Collider[] buffer = new Collider[512];
        static readonly HashSet<HitBody.Part> already = new HashSet<HitBody.Part>();
        static readonly List<HitBody.Part> candidates = new List<HitBody.Part>();
        static Vector3[] hullPos = new Vector3[4];
        static Quaternion[] hullRot = new Quaternion[4];

        /// <summary>
        /// 검 상자(blade)가 앞 틱에 쥔 자리(fromPos, fromRot)에서 지금 자리로 움직이는 동안 target의 상자들 가운데 처음 닿는 것.
        /// 사이 자세는 쥔 자리를 축으로 돌려 만든다(날의 가운데를 곧게 옮기면 큰 호의 안쪽을 지나간다). 부르기 전에 Physics.SyncTransforms().
        /// only를 주면 그것이 true인 부분만 본다(보스 대검의 판정은 로봇의 검을 빼고 방패와 몸만, 2026-12-09).
        /// </summary>
        public static bool First(HitBody.Part blade, Vector3 fromPos, Quaternion fromRot, HitBody target, out Contact contact, System.Predicate<HitBody.Part> only = null)
        {
            contact = default;
            if (blade == null || blade.box == null || target == null) return false;
            var tr = blade.box.transform;
            var anchor = blade.anchor != null ? blade.anchor : tr;
            var toPos = anchor.position; var toRot = anchor.rotation;
            // 쥔 자리 기준 상자와 겉모양들의 자리와 방향.
            var inv = Quaternion.Inverse(toRot);
            var relPos = inv * (tr.position - toPos);
            var relRot = inv * tr.rotation;
            int hulls = Shapes ? blade.hulls.Count : 0;
            if (hullPos.Length < hulls) { hullPos = new Vector3[hulls]; hullRot = new Quaternion[hulls]; }
            for (int k = 0; k < hulls; k++)
            {
                var h = blade.hulls[k];
                if (h == null) continue;
                hullPos[k] = inv * (h.transform.position - toPos);
                hullRot[k] = inv * h.transform.rotation;
            }
            var scale = tr.lossyScale;
            var half = new Vector3(Mathf.Abs(blade.box.size.x * scale.x), Mathf.Abs(blade.box.size.y * scale.y), Mathf.Abs(blade.box.size.z * scale.z)) * 0.5f;
            float reach = relPos.magnitude + half.magnitude;
            float travel = (toPos - fromPos).magnitude + Quaternion.Angle(fromRot, toRot) * Mathf.Deg2Rad * reach;
            float thin = Mathf.Max(0.3f, Mathf.Min(half.x, Mathf.Min(half.y, half.z)));
            int steps = Mathf.Clamp(Mathf.CeilToInt(travel / thin), 1, 48);
            var wide = hulls > 0 ? half + Vector3.one * Margin : half;
            // 앞 틱에 이미 닿아 있던 것은 새로 닿은 것이 아니다(서 있을 때부터 칼끼리 겹쳐 있는 것 같은). 새로 닿은 것만 본다.
            already.Clear();
            Gather(fromPos + fromRot * relPos, wide, fromRot * relRot, target);
            foreach (var part in candidates)
                if (Touching(blade, hulls, fromPos, fromRot, part, out _, out _, out _, out _, out _)) already.Add(part);
            for (int i = 1; i <= steps; i++)
            {
                float u = (float)i / steps;
                var aPos = Vector3.Lerp(fromPos, toPos, u);
                var aRot = Quaternion.Slerp(fromRot, toRot, u);
                var pos = aPos + aRot * relPos;
                var rot = aRot * relRot;
                Gather(pos, wide, rot, target);
                float best = -1f; int bestRank = -1; HitBody.Part bestPart = null;
                MeshCollider bestMover = null, bestOther = null; Vector3 bestMoverPos = default; Quaternion bestMoverRot = default;
                foreach (var part in candidates)
                {
                    if (already.Contains(part) || only != null && !only(part)) continue;
                    if (!Touching(blade, hulls, aPos, aRot, part, out float depth, out var mover, out var other, out var moverPos, out var moverRot)) continue;
                    // 같은 순간에 방패(또는 검)와 몸에 함께 닿았으면 방패가 먼저다: 몸 앞에 들고 있는 것이 받는다.
                    int rank = part.kind == HitBody.Kind.Body ? 0 : 1;
                    if (rank > bestRank || rank == bestRank && depth > best)
                    {
                        best = depth; bestRank = rank; bestPart = part;
                        bestMover = mover; bestOther = other; bestMoverPos = moverPos; bestMoverRot = moverRot;
                    }
                }
                if (bestPart == null) continue;
                Vector3 point;
                if (bestMover != null && bestOther != null)
                {
                    // 닿은 자리: 상대의 겉모양에서 이쪽 겉모양 가운데에 가장 가까운 점과, 그 점에서 이쪽 겉모양에 가장 가까운 점의 가운데.
                    var onOther = Physics.ClosestPoint(bestMoverPos, bestOther, bestOther.transform.position, bestOther.transform.rotation);
                    var onBlade = Physics.ClosestPoint(onOther, bestMover, bestMoverPos, bestMoverRot);
                    point = (onOther + onBlade) * 0.5f;
                }
                else
                {
                    // 상자끼리: 상대 상자에서 날 상자 가운데에 가장 가까운 점과, 그 점에서 날 상자에 가장 가까운 점의 가운데.
                    var onOther = bestPart.box.ClosestPoint(pos);
                    var local = Quaternion.Inverse(rot) * (onOther - pos);
                    local = new Vector3(Mathf.Clamp(local.x, -half.x, half.x), Mathf.Clamp(local.y, -half.y, half.y), Mathf.Clamp(local.z, -half.z, half.z));
                    point = (onOther + pos + rot * local) * 0.5f;
                }
                contact = new Contact { part = bestPart, point = point, depth = Mathf.Max(0f, best), at = u };
                return true;
            }
            return false;
        }

        /// <summary>
        /// 검 상자(blade)가 지금 자리에서 target의 only 부분과 겹쳐 있으면 그 가운데 가장 깊은 것. 앞 틱부터 겹쳐 있던 것도 센다.
        /// First는 새로 닿은 것만 보므로, 내려치기 전부터 방패에 걸쳐 있던 대검은 이것으로 따로 본다(2026-12-09).
        /// </summary>
        public static bool Resting(HitBody.Part blade, HitBody target, System.Predicate<HitBody.Part> only, out Contact contact)
        {
            contact = default;
            if (blade == null || blade.box == null || target == null) return false;
            var tr = blade.box.transform;
            var anchor = blade.anchor != null ? blade.anchor : tr;
            var aPos = anchor.position; var aRot = anchor.rotation;
            var inv = Quaternion.Inverse(aRot);
            int hulls = Shapes ? blade.hulls.Count : 0;
            if (hullPos.Length < hulls) { hullPos = new Vector3[hulls]; hullRot = new Quaternion[hulls]; }
            for (int k = 0; k < hulls; k++)
            {
                var h = blade.hulls[k];
                if (h == null) continue;
                hullPos[k] = inv * (h.transform.position - aPos);
                hullRot[k] = inv * h.transform.rotation;
            }
            var scale = tr.lossyScale;
            var half = new Vector3(Mathf.Abs(blade.box.size.x * scale.x), Mathf.Abs(blade.box.size.y * scale.y), Mathf.Abs(blade.box.size.z * scale.z)) * 0.5f;
            Gather(tr.position, hulls > 0 ? half + Vector3.one * Margin : half, tr.rotation, target);
            float best = -1f; HitBody.Part bestPart = null;
            foreach (var part in candidates)
            {
                if (only != null && !only(part)) continue;
                if (!Touching(blade, hulls, aPos, aRot, part, out float depth, out _, out _, out _, out _)) continue;
                if (depth > best) { best = depth; bestPart = part; }
            }
            if (bestPart == null) return false;
            contact = new Contact { part = bestPart, point = bestPart.box.ClosestPoint(tr.position), depth = Mathf.Max(0f, best), at = 0f };
            return true;
        }

        /// <summary>움직이는 상자(여유를 더한 것)에 걸린 target의 부분들(상자나 겉모양이 걸리면).</summary>
        static void Gather(Vector3 pos, Vector3 half, Quaternion rot, HitBody target)
        {
            candidates.Clear();
            int count = Physics.OverlapBoxNonAlloc(pos, half, buffer, rot, ~0, QueryTriggerInteraction.Collide);
            for (int c = 0; c < count; c++)
                if (target.TryGet(buffer[c], out var part) && part.box.enabled && !candidates.Contains(part)) candidates.Add(part);
        }

        /// <summary>
        /// 쥔 자리가 (aPos, aRot)일 때 blade가 part에 닿았나. 둘 다 겉모양이 있으면 겉모양끼리 실제로 겹쳤을 때만, 아니면 상자끼리.
        /// </summary>
        static bool Touching(HitBody.Part blade, int hulls, Vector3 aPos, Quaternion aRot, HitBody.Part part, out float depth,
            out MeshCollider mover, out MeshCollider other, out Vector3 moverPos, out Quaternion moverRot)
        {
            depth = 0f; mover = null; other = null; moverPos = default; moverRot = default;
            if (hulls > 0 && part.hulls.Count > 0)
            {
                bool any = false;
                for (int k = 0; k < hulls; k++)
                {
                    var m = blade.hulls[k];
                    if (m == null || !m.enabled || m.sharedMesh == null) continue;
                    var mp = aPos + aRot * hullPos[k];
                    var mr = aRot * hullRot[k];
                    // 이 조각의 둘레 구(조각끼리 다 맞대 보면 느리다: 범위가 먼 것은 건너뛴다).
                    var mb = m.sharedMesh.bounds; var ms = m.transform.lossyScale;
                    var sphere = mp + mr * Vector3.Scale(ms, mb.center);
                    float radius = Vector3.Scale(ms, mb.extents).magnitude;
                    foreach (var h in part.hulls)
                    {
                        if (h == null || !h.enabled || h.sharedMesh == null) continue;
                        if (h.bounds.SqrDistance(sphere) > radius * radius) continue;
                        if (!Physics.ComputePenetration(m, mp, mr, h, h.transform.position, h.transform.rotation, out _, out float d)) continue;
                        if (!any || d > depth) { depth = d; mover = m; other = h; moverPos = mp; moverRot = mr; }
                        any = true;
                    }
                }
                return any;
            }
            // 한쪽이라도 겉모양이 없으면 상자끼리. 상자로 걸러 낼 때 여유를 더했으면(이쪽에 겉모양이 있으면) 상자끼리 실제로 겹쳤는지 다시 본다.
            var tr = blade.box.transform;
            var anchor = blade.anchor != null ? blade.anchor : tr;
            var inv = Quaternion.Inverse(anchor.rotation);
            var pos = aPos + aRot * (inv * (tr.position - anchor.position));
            var rot = aRot * (inv * tr.rotation);
            bool overlap = Physics.ComputePenetration(blade.box, pos, rot, part.box, part.box.transform.position, part.box.transform.rotation, out _, out float boxDepth);
            if (overlap) depth = boxDepth;
            return overlap || hulls == 0;
        }
    }
}
