using System.Collections.Generic;
using MechIndustrial;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Anseong.Skirmish
{
    /// <summary>
    /// 싸움터 둘레의 고로(B08), 갠트리 크레인(B07), 가스 정화 설비(B09)를 팀원의 파괴 키트(Assets/MechIndustrial) 판으로 갈아 끼우고 게임과 잇는다(2026-12-14).
    /// - 맵 장면(Steelworks35m_Showcase)이 불리면 그 건물을 끄고, 같은 자리·회전에 크기를 맞춰 부서지는 판을 놓는다. 맵 장면 파일은 고치지 않는다.
    ///   키트는 배율이 하나여야 해서(조각이 돌며 떨어진다) 맵에서 가로·세로를 따로 늘린 건물은 긴 변(건물의 x)에 맞춘다.
    /// - 빗나간 보스 포탄: 규칙이 조준한 자리 너머의 건물을 찾아(<see cref="ArenaWreck.Ray"/>) 거기까지 날려 보내고, 건물에서 터지면 여기서 부순다.
    /// - 보스와 로봇의 판정 상자(<see cref="HitBody"/>)마다 키트의 접촉(<see cref="IndustrialContact"/>)을 붙인다. 대검이나 주먹, 쓰러지는 몸이 건물에 닿으면 부서진다.
    /// - 새 판이 시작되면(경과 시간이 되돌아가면) 건물을 되돌린다.
    /// 키트가 Anseong.Runtime 밖(Assembly-CSharp)에 있어서 이 파일도 Runtime 밖에 둔다. 회색 상자 장면(v2)으로는 복사하지 않는다.
    /// 키트의 형상 자산(Assets/MechIndustrial/*/Generated/*_Geometry.asset)은 키트가 준 이진 형식 그대로 둔다. 글자 형식으로 다시 저장되면
    /// 고로가 177MB가 되어 GitHub에 못 올린다(한도 100MB). 그렇게 바뀌었으면 키트 원본으로 되돌린다.
    /// </summary>
    public sealed class ArenaWreckage : MonoBehaviour
    {
        /// <summary>부서지는 건물 조각의 레이어(TagManager의 Wreckage). 포탄의 건물 찾기와 접촉이 이 레이어만 본다.</summary>
        public const int Layer = 29;
        public const string MapScene = "Steelworks35m_Showcase";

        public static ArenaWreckage Current { get; private set; }

        /// <summary>놓은 부서지는 건물들.</summary>
        public readonly List<IndustrialDestruction> Buildings = new List<IndustrialDestruction>();

        ArenaWreckageSet set;
        readonly List<GameObject> replaced = new List<GameObject>();
        readonly Dictionary<BoxCollider, IndustrialContact> contacts = new Dictionary<BoxCollider, IndustrialContact>();
        readonly Collider[] near = new Collider[64];
        readonly List<IndustrialDestruction> touched = new List<IndustrialDestruction>(4);
        float lastElapsed = -1f, nextScan;
        Vector3 lastShot;
        IndustrialDestruction practice;
        Vector3 practicePoint;
        int practiceEpoch = -1;
        bool cut;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            for (int i = 0; i < SceneManager.sceneCount; i++) OnSceneLoaded(SceneManager.GetSceneAt(i), LoadSceneMode.Additive);
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != MapScene || !scene.isLoaded || Current != null) return;
            Build(scene);
        }

        /// <summary>
        /// 맵 장면의 건물을 부서지는 판으로 갈아 끼운다. 놓은 것은 맵 장면에 들어가서 맵을 내리면 같이 사라진다.
        /// 찍기 도구는 Play 없이 편집 중에도 부른다(그때는 키트의 Awake를 도구가 부른다).
        /// </summary>
        public static ArenaWreckage Build(Scene scene)
        {
            var set = Resources.Load<ArenaWreckageSet>("ArenaWreckageSet");
            if (set == null || set.sites == null || set.sites.Length == 0) return null;
            var holder = new GameObject("Arena wreckage (destructible buildings)");
            SceneManager.MoveGameObjectToScene(holder, scene);
            var wreckage = holder.AddComponent<ArenaWreckage>();
            wreckage.set = set;
            var roots = scene.GetRootGameObjects();
            foreach (var site in set.sites)
            {
                if (site.prefab == null) continue;
                GameObject original = null;
                foreach (var root in roots) if (root.name == site.mapName && root.activeSelf) { original = root; break; }
                if (original == null) { Debug.LogWarning($"[Wreckage] 맵에 '{site.mapName}'이 없다. 건너뛴다."); continue; }
                var building = wreckage.Replace(original, site.prefab, site.yaw);
                if (building != null) wreckage.Buildings.Add(building);
            }
            Current = wreckage;
            return wreckage;
        }

        IndustrialDestruction Replace(GameObject original, GameObject prefab, float yaw)
        {
            var frame = original.transform;
            if (!Extent(frame.position, frame.rotation, original.GetComponentsInChildren<Renderer>(), out var have))
            {
                Debug.LogWarning($"[Wreckage] '{original.name}'에 그릴 것이 없다. 건너뛴다.");
                return null;
            }
            var made = Instantiate(prefab, transform);
            made.name = prefab.name;
            var building = made.GetComponent<IndustrialDestruction>();
            // 형상 자산(Generated/*_Geometry.asset)이 없는 받은 사본에서는 메시가 비어 건물이 사라진다. 그때는 맵 건물을 그대로 둔다.
            var intactMesh = building != null && building.intact != null ? building.intact.GetComponent<MeshFilter>() : null;
            if (building == null || intactMesh == null || intactMesh.sharedMesh == null)
            {
                Debug.LogWarning($"[Wreckage] '{prefab.name}'이 키트의 부서지는 판이 아니거나 형상(Generated/*_Geometry.asset)이 없다. 맵 건물을 그대로 둔다.");
                if (Application.isPlaying) Destroy(made); else DestroyImmediate(made);
                return null;
            }
            // 키트 판의 통짜 겉모양 범위(키트 뿌리를 yaw만큼 돌린 것, 배율 1)와 맵 건물의 겉모양 범위(건물의 회전 기준, 늘린 길이 그대로)를 맞춘다.
            var turn = Quaternion.Euler(0f, yaw, 0f);
            made.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            made.transform.localScale = Vector3.one;
            Extent(Vector3.zero, Quaternion.Inverse(turn), new[] { building.intact }, out var kit);
            float scale = have.size.x / Mathf.Max(0.01f, kit.size.x);
            var haveBase = new Vector3(have.center.x, have.min.y, have.center.z);
            var kitBase = new Vector3(kit.center.x, kit.min.y, kit.center.z) * scale;
            made.transform.SetPositionAndRotation(frame.position + frame.rotation * (haveBase - kitBase), frame.rotation * turn);
            made.transform.localScale = Vector3.one * scale;
            foreach (var t in made.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            original.SetActive(false);
            replaced.Add(original);
            Debug.Log($"[Wreckage] {original.name} → {prefab.name}: 돌림 {yaw:0}도, 배율 {scale:0.###}, 맵 대비 높이 {have.size.y / (kit.size.y * scale):0.###}·깊이 {have.size.z / (kit.size.z * scale):0.###}, " +
                      $"맵 {have.size.x:0.#}×{have.size.y:0.#}×{have.size.z:0.#}m, 조각 {building.TotalCount}");
            return building;
        }

        /// <summary>렌더러들의 겉모양 범위를 (origin, rotation) 기준 좌표로. 배율은 넣지 않는다(실제 길이).</summary>
        static bool Extent(Vector3 origin, Quaternion rotation, IEnumerable<Renderer> renderers, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            var inverse = Quaternion.Inverse(rotation);
            foreach (var r in renderers)
            {
                if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                var local = r.localBounds;
                var m = r.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = inverse * (m.MultiplyPoint3x4(corner) - origin);
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                    else bounds.Encapsulate(p);
                }
            }
            return any;
        }

        void OnEnable()
        {
            ArenaWreck.Ray = CastRay;
            ArenaWreck.Presented -= OnPresented;
            ArenaWreck.Presented += OnPresented;
        }

        void OnDisable()
        {
            ArenaWreck.Presented -= OnPresented;
            if (ArenaWreck.Ray == (System.Func<Vector3, Vector3, float, float>)CastRay) ArenaWreck.Ray = null;
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            foreach (var c in contacts.Values) if (c != null) { if (Application.isPlaying) Destroy(c); else DestroyImmediate(c); }
            contacts.Clear();
        }

        /// <summary>부서지는 건물 조각에 닿는 거리. 없으면 -1.</summary>
        public static float CastRay(Vector3 from, Vector3 direction, float max) =>
            Physics.Raycast(from, direction, out var hit, max, 1 << Layer, QueryTriggerInteraction.Ignore) ? hit.distance : -1f;

        void OnPresented(SkirmishState st, IReadOnlyList<SkirmishEvent> events)
        {
            // 새 판(또는 같은 장면을 처음부터 다시): 경과 시간이 되돌아간다.
            if (lastElapsed >= 0f && st.elapsed + 0.5f < lastElapsed) RestoreAll();
            lastElapsed = st.elapsed;
            Practice(st);
            for (int i = 0; events != null && i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind == SkirmishEventKind.BossCannonFired) lastShot = (e.To - e.From).normalized;
                else if (e.Kind == SkirmishEventKind.ShellMissed) ShellHit(e.To, lastShot);
            }
        }

        // 실제 B09는 시작점 뒤에 있다. 준비 장면에서만 같은 키트의 복제본을 검 앞에 둔다.
        // 오른팔 휘두르기 한 번으로 충분하도록 조각의 위치를 따로 겨누지 않아도 된다.
        void Practice(SkirmishState st)
        {
            if (st.stage != SceneStage.Setup || st.practiceForward == Vector3.zero)
            {
                if (practice != null && practice.gameObject.activeSelf)
                {
                    practice.Restore();
                    practice.gameObject.SetActive(false);
                }
                st.practiceReady = false;
                return;
            }
            if (practiceEpoch != st.epoch)
            {
                practiceEpoch = st.epoch;
                cut = false;
                if (practice == null)
                {
                    var site = System.Array.Find(set.sites, x => x.mapName == "B09_GasCleaning");
                    if (site.prefab == null || !Buildings.Exists(b => b != null && b.name == site.prefab.name)) return;
                    practice = Instantiate(site.prefab, transform).GetComponent<IndustrialDestruction>();
                    practice.name = "출격로 폐건물";
                    // 준비 중 손이나 방패가 스쳐서 먼저 부서지지 않도록 맵의 물리 접촉 대상에서 뺀다.
                    int layer = LayerMask.NameToLayer("Ignore Raycast");
                    foreach (var t in practice.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
                    // 한꺼번에 떨어지는 연습용 파편끼리 충돌하지 않게 한다. 바닥과의 충돌은 유지한다.
                    foreach (var piece in practice.pieces) piece.box.excludeLayers |= 1 << layer;
                }
                practice.gameObject.SetActive(true);
                var facing = Quaternion.LookRotation(st.practiceForward);
                var root = practice.transform;
                root.SetPositionAndRotation(Vector3.zero, facing);
                root.localScale = Vector3.one;
                Extent(Vector3.zero, facing, new[] { practice.intact }, out var bounds);
                float scale = 23f / Mathf.Max(1f, bounds.size.y);
                root.localScale = Vector3.one * scale;
                var front = st.mech + facing * new Vector3(4f, 0f, 19f);
                root.position = front - facing * (new Vector3(bounds.center.x, bounds.min.y, bounds.min.z) * scale);
                practicePoint = front + Vector3.up * 19f;
                practice.Restore();
            }
            if (practice == null || !practice.gameObject.activeSelf) return;
            st.practiceReady = !cut;
            if (cut || (st.tried & SkirmishState.TrySwing) == 0) return;
            cut = true;
            st.practiceReady = false;
            practice.Impact(practicePoint, st.practiceForward, 10f, set.bladeStrength);
            practice.Collapse(practicePoint);
        }

        /// <summary>포탄이 point에서 터졌다. 건물 조각이 가까우면 그 건물을 부순다. 부순 건물 수.</summary>
        public int ShellHit(Vector3 point, Vector3 direction)
        {
            if (set == null) return 0;
            int count = Physics.OverlapSphereNonAlloc(point, set.shellTouch, near, 1 << Layer, QueryTriggerInteraction.Ignore);
            touched.Clear();
            for (int i = 0; i < count; i++)
                if (near[i].TryGetComponent<IndustrialPiece>(out var piece) && piece.root != null && !touched.Contains(piece.root)) touched.Add(piece.root);
            foreach (var building in touched)
            {
                var axis = direction.sqrMagnitude > 0.01f ? direction : (building.transform.position - point).normalized;
                // 반경은 키트 크기 기준: 맵에 맞춰 키운 건물은 조각도 그만큼 크다.
                int broken = building.Impact(point, axis, set.shellRadius * Mathf.Abs(building.transform.lossyScale.x), set.shellStrength);
                Debug.Log($"[Wreckage] 포탄이 {building.name}에 맞음: 새로 떨어진 조각 {broken} (모두 {building.FailedCount}/{building.TotalCount})");
            }
            return touched.Count;
        }

        /// <summary>모든 건물을 처음 모습으로.</summary>
        public void RestoreAll()
        {
            foreach (var b in Buildings) if (b != null) b.Restore();
            foreach (var c in contacts.Values) if (c != null && c.enabled) c.Rebase();
        }

        void Update()
        {
            if (set == null) return;
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 1f;
                AttachContacts();
            }
            // 상자가 꺼지면(부러진 검, 떨쳐 낸 포) 접촉도 끈다. 다시 켜질 때 지난 자리를 새로 잡는다(OnEnable의 Rebase).
            foreach (var pair in contacts)
            {
                if (pair.Key == null || pair.Value == null) continue;
                bool on = pair.Key.enabled && pair.Key.gameObject.activeInHierarchy;
                if (pair.Value.enabled != on) pair.Value.enabled = on;
            }
        }

        /// <summary>보스와 로봇의 판정 상자마다 키트의 접촉을 붙인다(새로 생긴 상자만).</summary>
        public void AttachContacts()
        {
            foreach (var body in FindObjectsByType<HitBody>(FindObjectsSortMode.None))
            {
                var robot = body.GetComponent<SkirmishMechArms>();
                foreach (var part in body.Parts)
                {
                    if (part.box == null || contacts.ContainsKey(part.box)) continue;
                    var contact = part.box.gameObject.AddComponent<IndustrialContact>();
                    contact.localCenter = part.box.center;
                    contact.localSize = part.box.size;
                    contact.buildingLayers = 1 << Layer;
                    contact.descendingOnly = false;
                    contact.minimumSpeed = set.contactSpeed;
                    contact.strength = part.kind == HitBody.Kind.Blade ? set.bladeStrength : set.bodyStrength;
                    contact.enabled = part.box.enabled;
                    // 보스와 포탄, 나중에 무너진 잔해는 조종사의 팔과 무관하다.
                    if (robot != null && robot.ContactArm(part) is Anseong.Pilot.PilotSide arm)
                        contact.Crushed += () =>
                        {
                            if (this != null && isActiveAndEnabled && robot != null && part.box != null && part.box.enabled)
                                ArenaWreck.ReportBreak(robot, arm);
                        };
                    contacts.Add(part.box, contact);
                }
            }
        }
    }
}
