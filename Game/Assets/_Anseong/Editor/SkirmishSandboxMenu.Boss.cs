using System.Collections.Generic;
using System.IO;
using System.Linq;
using Anseong.Skirmish;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>보스전 1막 장면(기획안 2026-11-26). 회색 상자 배경에 보스 모델을 세운다. 맵 위에 놓는 것은 아직 없다.</summary>
    public static partial class SkirmishSandboxMenu
    {
        /// <summary>선우가 내려받은 메카 모델(OSCAR CREATIVO, CC BY-NC 4.0). 없으면 상자로 세운다.</summary>
        const string BossModel = "Assets/_Anseong/Art/BossMecha/BossMecha.fbx";
        public const string BossAct1ScenePath = "Assets/_Anseong/Scenes/Sandbox/Sandbox_BossAct1.unity";
        public const string MapBossAct1ScenePath = "Assets/_Anseong/Scenes/Sandbox/BossAct1_OnMap.unity";
        const float BossSwordLength = 26f;
        const string BossSwordFolder = "Assets/_Anseong/Art/BossMecha/Sword/";

        /// <summary>
        /// 만든 대검 모델을 대검 자리(parent)에 맞춰 넣는다. 자리의 약속: 가운데가 손에서 날 쪽으로 길이의 절반, +Z가 날 끝 쪽, +Y가 날(베는 쪽).
        /// 모델이 어느 쪽으로 누워 있든 꼭짓점을 재서 맞춘다: 가장 긴 쪽이 길이, 양 끝 가운데 가는 쪽이 손잡이, 두께가 얇은 쪽이 날.
        /// 손잡이 가운데(손잡이 끝에서 길이의 13%)가 손에 오고, 거기서 날 끝까지가 BossSwordLength가 되게 키운다.
        /// </summary>
        static bool BossSwordModel(Transform parent) => SwordModel(parent, BossSwordFolder, "BossSword", BossSwordLength, 0.13f) != null;

        // ── 왼팔 포 (2026-12-05) ──
        const string BossCannonFolder = "Assets/_Anseong/Art/BossMecha/Cannon/";
        /// <summary>포의 길이(m). 대검이 26이다. 팔뚝보다 조금 길고 굵기는 팔뚝과 비슷한 "중간 크기"(선우 2026-12-05).</summary>
        const float BossCannonLength = 11f;
        /// <summary>포구가 손목에서 앞으로 나오는 거리(m), 포의 가운데가 팔뚝의 축에서 아래로 내려오는 거리(m).</summary>
        const float BossCannonPastWrist = 4f, BossCannonDrop = 2.1f;
        /// <summary>모델에서 포구가 긴 축의 어느 끝인가(-1 = 작은 쪽). 시안 그림에서 포구가 왼쪽이었다.</summary>
        const float BossCannonMuzzleSign = -1f;

        /// <summary>모델 하나의 재질(folder/name_base_color 등의 질감)을 만들거나 고쳐서 돌려준다: 바탕색, 쇠 느낌, 올록볼록, 빛나는 녹색.</summary>
        static Material ModelMaterial(string folder, string name)
        {
            Texture2D Image(string part) => AssetDatabase.LoadAssetAtPath<Texture2D>(folder + name + "_" + part + ".png");
            var normalImporter = AssetImporter.GetAtPath(folder + name + "_normal.png") as TextureImporter;
            if (normalImporter != null && normalImporter.textureType != TextureImporterType.NormalMap)
            {
                normalImporter.textureType = TextureImporterType.NormalMap;
                normalImporter.SaveAndReimport();
            }
            string materialPath = folder + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null) { material = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(material, materialPath); }
            material.shader = Shader.Find("Standard");
            material.mainTexture = Image("base_color");
            material.color = Color.white;
            if (Image("metallic") != null) { material.SetTexture("_MetallicGlossMap", Image("metallic")); material.EnableKeyword("_METALLICGLOSSMAP"); }
            material.SetFloat("_GlossMapScale", 0.5f);
            material.SetFloat("_Glossiness", 0.45f);
            if (Image("normal") != null) { material.SetTexture("_BumpMap", Image("normal")); material.EnableKeyword("_NORMALMAP"); }
            if (Image("emission") != null)
            {
                material.SetTexture("_EmissionMap", Image("emission"));
                material.SetColor("_EmissionColor", Color.white * 2.5f);
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// 보스의 왼팔뚝 아래에 포 모델(Art/BossMecha/Cannon, 출처.md)을 붙이고 그 자리를 돌려준다. 모델이 없으면 null.
        /// 자리의 +Z가 포구 쪽, +Y가 팔뚝 쪽이다. 팔뚝 뼈의 자식이라 팔이 움직이면 같이 간다.
        /// 모델의 처음 자세(팔을 벌린 자세)에서 팔뚝의 아래쪽을 "아래"로 본다.
        /// </summary>
        /// <summary>
        /// 보스가 던지는 구조물의 본(꺼 둔 채 보스 밑에 둔다. SkirmishView가 이름으로 찾아 복제한다).
        /// 맵 프로젝트에는 컨테이너 모델이 있어서 그것을 쓴다(길이 14m로 맞춘다). 없으면 만들지 않고, 화면이 쇳덩이 상자로 대신한다.
        /// </summary>
        static void BossThrown(Transform boss)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MapShowcase/Prefabs/Prop_Container.prefab");
            if (asset == null) return;
            var holder = new GameObject("Boss thrown template").transform;
            holder.SetParent(boss, false);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.name = "Thrown container";
            model.transform.SetParent(holder, false);
            foreach (var collider in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                float longest = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                if (longest > 0.01f) model.transform.localScale *= 14f / longest;
                bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                // 가운데를 쥐게 한다.
                model.transform.position += holder.position - bounds.center;
            }
            holder.gameObject.SetActive(false);
        }

        static Transform BossCannon(GameObject boss)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(BossCannonFolder + "BossCannon.fbx");
            var animator = boss.GetComponent<Animator>();
            if (asset == null || animator == null || !animator.isHuman) return null;
            var lower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            var hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            if (lower == null || hand == null) return null;
            var along = (hand.position - lower.position).normalized;
            var down = Vector3.down - along * Vector3.Dot(Vector3.down, along);
            if (down.sqrMagnitude < 0.01f) down = Vector3.Cross(along, Vector3.right);
            down.Normalize();

            var mount = new GameObject("Boss cannon").transform;
            mount.SetParent(lower, false);
            mount.SetPositionAndRotation(hand.position + along * (BossCannonPastWrist - BossCannonLength * 0.5f) + down * BossCannonDrop,
                Quaternion.LookRotation(along, -down));
            // 뼈는 보스의 배율을 물려받는다. 자리 안에서는 1이 1m가 되게 되돌린다.
            mount.localScale = Vector3.one / Mathf.Max(1e-4f, lower.lossyScale.x);

            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.name = "Cannon model";
            var points = new List<Vector3>();
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                var toRoot = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                points.AddRange(filter.sharedMesh.vertices.Select(v => toRoot.MultiplyPoint3x4(v)));
            }
            if (points.Count == 0) { Object.DestroyImmediate(model); Object.DestroyImmediate(mount.gameObject); return null; }
            var min = points.Aggregate(Vector3.Min); var max = points.Aggregate(Vector3.Max);
            var size = max - min;
            int longAxis = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            // 위쪽(팔에 물리는 쪽): 고정쇠 둘이 튀어나온 면이다. 바깥 10% 두께 안의 점들이 긴 축을 가장 적게 덮는 면을 고른다.
            int topAxis = -1; float topSign = 1f, least = float.MaxValue;
            for (int axis = 0; axis < 3; axis++)
            {
                if (axis == longAxis) continue;
                foreach (float sign in new[] { 1f, -1f })
                {
                    var cells = new bool[24];
                    foreach (var p in points)
                    {
                        float depth = sign > 0f ? (max[axis] - p[axis]) / size[axis] : (p[axis] - min[axis]) / size[axis];
                        if (depth > 0.1f) continue;
                        cells[Mathf.Clamp((int)((p[longAxis] - min[longAxis]) / size[longAxis] * 24f), 0, 23)] = true;
                    }
                    int covered = cells.Count(c => c);
                    if (covered < least) { least = covered; topAxis = axis; topSign = sign; }
                }
            }
            Vector3 Axis(int i, float sign) { var v = Vector3.zero; v[i] = sign; return v; }
            var muzzle = Axis(longAxis, BossCannonMuzzleSign);
            var top = Axis(topAxis, topSign);
            float scale = BossCannonLength / size[longAxis];
            model.transform.SetParent(mount, false);
            var rotation = Quaternion.Inverse(Quaternion.LookRotation(muzzle, top));
            model.transform.localRotation = rotation;
            model.transform.localScale = Vector3.one * scale;
            model.transform.localPosition = -(rotation * ((min + max) * 0.5f * scale));
            var material = ModelMaterial(BossCannonFolder, "BossCannon");
            foreach (var renderer in model.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial = material;
            Debug.Log($"{LogPrefix} BOSS_CANNON 길이 {BossCannonLength}, 모델 크기 {size.ToString("0.00")}, 긴 축 {longAxis}, 위 {topAxis}({topSign:+0;-0}), 고정쇠 면이 덮은 칸 {least}/24, 굵기 {size[topAxis] * scale:0.0}");
            return mount;
        }

        /// <summary>
        /// 검 모델(folder/name.fbx와 name_base_color 등의 질감)을 검 자리(parent)에 맞춰 넣고 그 렌더러를 돌려준다. 없으면 null.
        /// length는 손에서 날 끝까지, gripShare는 손잡이 가운데가 손잡이 끝에서 전체 길이의 얼마쯤에 있는가.
        /// </summary>
        static Renderer SwordModel(Transform parent, string folder, string name, float length, float gripShare)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(folder + name + ".fbx");
            if (asset == null) return null;
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.name = "Sword model";
            var filter = model.GetComponentInChildren<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) { Object.DestroyImmediate(model); return null; }
            // 꼭짓점을 모델 뿌리 기준으로 옮겨 잰다.
            var toRoot = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var points = filter.sharedMesh.vertices.Select(v => toRoot.MultiplyPoint3x4(v)).ToArray();
            // 손잡이 끝·날 끝 쪽·날 쪽은 게임이 검을 고쳐 쥘 때와 같은 규칙으로 찾는다(SwordShape).
            if (!SwordShape.Measure(points, gripShare, out var grip, out var tipDirection, out var edgeDirection, out float total)) { Object.DestroyImmediate(model); return null; }
            float scale = length / (total * (1f - gripShare));

            model.transform.SetParent(parent, false);
            // 모델의 (날 끝 쪽, 날 쪽)을 자리의 (+Z, +Y)로 돌린다.
            var rotation = Quaternion.Inverse(Quaternion.LookRotation(tipDirection, edgeDirection));
            model.transform.localRotation = rotation;
            model.transform.localScale = Vector3.one * scale;
            model.transform.localPosition = new Vector3(0f, 0f, -length * 0.5f) - rotation * (grip * scale);

            var material = ModelMaterial(folder, name);
            foreach (var renderer in model.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial = material;
            foreach (var collider in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(collider);
            Debug.Log($"[Sword] {name}: tip {tipDirection}, edge {edgeDirection}, scale {scale:0.00}, triangles {filter.sharedMesh.triangles.Length / 3}");
            return model.GetComponentInChildren<Renderer>();
        }
        /// <summary>보스의 키(m). 발 동작의 빠르기를 맞출 때 쓴다.</summary>
        const float BossHeightForMotion = 35f;

        /// <summary>선우가 내려받은 헬기 모델(AH-55 Shoebill)을 Blender에서 합쳐 FBX로 바꾼 것. 없으면 상자 조종석을 그대로 쓴다.</summary>
        const string HeliModel = "Assets/_Anseong/Art/Heli/Heli_AH55.fbx";
        /// <summary>
        /// 헬기를 P2 자리에 놓을지. 2026-11-27 선우 확정: 높이 40에서 기수를 15° 숙인 채 떠 있게 한다(수평이면 계기판이 싸움을 가린다).
        /// 끄면 상자 조종석을 쓴다.
        /// </summary>
        public static bool UseHelicopter = true;

        /// <summary>
        /// P2 자리(사수의 머리가 원점)에 헬기를 놓는다. 모델의 gunner_eye가 원점에 오고 기수가 자리의 정면을 향한다.
        /// 포탑(GunTurret)은 조준을 따라 도는 포신 축에 붙이고, 로터 셋은 돌게 한다. 상자 조종석은 지운다.
        /// </summary>
        static bool Helicopter(Transform gunner, Transform barrelPivot)
        {
            if (!UseHelicopter) return false;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(HeliModel);
            if (model == null) return false;
            var heli = (GameObject)PrefabUtility.InstantiatePrefab(model);
            heli.name = "Helicopter AH-55 (P2)";
            var all = heli.GetComponentsInChildren<Transform>(true);
            Transform Part(string name) => all.FirstOrDefault(t => t.name == name);
            var eye = Part("gunner_eye"); var rotor = Part("MainRotorLower");
            if (eye == null || rotor == null)
            {
                Debug.LogWarning($"{LogPrefix} 헬기 모델에 gunner_eye나 MainRotorLower가 없어 상자 조종석을 씁니다.");
                Object.DestroyImmediate(heli);
                return false;
            }
            UseBuiltInMaterials(heli);
            // 사수는 로터 축보다 앞에 앉는다. 그 방향을 기수로 삼아 자리의 정면에 맞춘다.
            var nose = eye.position - rotor.position;
            nose.y = 0f;
            heli.transform.rotation = Quaternion.FromToRotation(nose.normalized, gunner.forward) * heli.transform.rotation;
            heli.transform.position += gunner.position - eye.position;

            for (int i = gunner.childCount - 1; i >= 0; i--)
                if (gunner.GetChild(i) != barrelPivot) Object.DestroyImmediate(gunner.GetChild(i).gameObject);
            for (int i = barrelPivot.childCount - 1; i >= 0; i--) Object.DestroyImmediate(barrelPivot.GetChild(i).gameObject);
            heli.transform.SetParent(gunner, true);

            var turret = Part("GunTurret");
            if (turret != null)
            {
                barrelPivot.SetPositionAndRotation(turret.position, gunner.rotation);
                turret.SetParent(barrelPivot, true);
            }
            foreach (var (name, axis, speed) in new[] { ("MainRotorLower", Vector3.up, 1400f), ("MainRotorUpper", Vector3.up, -1400f), ("Propeller", Vector3.forward, 2200f) })
            {
                var part = Part(name);
                if (part != null) part.gameObject.AddComponent<SpinPart>().Bind(gunner, axis, speed);
            }
            MeasureHeli(heli, gunner, eye);
            return true;
        }

        /// <summary>기본 렌더링에서 보스 바탕색에 곱하는 값(1 = 원래 색).</summary>
        const float BossBrightness = 1.4f;

        /// <summary>
        /// 두 로봇이 어둡게 나와서(선우 2026-11-27) 싸우는 자리에만 두는 흰 채움빛 둘. 맵은 건드리지 않는다.
        /// 하나는 로봇 머리 위에서 보스의 앞면을(P1이 보는 면), 하나는 헬기 쪽 위에서 두 로봇의 옆면을(P2가 보는 면) 비춘다.
        /// 스포트라이트라 바닥에는 발밑만 밝아진다.
        /// </summary>
        static void FightLights(SkirmishSettings settings)
        {
            var facing = Quaternion.Euler(0f, settings.mechYaw, 0f);
            var root = new GameObject("Fight lights (로봇 채움빛)").transform;
            void Fill(string name, Vector3 from, Vector3 to, float intensity, float angle)
            {
                var light = new GameObject(name).AddComponent<Light>();
                light.transform.SetParent(root, false);
                var at = settings.mechStart + facing * from;
                light.transform.SetPositionAndRotation(at, Quaternion.LookRotation(settings.mechStart + facing * to - at));
                light.type = LightType.Spot; light.spotAngle = angle; light.range = 120f;
                light.color = new Color(1f, 0.97f, 0.92f); light.intensity = intensity;
                light.shadows = LightShadows.None;
                light.renderMode = LightRenderMode.ForcePixel;
            }
            Fill("Boss front fill", new Vector3(-6f, 52f, -8f), new Vector3(0f, 22f, 22f), 0.9f, 60f);
            Fill("Side fill", new Vector3(40f, 52f, 11f), new Vector3(0f, 20f, 11f), 0.8f, 70f);
        }

        /// <summary>헬기의 크기와 사수 눈 주변을 기록한다(확인용).</summary>
        static void MeasureHeli(GameObject heli, Transform gunner, Transform eye)
        {
            var bounds = new Bounds(gunner.position, Vector3.zero);
            int triangles = 0, renderers = 0, slots = 0;
            var names = new System.Collections.Generic.List<string>();
            foreach (var r in gunner.GetComponentsInChildren<MeshRenderer>(true))
            {
                bounds.Encapsulate(r.bounds);
                renderers++; slots += r.sharedMaterials.Length;
                var filter = r.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null) triangles += filter.sharedMesh.triangles.Length / 3;
                if (r.name.StartsWith("Canopy")) names.Add(r.name + ": " + string.Join(", ", r.sharedMaterials.Select(m => m != null ? m.name : "없음")));
            }
            var local = gunner.InverseTransformPoint(bounds.center);
            Debug.Log($"{LogPrefix} HELI_FIT 크기 {bounds.size} / 사수 눈 기준 가운데 {local} / 삼각형 {triangles} / 렌더러 {renderers} / 재질 칸 {slots}");
            foreach (var n in names) Debug.Log($"{LogPrefix} HELI_CANOPY {n}");
        }

        /// <summary>우리 로봇의 오른손에 임시 검(날 길이 14)을 붙인다. 유진의 검 모델이 오면 대체한다. 팔 뼈가 없으면 아무것도 하지 않는다.</summary>
        static void RobotSword(Transform mech, SkirmishMechArms arms)
        {
            if (!ArmBones(mech, false, out var arm)) return;
            var along = arm.hand.TransformDirection(arm.fistForwardLocal).normalized;
            var steel = Lit("RobotBlade", new Color(0.7f, 0.74f, 0.78f));
            steel.SetFloat("_Metallic", 0.8f);
            // 만든 모델(Art/RobotSword, 출처.md)이 있으면 그것을, 없으면 임시 판자를 쓴다. 손에서 날 끝까지 14.5, 날은 아래쪽.
            const float Length = 14.5f;
            var holder = new GameObject("Robot sword").transform;
            holder.SetPositionAndRotation(arm.hand.position + along * (Length * 0.5f), Quaternion.LookRotation(along, Vector3.down));
            var renderer = SwordModel(holder, "Assets/_Anseong/Art/RobotSword/", "RobotSword", Length, 0.15f);
            if (renderer == null)
            {
                Object.DestroyImmediate(holder.gameObject);
                var blade = Box("Robot sword (임시)", null, Vector3.zero, new Vector3(0.35f, 1.6f, 14f), steel);
                blade.SetPositionAndRotation(arm.hand.position + along * 7.5f, Quaternion.LookRotation(along, Vector3.up));
                holder = blade;
                renderer = blade.GetComponent<Renderer>();
            }
            holder.SetParent(arm.hand, true);
            arms.BindSword(renderer);
        }

        static Transform BossBone(Transform[] all, string prefix) =>
            all.FirstOrDefault(t => t.name.StartsWith(prefix) && !t.name.Contains("scaleCompensation"));

        static bool BossArm(Transform[] all, string side, out BossPuppet.Arm arm)
        {
            arm = new BossPuppet.Arm
            {
                upper = BossBone(all, "arm_stretch_" + side), fore = BossBone(all, "forearm_stretch_" + side), hand = BossBone(all, "hand_" + side),
            };
            return arm.upper != null && arm.fore != null && arm.hand != null;
        }

        /// <summary>
        /// 보스 모델을 height(35m)로 맞춰 세우고, 임시 대검과 팔 자세를 잡는 <see cref="BossPuppet"/>을 붙인다.
        /// 모델이나 팔 뼈가 없으면 null(몸을 기울이는 표현만 남는다).
        /// </summary>
        static BossPuppet Boss(Transform root, float height, Material fallback)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(BossModel);
            if (model == null)
            {
                Debug.LogWarning($"{LogPrefix} 보스 모델이 없어 상자로 세웁니다: {BossModel}");
                Box("Body proxy", root, new Vector3(0f, height * 0.5f, 0f), new Vector3(12f, height, 8f), fallback);
                return null;
            }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            instance.transform.SetParent(root, false);
            // 맵 프로젝트는 기본 렌더링이라 재질을 그쪽 것으로 바꿔 끼운다(URP에서는 아무것도 하지 않는다).
            UseBuiltInMaterials(instance);
            // 보스의 바탕색이 짙어 기본 렌더링의 흐린 하늘 아래에서 검게 뭉개진다. 금속성을 낮추고 바탕색을 올린다.
            if (BuiltIn)
                foreach (var material in instance.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null).Distinct())
                {
                    material.SetFloat("_Metallic", 0.1f);
                    material.SetTexture("_MetallicGlossMap", null);
                    material.DisableKeyword("_METALLICGLOSSMAP");
                    material.SetFloat("_Glossiness", 0.35f);
                    material.color = Color.white * BossBrightness;
                    EditorUtility.SetDirty(material);
                }
            foreach (var skin in instance.GetComponentsInChildren<SkinnedMeshRenderer>()) skin.updateWhenOffscreen = true;
            if (MeasureHeight(instance, out float min, out float max))
            {
                float scale = height / (max - min);
                instance.transform.localScale = Vector3.one * scale;
                instance.transform.localPosition = new Vector3(0f, -min * scale, 0f);
                Debug.Log($"{LogPrefix} BOSS_FIT 원래 높이 {max - min:F2} → {height} (배율 {scale:F3})");
            }

            var all = instance.GetComponentsInChildren<Transform>(true);
            // 대검은 보스의 오른손(로봇이 볼 때 왼쪽). 방패는 없다. 왼팔은 자세만 잡는다.
            if (!BossArm(all, "r", out var swordArm) || !BossArm(all, "l", out var shieldArm))
            {
                Debug.LogWarning($"{LogPrefix} 보스 팔 뼈를 찾지 못해 팔 자세는 잡지 않습니다.");
                return null;
            }
            var steel = Lit("BossBlade", new Color(0.55f, 0.57f, 0.6f));
            steel.SetFloat("_Metallic", 0.8f);
            steel.SetFloat("_Smoothness", 0.6f);
            var plate = Lit("BossHilt", new Color(0.16f, 0.2f, 0.14f));
            var edge = Unlit("BossEdge", new Color(0.6f, 1f, 0.3f));

            // 대검: 만든 모델(Art/BossMecha/Sword, 출처.md)이 있으면 그것을, 없으면 임시 판자를 쓴다.
            var sword = new GameObject("Boss sword").transform;
            sword.SetParent(root, false);
            if (!BossSwordModel(sword))
            {
                sword.name = "Boss sword (임시)";
                Box("Blade", sword, new Vector3(0f, 0f, 1f), new Vector3(0.6f, 3.4f, BossSwordLength - 2f), steel);
                Box("Blade edge", sword, new Vector3(0f, 1.75f, 1f), new Vector3(0.2f, 0.25f, BossSwordLength - 2.5f), edge);
                Box("Crossguard", sword, new Vector3(0f, 0f, -BossSwordLength * 0.5f + 1.5f), new Vector3(1f, 5f, 0.8f), plate);
            }

            var puppet = root.gameObject.AddComponent<BossPuppet>();
            puppet.Bind(swordArm, shieldArm, sword, null, BossSwordLength);
            // 왼팔뚝 아래의 포(모델이 있을 때만). 겨누고 쏘는 동작은 BossMotion.cannon, 규칙은 GruntAttack.Shot과 ChargedShot.
            BossCannon(instance);
            // 던지는 구조물(2026-12-05). 규칙은 GruntAttack.Throw, 날아가는 것은 SkirmishSession.ThrowWreck.
            BossThrown(root);
            // 등 뒤의 불 셋(P2가 옆에서 본다. P1 눈에서는 몸통에 가려야 한다)과 헬기를 노릴 때의 붉은 선.
            var lightMaterial = Unlit("BossBackLight", Color.white);
            var lights = new Renderer[3];
            for (int i = 0; i < lights.Length; i++)
            {
                lights[i] = Shape(PrimitiveType.Sphere, "Back light " + (i + 1), root, new Vector3(0f, height * 0.66f + i * 3f, -11f), Vector3.one * 2.4f, lightMaterial).GetComponent<Renderer>();
                lights[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lights[i].enabled = false;
            }
            var line = new GameObject("Heli aim line").AddComponent<LineRenderer>();
            line.transform.SetParent(root, false);
            line.sharedMaterial = Unlit("BossAimLine", new Color(1f, 0.1f, 0.05f));
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.widthMultiplier = 0.5f;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.enabled = false;
            puppet.BindSignals(lights, line);
            puppet.Show(GruntStep.Idle, GruntAttack.Slam, 0f, new GruntSettings());
            Motion(root, instance, all, swordArm.hand, sword);
            return puppet;
        }

        /// <summary>
        /// 받은 동작 파일(Art/BossMecha/Motions, git에 없음)이 있으면 온몸 동작을 붙인다. 없으면 붙이지 않는다(팔 자세만 남는다).
        /// 어느 파일을 어느 공격에 쓰는지와, 그 동작에서 예고 자세가 잡히는 지점·칼이 닿는 지점을 여기서 정한다.
        /// </summary>
        /// <summary>사람형 동작의 루트 곡선 하나(RootT.x/y/z 등)를 복사해 돌려준다. 없으면 null.</summary>
        static AnimationCurve RootCurve(AnimationClip clip, string property)
        {
            foreach (var b in AnimationUtility.GetCurveBindings(clip))
                if (b.propertyName == property) return new AnimationCurve(AnimationUtility.GetEditorCurve(clip, b).keys);
            return null;
        }

        /// <summary>사람형 동작이 처음부터 끝까지 몸을 얼마나 돌리는가(도, 오른쪽이 +). 루트 회전 곡선(RootQ)에서 읽는다. 읽지 못하면 0.</summary>
        static float RootYaw(AnimationClip clip)
        {
            var bindings = AnimationUtility.GetCurveBindings(clip);
            AnimationCurve Curve(string property)
            {
                foreach (var b in bindings) if (b.propertyName == property) return AnimationUtility.GetEditorCurve(clip, b);
                return null;
            }
            var x = Curve("RootQ.x"); var y = Curve("RootQ.y"); var z = Curve("RootQ.z"); var w = Curve("RootQ.w");
            if (x == null || y == null || z == null || w == null) return 0f;
            Quaternion At(float t) => new Quaternion(x.Evaluate(t), y.Evaluate(t), z.Evaluate(t), w.Evaluate(t));
            return Mathf.DeltaAngle(At(0f).eulerAngles.y, At(clip.length).eulerAngles.y);
        }

        static void Motion(Transform root, GameObject instance, Transform[] all, Transform hand, Transform sword)
        {
            AnimationClip Clip(string name)
            {
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(BossMotionImport.Folder + name + ".fbx"))
                    if (o is AnimationClip c && !c.name.StartsWith("__preview")) return c;
                return null;
            }
            var idle = Clip("GS_idle_1");
            var animator = instance.GetComponent<Animator>();
            var pinky = BossBone(all, "pinky1_base_r");
            var middle = BossBone(all, "middle1_base_r");
            if (idle == null || animator == null || !animator.isHuman || pinky == null || middle == null)
            {
                Debug.LogWarning($"{LogPrefix} 보스 동작 파일이 없어 팔 자세만 씁니다: {BossMotionImport.Folder}");
                return;
            }
            // 걷기 둘 가운데 앞으로 가는 쪽과 뒤로 가는 쪽을 동작의 이동 방향으로 가린다.
            var a = Clip("GS_walk_1");
            var b = Clip("GS_walk_2");
            bool aForward = a != null && (b == null || a.averageSpeed.z >= b.averageSpeed.z);
            var motion = root.gameObject.AddComponent<BossMotion>();
            // 날은 주먹의 엄지 쪽으로 나가고(새끼손가락 뿌리 → 가운뎃손가락 뿌리), 날 선 쪽은 손목에서 손가락 쪽이다.
            var blade = hand.InverseTransformDirection(middle.position - pinky.position).normalized;
            var edge = hand.InverseTransformDirection(middle.position - hand.position).normalized;
            motion.Bind(animator, hand, blade, edge, sword, BossSwordLength);
            // 목과 머리는 모델의 처음 자세에 거의 고정한다(사람의 목 움직임을 그대로 받으면 머리가 몸통 안으로 파묻힌다).
            motion.BindNeck(animator.GetBoneTransform(HumanBodyBones.Neck), animator.GetBoneTransform(HumanBodyBones.Head));
            // 발 고정: 지금(모델의 처음 자세, 발바닥이 땅에 평평하다)의 발 자리와 방향을 기준으로 삼는다.
            motion.feet.Bind(animator, root);
            motion.idle = idle;
            motion.walk = aForward ? a : b;
            motion.walkBack = aForward ? b : a;
            // 발: 보스가 실제로 움직이는 방향과 빠르기에 맞춘다. 빠르기는 동작 파일에서 읽는다(BossMotionCheck와 같은 값).
            motion.walkSpeed = motion.walk != null ? Mathf.Abs(motion.walk.averageSpeed.z) : 1f;
            motion.walkBackSpeed = motion.walkBack != null ? Mathf.Abs(motion.walkBack.averageSpeed.z) : 1f;
            // 옆걸음 넷 가운데 느린 둘(GS_strafe_1 왼쪽 1.20, GS_strafe_2 오른쪽 1.29)을 쓴다. 빠른 둘은 뛰는 옆걸음이다.
            var s1 = Clip("GS_strafe_1");
            var s2 = Clip("GS_strafe_2");
            if (s1 != null && s2 != null)
            {
                bool firstIsLeft = s1.averageSpeed.x < s2.averageSpeed.x;
                motion.strafeLeft = firstIsLeft ? s1 : s2;
                motion.strafeRight = firstIsLeft ? s2 : s1;
                motion.strafeLeftSpeed = Mathf.Abs(motion.strafeLeft.averageSpeed.x);
                motion.strafeRightSpeed = Mathf.Abs(motion.strafeRight.averageSpeed.x);
            }
            // 2026-12-13 이동 찍기(BOSS_STRIP=move, fight, 발 고정을 푼 채): 땅을 딛는 발이 몸에 대해 뒤로 가는 빠르기(= 게임 속 보폭의 빠르기)를 재 보니
            // 동작 파일의 평균 빠르기 × humanScale과 달랐다: 앞으로 걷기 1.27배, 뒤로 걷기 1.28배, 왼쪽 옆걸음 0.63배, 오른쪽 옆걸음 0.93배, 달리기 0.79배(아래).
            // 보스 몸으로 옮겨 튼 다리 길이와 동작마다의 걸음 모양이 달라서다. 틀린 채로는 딛는 발이 땅에서 초당 2~5m(옆걸음은 14~20m) 미끄러졌다.
            // 이제 걷는 동안에도 발을 묶지만(BossMotion.lockWhileWalking), 보폭이 맞아야 들린 발이 묶인 자리에서 동작 자리로 크게 건너뛰지 않는다.
            motion.walkSpeed *= 1.27f; motion.walkBackSpeed *= 1.28f;
            motion.strafeLeftSpeed *= 0.63f; motion.strafeRightSpeed *= 0.93f;
            // 동작 파일 속 사람의 키는 약 1.8m다.
            motion.humanScale = BossHeightForMotion / 1.8f;
            // 튕겨났을 때: 대검이 위로 젖혀지는 동작을 쓴다. GS_impact_2 는 멈춰 있는 지점에서 칼끝이 로봇의 조종석 높이(앞 25m, 높이 30~38m)에 와서
            // P1의 얼굴 앞을 가렸다. GS_impact_5 는 칼끝이 보스 머리 위(앞 1~3m, 높이 48m)로 간다(Tools/cascadeur/probe_blade.py로 잰 값).
            motion.stagger = Clip("GS_impact_5") ?? Clip("GS_impact_2");
            var d1 = Clip("GS_death_1");
            var d2 = Clip("GS_death_2");
            // 쓰러짐(2026-12-05): 마무리의 일격을 맞으면 대검을 짚고 주저앉았다가(자세 무너짐 동작), 쓰러질 때 GS_death_2의 무릎 꿇고 대검을 세워 짚은 지점(0.5)에서
            // 앞으로 엎어진다. 쓰러질 때 15m 밀려나서 엎어진 머리는 로봇 앞 7m쯤에 떨어진다. 몸이 커서 사람의 절반 빠르기로 넘어간다.
            // 무릎 꿇기 동작이 없으면 예전처럼 둘 가운데 뒤로 넘어가는 쪽을 처음부터 쓴다.
            // 2026-12-05 선우: "격파당하는 순간은 엄청 강한 펀치다. 펑 맞고 뒤로 밀리면서 주춤주춤 뒷걸음치다 그대로 쓰러지는". Mixamo의 Standing React Death Backward(MX_react_death_backward):
            // 맞고 움츠렸다가 팔이 튀어 오르고, 뒤로 비틀비틀 몇 걸음 물러나다 등으로 쓰러진다(3.6초, 사람 크기로 뒤로 1.1m = 보스 크기 21m).
            // 일격을 맞는 순간부터 틀고, 동작의 루트 이동만큼 몸을 옮긴다. 몸이 커서 사람의 0.6배 빠르기로.
            // 막 전환(2026-12-05): 포효는 Mixamo의 Roar(상체를 젖혔다가 다리를 벌리고 두 팔을 펼쳐 포효), 힘겨루기는 Meshy의 MS_clash_press(다리를 버티고 대검을 앞에 대고 민다).
            motion.roar = Clip("MX_roar") ?? Clip("MS_roar");
            // 포의 과부하(2026-12-05): 터지면 배를 맞은 듯 몸을 꺾고 비틀거린다(MX_big_stomach_hit). 막 전환에서는 포효 대신 망가진 포를 왼팔로 떨쳐 내던진다
            // (MS_throw의 0.35~0.62: 왼팔을 뒤로 젖혔다가 머리 위로 휘둘러 앞으로. 0.55에서 손을 떠난다).
            motion.burstHit = Clip("MX_big_stomach_hit");
            motion.shed = Clip("MS_throw");
            motion.clash = Clip("MS_clash_press");
            var fall = Clip("MX_react_death_backward");
            var travel = fall != null ? RootCurve(fall, "RootT.z") : null;
            if (fall != null && travel != null)
            {
                motion.death = fall; motion.deathFrom = 0f; motion.deathSpeed = 0.6f; motion.deathOnBlow = true; motion.deathTravel = travel;
                Debug.Log($"{LogPrefix} BOSS_MOTION 쓰러짐 {fall.name}: 뒤로 {(travel.Evaluate(fall.length) - travel.Evaluate(0f)) * motion.humanScale:0.0}m");
            }
            else if (d2 != null && Clip("GS_crouching_4") != null) { motion.death = d2; motion.deathFrom = 0.5f; motion.deathSpeed = 0.5f; }
            else motion.death = d1 != null && (d2 == null || d1.averageSpeed.z <= d2.averageSpeed.z) ? d1 : d2;
            motion.staggerHold = 0.55f;
            // 쳐내짐(2026-12-08): 딱 맞춰 막으면 대검이 들어오던 쪽의 반대로 튕겨 나간다. Meshy로 만든 넷(MS_parried_*)에서 튕기는 토막만 쓴다.
            // 닿는 순간 대검 끝이 움직이던 쪽의 반대에 가장 가까운 것을 고른다(BossMotion.PickParry). 지점은 BossMotionBlade로 잰 값(키 35m 기준, Logs/parried-blade.txt):
            //   side3: 0.10에 앞 오른쪽 아래(높이 18)에서 막혀 0.10~0.20에 오른쪽 위로 튕기고(16, 17), 0.25~0.45에 오른쪽 뒤에 벌어져 있다가 0.47부터 0.85까지 돌아온다. 발 제자리.
            //   left : 0.14에 앞 오른쪽 아래에서 막혀 0.15~0.30에 머리 위를 넘어 왼쪽 어깨 뒤로 튕기고(-44, 36. 끝 빠르기 364m/s), 0.55부터 0.90까지 돌아온다.
            //   up   : 0.12에 앞 오른쪽에서 막혀 0.125~0.20에 위로 튕긴다(8, 20). 0.24부터는 뒤로 여러 걸음 물러나서(엉덩이 22m) 0.225까지만 쓰고, 틈이 끝나면 다음 동작으로 넘어간다.
            //   down : 0.33에 왼쪽 위에서 내려오다 막혀 0.33~0.45에 왼쪽 아래로 처박히고(-10, -22) 윗몸이 숙여졌다가 0.62부터 0.90까지 일어선다.
            // side2는 끝에 몸이 옆으로 돌아가서 쓰지 않는다. 찌르기처럼 앞으로만 들어온 것은 첫째(side3)를 쓴다.
            var parries = new List<BossMotion.Parry>();
            void AddParry(string name, Vector2 toward, float from, float open, float back, float end)
            {
                var clip = Clip(name);
                if (clip != null) parries.Add(new BossMotion.Parry { clip = clip, toward = toward, from = from, open = open, back = back, end = end });
            }
            AddParry("MS_parried_side3", new Vector2(16f, 17f), 0.10f, 0.22f, 0.47f, 0.85f);
            AddParry("MS_parried_left", new Vector2(-44f, 36f), 0.14f, 0.30f, 0.55f, 0.90f);
            AddParry("MS_parried_up", new Vector2(8f, 20f), 0.12f, 0.20f, 0.225f, 0.225f);
            AddParry("MS_parried_down", new Vector2(-10f, -22f), 0.33f, 0.45f, 0.62f, 0.90f);
            // 2026-12-12(반응 동작을 찍어 보니): up은 튕긴 뒤가 뒷걸음이라 0.225에서 틈 내내(3초) 굳고, 그 자세에서 오른팔이 머리를 가로질렀다.
            // 위로 튕긴 뒤(0.20)는 side3의 오른쪽 위로 벌어진 자리(0.22)로 0.45초에 걸쳐 넘어가 거기서 버티다 되돌아온다(BossMotion.Parry.then).
            // 내려치기는 늘 up이 골라져서, 들어맞는 정도가 비슷한 side3와 번갈아 쓴다(BossMotion.parryNear).
            int side3At = parries.FindIndex(x => x.clip.name == "MS_parried_side3");
            foreach (var up in parries) if (up.clip.name == "MS_parried_up") up.then = side3At;
            motion.parries = parries.ToArray();
            // 줄 파일(2026-12-09): 팀원이 줄 1~6을 한 동작으로 이어 만든 ST_1~6과 그 프레임 표(Motions/프레임-표.csv). 있으면 일격마다 그 토막을 튼다(BossMotionChains).
            motion.chains = BossMotionChains.Load(Clip);
            // 틈 밖에서 맞았을 때: 대검을 가슴 높이로 가로로 들어 받는다(GS_blocking_1, 끝 자세에서 날이 옆으로 눕는다. 측정값으로 확인).
            motion.block = Clip("GS_blocking_1");
            // 줄의 시작 자세(2026-12-10, 기획 5절: 시작 자세로 어느 줄인지 알아본다). 줄을 고른 뒤 첫 일격을 들기 전 서 있는 동안 튼다(BossMotion.Stance).
            // 하단(방패 깨기) = MS_stance_low: 대검을 넘겨 오른쪽 뒤 땅에 끝을 내려놓고 다리를 넓게 벌려 낮게 앉는다(0.225에 자세가 잡히고 0.60까지 그대로, 출처-Meshy.md).
            // 상단(난무) = AC_stance_high: 대검을 머리 위로 크게 한 바퀴 돌리고 오른 어깨 위로 높이 세운다(0.50에 가장 높이, 출처-AICloud.md). 포효는 넣지 않는다(12-05 선우).
            // 몸을 틂(쓸어 마무리) = GS_blocking_1(Mixamo "Standing To Block"): 선 자세에서 몸을 옆으로 크게 틀어 대검을 머리 위에 가로로 들고 낮게 버틴다
            // (0.6에 다 틀고 끝까지 엉덩이가 내려간다. 틈 밖에서 맞아 막아 낼 때와 같은 동작이다).
            // 2026-12-11 선우: 패턴 초반에 칼을 현란하게 휘두르는 것을 살짝 줄인다. 하단은 칼을 넘겨 올리는 앞부분(0~0.07, 칼이 130도 돎)을,
            // 상단은 머리 둘레로 크게 처음 한 번 휘두르는 것(0~0.15, 200도쯤)을 건너뛰고 start부터 튼다(BossMotion.Stance).
            if (Clip("GS_blocking_1") != null)
                motion.stanceTwist = new BossMotion.Move { clip = Clip("GS_blocking_1"), ready = 0.95f, holdUntil = 1f, holdSpeed = 0.2f };
            // 2026-12-13(칼이 몸을 지나가는지 전체 조사): MS_stance_low는 칼끝을 왼쪽 앞 땅에 대면서 칼날이 오른허벅지를 지나갔다. 오른팔을 어깨에서 15도 바깥으로 벌리고
            // 손목을 세로축으로 -75도 돌려 칼끝을 오른쪽 앞 땅에 댄다(15~21장에 들어가 60~75장에 풀림). AC_stance_high는 머리 위로 칼을 돌리는 동안 칼날이 머리를 지나가
            // 17~31장은 칼끝을 앞으로 돌리고(세로축 -50도), 25~37장과 35~51장은 칼날을 들었다(40도, 20도). blender-rotate-chain.py, docs/tools/동작-도구.md 4절.
            if (Clip("MS_stance_low") != null)
                motion.stanceLow = new BossMotion.Move { clip = Clip("MS_stance_low"), start = 0.07f, ready = 0.225f, holdUntil = 0.60f, holdSpeed = 1f };
            if (Clip("AC_stance_high") != null)
                motion.stanceHigh = new BossMotion.Move { clip = Clip("AC_stance_high"), start = 0.15f, ready = 0.50f, holdUntil = 0.55f, holdSpeed = 0.3f };
            // 근접 낱 동작(내려치기, 가로 베기, 반대쪽 가로 베기, 낮은 자세 베기)은 팀원이 다듬어 AN_*로 낸다(team-handoff-20261204/동작-다듬기 의뢰서).
            // 그때까지는 의뢰서가 정한 재료를 그대로, 의뢰서와 같은 공격에 쓴다(팀원이 만드는 것은 바꾸지 않는다, 2026-12-05 선우).
            // 막는 쪽은 이 동작들에서 칼이 들어오는 쪽에 맞춘다(GruntDuel.IncomingSide).
            // 팀원 A가 낸 것(2026-12-09)이 동작 폴더에 있으면 그것을 쓴다. 지점은 팀원 표의 프레임(1부터)을 BossMotionBlade로 확인한 값(Logs/an-blade.txt).
            // 내려치기 = AN_slam(80장): 머리 위로 든 채 0.4초 버티고(36번, 0.443), 칼끝이 앞 30m 아래까지 내려온다(45번, 0.557).
            // 없으면 재료 GS_attack_1: 대검을 어깨 위로 넘겨 머리 위에 들고(0.575) 거의 정수리에서 앞으로 내려친다(0.85에 칼끝이 앞 17m, 높이 41m).
            motion.slam = Clip("AN_slam") != null
                ? new BossMotion.Move { clip = Clip("AN_slam"), ready = 0.443f, hit = 0.557f }
                : new BossMotion.Move { clip = Clip("GS_attack_1"), ready = 0.575f, hit = 0.85f };
            // 가로 베기 = AN_swing(63장): 대검을 오른어깨 뒤로 뺀 자세(26번, 0.403)에서 로봇의 왼쪽으로 들어와 칼끝이 앞 가운데 36m를 지난다(35번, 0.548).
            // 팀원 표의 닿는 순간 30은 칼끝이 아직 보스 등 뒤라(앞 -10m) 잰 값을 쓴다.
            // 없으면 재료 GS_slash_1: 오른어깨 위로 높이 들었다가(0.44) 비스듬히 내려 앞을 가른다(0.53에 칼끝이 앞 39m). 로봇의 왼쪽에서 들어온다.
            motion.swing = Clip("AN_swing") != null
                ? new BossMotion.Move { clip = Clip("AN_swing"), ready = 0.403f, hit = 0.548f }
                : new BossMotion.Move { clip = Clip("GS_slash_1"), ready = 0.44f, hit = 0.53f };
            // 반대쪽 가로 베기 = AN_swing2(75장, 팀원 B, 2026-12-10): 두 손으로 천천히 준비해(39번, 0.514) 한 손으로 로봇의 오른쪽에서 들어온다
            // (49번, 0.649: 칼끝이 로봇 자리 앞 24m의 오른쪽을 지난다. Logs/b-blade.txt). 앞 가운데에 왔을 때는 칼끝이 앞 14m까지만 나온다.
            // 없으면 재료 GS_slash_3: 높이 들었다가 몸을 낮추며 로봇의 오른쪽에서 넓게 쓴다(0.52에 칼끝이 앞 45m를 지난다).
            // 반대쪽 가로 베기를 들고 버티는 자세(AN_swing2 17~43장, ST_5 둘째 48~74장, ST_6 넷째 108~134장)는 오른손이 머리 왼쪽에 있고 칼날이 오른쪽으로 수평으로 뻗어
            // 1.1초 동안 이마 높이로 머리를 지나갔다(2026-12-13). 손목에서 칼날을 65도 들어 머리 왼쪽에 칼을 세운다. 버틴 뒤 원본도 칼이 위로 섰다가 왼쪽으로 넘어가며 휘두른다.
            motion.backhand = Clip("AN_swing2") != null
                ? new BossMotion.Move { clip = Clip("AN_swing2"), ready = 0.514f, hit = 0.649f }
                : new BossMotion.Move { clip = Clip("GS_slash_3"), ready = 0.36f, hit = 0.52f };
            // 돌아서며 가로 베기(모아 돌진의 끝, 의뢰서에 없음) = GS_slash_4의 앞 토막: 몸을 틀어 든 자세(0.28)에서 한 바퀴 돌며 로봇의 오른쪽에서 수평으로(0.44). 뒤의 내리찍기는 쓰지 않는다.
            // 2026-12-12(패턴 7~10, 회전 베기와 같은 기준): 오른손이 얼굴 앞으로(머리 가운데에서 4.6m) 지나가던 7~21장에 오른팔 20도·아래팔 30도를 내렸고,
            // 3~24장을 천천히 감다가 빨라지게 다시 채웠다. 닿는 24장은 그대로다. 걸음은 넣지 않았다(아래 Steps의 설명). 값은 docs/tools/동작-도구.md 4절.
            motion.turnCut = new BossMotion.Move { clip = Clip("GS_slash_4"), ready = 0.28f, hit = 0.44f, end = 0.5f };
            // 낮은 자세 베기 = GS_slash_5: 낮춘 자세에서 대검을 아래로 끌어 모았다가(0.2) 아래에서 비스듬히 올려 벤다(0.36에 칼끝이 앞 39m, 높이 37m. 로봇의 왼쪽에서 들어온다).
            motion.lowCut = new BossMotion.Move { clip = Clip("GS_slash_5"), ready = 0.2f, hit = 0.36f };
            // 자세 무너짐: 낮은 자세에서 대검을 땅에 짚고 주저앉고(GS_crouching_4), 짚은 채 버티고(5), 낮은 자세로 일어선다(6). 꿇은 채 맞으면 GS_impact_4.
            motion.kneel = Clip("GS_crouching_4");
            motion.kneelHold = Clip("GS_crouching_5");
            motion.kneelRise = Clip("GS_crouching_6");
            // 팀원 A가 낸 것(2026-12-09)이 있으면: 서 있기에서 대검을 짚고 무릎 꿇기까지 한 동작(AN_break, 1.83초)과 꿇은 자세에서 무겁게 일어서기(AN_break_rise, 2.03초).
            // 둘 다 무거운 빠르기로 만들어져 원래 빠르기로 튼다. 꿇은 채 버티는 동안은 AN_break의 끝 자세(= AN_break_rise의 첫 자세)에 머문다(다른 동작으로 섞였다 돌아오지 않게).
            // 무너짐 틈(GruntSpec.postureStagger)은 둘을 다 틀고 1초쯤 버티도록 5초다.
            if (Clip("AN_break") != null && Clip("AN_break_rise") != null)
            {
                motion.kneel = Clip("AN_break");
                motion.kneelHold = null;
                motion.kneelRise = Clip("AN_break_rise");
                motion.kneelSpeed = 1f; motion.kneelRiseSpeed = 1f;
            }
            // 꿇은 채 맞기(GS_impact_4)는 꿇은 자세가 AN_break와 달라 섞을 때 다리가 6m 엇갈리고 칼끝이 한 틱 43m 건너뛰었다(2026-12-12).
            // AN_break를 쓰면 꿇기 동작의 끝을 거꾸로 틀었다 다시 틀어 맞은 몸이 들렸다 내려앉게 한다(BossMotion.kneelFlinch).
            motion.hitKneel = motion.kneel != null && motion.kneel.name == "AN_break" ? null : Clip("GS_impact_4");
            // 튕겨나 있는 동안 맞을 때: 배를 맞은 듯 굽혔다 펴기(GS_impact_2), 가슴을 맞은 듯 팔이 벌어지기(GS_impact_3)를 번갈아.
            motion.hitStand = new[] { Clip("GS_impact_2"), Clip("GS_impact_3") }.Where(c => c != null).ToArray();
            // 달리기: 빠르게 다가올 때(달려들기 16m/s) 앞으로 달리기(GS_run_2), 포를 쏘러 크게 물러날 때(14m/s) 빠른 뒷걸음(GS_run_1). 빠르기는 동작 파일에서 읽는다.
            motion.run = Clip("GS_run_2");
            motion.runBack = Clip("GS_run_1");
            if (motion.run != null) motion.runSpeed = Mathf.Abs(motion.run.averageSpeed.z) * 0.79f;   // 게임 속 보폭(위 걷기와 같이 잰 값)
            if (motion.runBack != null) motion.runBackSpeed = Mathf.Abs(motion.runBack.averageSpeed.z);
            // 제자리 돌기: 도는 쪽과 빠르기는 동작의 루트 회전에서 잰다(BossMotionImport가 이 둘만 도는 것을 자세에 넣지 않는다).
            foreach (var turn in new[] { Clip("GS_turn_1"), Clip("GS_turn_2") })
            {
                if (turn == null) continue;
                float yaw = RootYaw(turn);
                if (Mathf.Abs(yaw) < 20f) { Debug.LogWarning($"{LogPrefix} BOSS_MOTION 돌기 {turn.name}의 도는 각도를 읽지 못함({yaw:0}도). 쓰지 않는다."); continue; }
                if (yaw > 0f) { motion.turnRight = turn; motion.turnRightRate = yaw / turn.length; }
                else { motion.turnLeft = turn; motion.turnLeftRate = -yaw / turn.length; }
                Debug.Log($"{LogPrefix} BOSS_MOTION 돌기 {turn.name}: {yaw:0}도, {Mathf.Abs(yaw) / turn.length:0}도/초");
            }
            // 큰 내려베기와 마무리의 마지막 내려베기: 대검을 머리 위로 곧게 치켜들고 버티다가 앞의 땅까지 내리친다(GS_casting_1).
            // 날의 방향을 프레임마다 재서 고른 것이다(Tools/cascadeur/probe_blade.py): 20~40프레임에 팔이 머리 위, 72프레임에 앞으로 내려와 있다.
            var overhead = Clip("GS_casting_1");
            motion.bigSlam = overhead != null
                ? new BossMotion.Move { clip = overhead, ready = 0.15f, hit = 0.5f, holdUntil = 0.3f, holdSpeed = 0.25f }
                : motion.slam;
            motion.thrust = new BossMotion.Move { clip = Clip("GS_attack_1"), ready = 0.12f, hit = 0.33f };
            // 1인 보스의 공격(2026-12-04). 지점은 BossMotionBlade로 잰 값(Logs/boss-blade.txt)이다.
            // 발차기 = AN_kick(78장, 팀원 A): 무릎을 당겨 들고(24번, 0.299) 오른발을 앞으로 뻗는다(32번, 0.403. 발끝이 앞 16m, 높이 14m).
            // 2026-12-09 닿음 조사(BOSS_STRIP=contacts): 22m 앞 로봇에 여섯 번 다 닿지 않았다(헛침). 팀원 원본 GS_kick_1은 발끝이 앞 26m까지 나갔다.
            // 2026-12-11 고침(선우와 정함, Blender로 AN_kick과 ST_2 첫째에 같은 값): 디딤발(왼발)을 앞으로 6.5m 반걸음 내디디고(2~12장) 몸이 4m 따라 나가며,
            // 차는 다리를 53도 더 들어 로봇 가슴 높이로 차고(Foot IK, BossMotion.HasSteps) 상체를 8도 덜 젖히고 대검 든 팔을 들어 올린다. 다리가 펴지는 구간을 늘여 무릎이 굽은 채 닿고(34장, 무릎 55~69도)
            // 골반을 밀어 넣으며 펴서 0.2초 동안 밀고 들어간다(40장). 처음 고친 판은 디딤발이 그대로라 다리가 너무 벌어져 끝으로만 닿았다(선우).
            // 게임 속 발목은 Blender에서 잰 것보다 4m쯤 짧게 나가서, 방패를 든 로봇(방패팔이 앞 18.5~20m, 높이 23m)에는 33~34장에 닿는다(BOSS_FEET_LOG).
            // 골반 이동이 게임에서 지워지지 않게 두 파일만 앞뒤 이동을 자세에 넣는다(BossMotionImport.BakeTravel). 디딤발 걸음은 아래 Steps 구간에서 발 고정이 따른다.
            // 없으면 재료 GS_kick_1: 오른발이 0.25에서 뜨기 시작해 0.45에 머리 높이(37m)까지 올라간다.
            motion.kick = Clip("AN_kick") != null
                ? new BossMotion.Move { clip = Clip("AN_kick"), ready = 0.299f, hit = 0.429f }
                : new BossMotion.Move { clip = Clip("GS_kick_1"), ready = 0.25f, hit = 0.44f };
            // 회전 베기 = AN_spin(64장, 팀원 B, 2026-12-10): 대검을 든 채 서 있다가(19번까지, 0.286) 한 바퀴 돌아 칼끝이 앞 34m를 높이 23으로
            // 로봇의 왼쪽에서 가로지른다(59번, 0.921). 도는 앞부분(19~48번)을 회전 베기의 멈춤(sweepHold 1.1초)에 고르게 틀고,
            // 마지막 휘두름(48~59번)을 내려치는 시간(0.3초)에 고르게 이어 튼다. 내려치는 시간에 한 바퀴를 몰아 틀면 세 배 넘게 빨리 돈다.
            // 2026-12-11 선우(걸음이 잰걸음이고 모멘텀이 없다, 가속하는 느낌이 있어야 한다): 동작 파일의 19~59장을 천천히 시작해 빨라지게 다시 채웠고(Blender RETIME),
            // 세 걸음(오른발을 몸 아래로 들여 딛어 축으로 삼고, 왼발을 날린 채 돌다가 디뎌 버티고, 오른발을 내디뎌 멈춤)을 넣었다. 멈춤의 끝을 52 → 48번으로 당겨
            // 내려치는 0.3초가 빨라진 끝부분을 이어 받는다(멈춤 끝에서 초당 26장 → 내려치기 38장). holdSpeed는 멈춤을 고르게 채우는 것보다 느리게(0.7):
            // 제 빠르기(1)로 두면 멈춤이 끝나기 0.1초 전에 48번에 닿아 멈칫했다.
            // 벤 자세로 끝나 서 있기로 섞여 돌아간다. 패턴 5의 셋째는 ST_5 속 같은 동작을 쓰고, 이것은 난무의 끝이 회전 베기로 갈릴 때 나온다.
            // 없으면: 대검을 높이 들었다가(0.15) 왼쪽 끝(0.45)에서 오른쪽 끝(0.55)까지 넓게 쓸어 낸다(GS_slash_3, 제자리 동작).
            // 몸을 한 바퀴 돌리는 GS_high_spin_attack_1 은 가운데 토막만 쓰면 넘어가는 순간 몸통이 130도쯤 홱 돌았다(기록: 초당 2950도). 쓰지 않는다.
            motion.sweep = Clip("AN_spin") != null
                ? new BossMotion.Move { clip = Clip("AN_spin"), ready = 0.286f, holdUntil = 0.746f, holdSpeed = 0.7f, hit = 0.921f }
                : new BossMotion.Move { clip = Clip("GS_slash_3"), ready = 0.36f, hit = 0.55f };
            // 뛰어 내려찍기(2026-12-12): Mixamo GS_jump_attack_1은 몸이 두 바퀴(723도) 돌며 77m를 가는 동작이라 게임에서 한 바퀴 넘게(462도) 돌아 등을 보이고
            // 발이 12~16m 미끄러졌다. 내려치기(AN_slam, 칼과 윗몸)에 제자리 뛰기(GS_jump_2)의 골반과 다리를 이은 AN_jumpslam을 쓴다(Tools/blender-splice.py, 80장):
            // 칼을 들며 웅크리고(29장, 0.354에서 버팀), 박차고 떠서(33~41장, 발이 13m 뜸) 내려앉는 45장(0.557)에 칼이 닿고, 웅크렸다가 일어선다(58~76장).
            // 뜨고 떨어지는 빠르기가 동작에 있어 내려치는 구간을 고르게 튼다(even). 없으면 예전 것.
            motion.jumpSlam = Clip("AN_jumpslam") != null
                ? new BossMotion.Move { clip = Clip("AN_jumpslam"), ready = 0.354f, hit = 0.557f, even = true }
                : new BossMotion.Move { clip = Clip("GS_jump_attack_1"), ready = 0.3f, hit = 0.56f };
            // 패턴 2의 진입은 어깨를 감은 뒤 한 걸음에 가로로 벤다.
            motion.slide = BossMotion.EntryCut(motion.swing);
            // 모아 돌진(2026-12-05): Meshy로 만들고 오른손목을 돌려 둔 MS_thrust. 잰 값(Logs/boss-blade.txt, 키 35m 기준):
            // 0~0.10 대검을 오른어깨 위로 든 채 서 있고(칼끝 높이 45, 앞 10), 0.15부터 내디디며 0.275에 칼끝이 가장 빠르고(초당 210m),
            // 0.40에 다 내뻗는다(칼끝 높이 32, 엉덩이에서 앞으로 34). 0.72까지 그대로 버티다가 거둔다.
            // 모으는 동안에는 0.10에서 0.17까지(내디디기 직전) 아주 천천히 이어 튼다.
            if (Clip("MS_thrust") != null)
                motion.rush = new BossMotion.Move { clip = Clip("MS_thrust"), ready = 0.10f, hit = 0.40f, holdUntil = 0.17f, holdSpeed = 0.05f };
            // 2026-12-12 선우(돌진이 어색하다, 발도 안 움직이고 칼 쥐는 것도 어색하다): 다 내뻗은 자세(0.40~0.72)에서 칼이 머리 높이에서 왼쪽 앞으로 32도 비껴
            // 머리 위에 가로로 얹힌 것처럼 보여 오른손목을 세로축으로 32도 돌렸다(18~78장, blender-rotate-chain.py AXIS=yaw). 나아가는 동안은 앞으로 달리기를 튼다(BossMotion.rushRunShare).
            // 모으기(2026-12-10, 기획 7절 10번: 몸을 낮추고 추진기를 모은다) = GS_crouching_1(Mixamo "Stand To Crouch"): 대검을 오른어깨 쪽에 든 채
            // 엉덩이가 24m에서 12m까지 낮게 웅크린다(0.95에 다 웅크림, Logs/new-blade.txt). 내지르는 순간 MS_thrust의 다 든 자리로 넘어간다.
            // 2026-12-12: 웅크린 동안 대검이 얼굴 앞을 지나 머리에 1m 파고들어(칼과 머리 사이 4.0m) 칼끝을 보스의 오른쪽 바깥으로 40도 눕혔다(오른손, 4~14장에 들어감, 칼과 머리 8m 넘게).
            // 앞으로 눕힌 첫 판은 앞으로 겨눈 왼팔(빌린 자세)과 포를 칼이 지나갔다.
            if (Clip("GS_crouching_1") != null)
                motion.rushCharge = new BossMotion.Move { clip = Clip("GS_crouching_1"), ready = 0.95f, holdUntil = 1f, holdSpeed = 0.2f };
            // 헛침(2026-12-10, 기획 9절) = MS_ground_strike의 뒤쪽: 대검이 땅에 박힌 자리(0.35)에서 가장 깊이 주저앉고(0.56),
            // 버티며 당기다가(0.65부터) 뽑아 일어선다(0.95). 회전 베기·뛰어 내려찍기를 헛쳐 열린 틈 동안 튼다(BossMotion.whiffStuck).
            // 한 손(2026-12-10 선우: 기본틀은 한 손으로): 대검은 오른손만 쥐고, 왼팔(포)은 다른 동작의 왼팔을 빌려 관성으로 흔든다.
            // 예전 두 손 판은 BOSS_TWO_HAND=1로 찍어 볼 수 있다.
            // 왼팔은 박자마다 검과 반대로(2026-12-11 선우와 정함, 잰 값은 Logs/arm-poses.txt):
            //  대기 = MS_pommel 10장(0.15): 팔꿈치 80도쯤, 손이 허리 앞, 포구가 앞을 약간 아래로. GS_idle_5의 33장(팔꿈치 19도, 포구가 바로 아래)은 축 늘어져 보였다.
            //  들 때·발차기 = MS_cannon_fire 9~11장(0.136~0.17): 포를 어깨 높이에서 정면으로 겨눔(팔꿈치 37도). 드는 동안은 절반만, 포가 무거우니 8할.
            //    처음 고른 spell_cast_1 11~15장(팔을 곧게 앞으로)은 재는 도구로는 앞을 향했는데 게임 화면에서는 옆으로 수평으로 뻗어 T자처럼 보였다(12-11 선우와 발차기를 볼 때).
            //  가로 베기 = MS_pommel 15~25장(0.24~0.41): 팔꿈치 115도로 접어 손을 가슴 높이 몸 옆(앞뒤 +4 → -3m)으로 당김. 원래 이 동작도 오른손으로 크게 가로로 쓸 때 왼팔이 이렇게 한다.
            //  내려치기·반대쪽 가로 베기·찌르기 = MS_upslash2 23~35장(0.30~0.46): 팔을 펴 손을 엉덩이 높이에서 몸 뒤(-9 → -13m)로 당김. 7할.
            motion.freeArm = Clip("MS_pommel");
            motion.freeArmFrom = motion.freeArmTo = 0.15f;
            motion.armReach = new BossMotion.ArmPose { clip = Clip("MS_cannon_fire"), from = 0.136f, to = 0.17f, weight = 0.8f };
            motion.armTuck = new BossMotion.ArmPose { clip = Clip("MS_pommel"), from = 0.24f, to = 0.41f, weight = 1f };
            motion.armPull = new BossMotion.ArmPose { clip = Clip("MS_upslash2"), from = 0.30f, to = 0.46f, weight = 0.7f };
            motion.freeLeftArm = motion.freeArm != null;
            // 걸음을 넣은 구간(2026-12-11 선우: 발을 붙이라는 것은 발바닥이 땅과 수평이라는 뜻이지 못 움직이게가 아니다. Blender로 넣음, docs/tools/동작-도구.md):
            //  발차기(AN_kick, ST_2 첫째): 디딤발(왼발)을 2~12장에 앞으로 6.5m 반걸음 내디뎌, 무릎이 굽은 채 닿고(34장) 펴며 밀어 넣는다(40장). 56~68장에 제자리로.
            //  내려치기: 들면서(10~22장) 오른발을 뒤로 3.8m·바깥으로 0.8m 물려 받치고 친다. 거두며 제자리로(AN_slam 54~68, ST_2 142~156).
            //   패턴 1·3(ST_1, ST_3)은 뒤에 이어지는 가로 베기까지 물린 채 버티다가 줄의 마지막 일격을 거두며 돌아온다(ST_1 92~104, ST_3 186~200).
            // 이 구간에서만 그 발은 발 고정이 동작의 걸음을 따른다(들리면 풀고, 내려놓은 자리에 평평하게 다시 묶는다). 장 번호는 프레임 표처럼 1부터.
            // 구간 밖(팀원 가로 베기 속 왼발 걸음 같은 것)은 예전처럼 디딘 자리에 묶는다: 게임이 몸의 이동을 버려 그대로 따르면 미끄러진다.
            motion.stepWindows = new List<BossMotion.StepWindow>();
            // 반걸음은 옮긴 만큼(서 있기의 오른발은 동작보다 4m 더 뒤라, 동작 속 자리를 그대로 따르면 물러서는 걸음이 제자리걸음이 된다),
            // 차는 발은 동작 자리 그대로(닿는 거리가 동작대로 나오게). 둘 다 땅에 있는 동안은 묶여 있고 들릴 때만 따른다.
            const BossFootLock.Follow No = BossFootLock.Follow.None, Step = BossFootLock.Follow.Relative, Kick = BossFootLock.Follow.Absolute;
            void Steps(string name, int frames, int from, int to, BossFootLock.Follow left, BossFootLock.Follow right, bool pivot = false)
            {
                var c = Clip(name);
                if (c != null) motion.stepWindows.Add(new BossMotion.StepWindow { clip = c, from = (from - 1f) / (frames - 1f), to = (to - 1f) / (frames - 1f), left = left, right = right, pivot = pivot });
            }
            Steps("AN_kick", 78, 1, 72, Step, Kick);
            Steps("ST_2", 168, 1, 72, Step, Kick);
            Steps("ST_2", 168, 97, 158, No, Step);
            Steps("AN_slam", 80, 9, 70, No, Step);
            Steps("ST_1", 117, 9, 24, No, Step);
            Steps("ST_1", 117, 91, 106, No, Step);
            Steps("ST_3", 212, 9, 24, No, Step);
            Steps("ST_3", 212, 185, 202, No, Step);
            // 패턴 6 첫째 내려치기(팀원 B, 2026-12-11 패턴 1~3과 같은 기준으로): 들며 오른발을 뒤로 물려 받친다(Blender). 둘째를 들 때 원본이 오른발을 뒤로 빼므로 그대로 뒤에 둔다.
            // B의 다른 걸음은 따르지 않는다: 원본은 몸이 패턴마다 앞으로 25~50m 나가고 발이 땅을 스치듯(0.3~1m 들어) 옮겨 가서, 모아 베기에서 동작 자리 그대로 따르게 해 보니
            // 두 발이 다 붙어 있던 시간이 74% → 37%, 붙은 채 움직인 거리가 15m → 39m로 나빠졌다.
            Steps("ST_6", 316, 8, 24, No, Step);
            // 회전 베기(AN_spin, 패턴 5 셋째 = ST_5의 같은 동작, 2026-12-11 선우: 돌 때 발이 안 움직이고 빙글빙글 돈다): Blender로 걸음을 넣었다(Tools/blender-rotate-chain.py SPIN).
            //  도는 구간을 천천히 시작해 빨라지게 다시 채우고(RETIME), 오른발을 몸 아래로 들여 딛고(19~33장) 그 발을 축으로 304도를 도는 동안 왼발을 몸 옆에 날린 채 돌다가 디디고(34~56),
            //  오른발을 제자리로 내디딘다(57~64). ST_5는 135장 뒤.
            //  (12-11 처음에는 네 걸음을 고르게 넣었더니 선우: 잰걸음이고 모멘텀이 없다.)
            //  축발은 무게 중심(게임이 제자리에 두는 점)에 대해 같은 자리에 박혀 발 방향만 돈다. 그래서 도는 동안 발을 풀지 않고(pivot), 들린 발은 동작 자리 그대로 따른다
            //  (디디는 자리가 몸 둘레의 정해진 자리라 옮긴 만큼 따르면 서 있기와 동작의 발 너비 차이가 걸음마다 쌓인다). 처음 장(16, ST_5 151)에 왼발이 4m 들려 있다가 2장에 내려오므로 그 뒤부터.
                        Steps("AN_spin", 64, 19, 64, Kick, Kick, true);
            Steps("ST_5", 237, 154, 237, Kick, Kick, true);
            // 돌아서며 가로 베기(GS_slash_4)에는 걸음을 넣지 않았다(2026-12-12): 회전 베기처럼 무게 중심 기준으로 세 걸음을 넣어 보니, Mixamo 뼈대라 보스 몸
            // (골반 관절이 몸 가운데에서 더 멂)에 옮기면 원본에서 박힌 축발이 12m 원을 그렸고, 발 고정으로 축발을 박으면 두 다리가 엇갈렸다(정강이 7m 겹침).
            // 원본 발놀림 그대로 두고 발은 예전처럼 풀어 둔다(BossMotion의 travels).
            if (Clip("MS_ground_strike") != null)
                motion.whiffStuck = new BossMotion.Move { clip = Clip("MS_ground_strike"), start = 0.35f, ready = 0.56f, holdUntil = 0.65f, end = 0.82f };
            // 끝을 0.95 → 0.82(2026-12-12): 0.85~0.95에 오른팔꿈치가 거꾸로 꺾이고 아래팔이 178도 비틀렸다. 남은 일어서기는 서 있기로 천천히 섞여 넘어간다(blendRise).
            // 땅 울림(2026-12-05): 발 구르기 MS_stomp(Meshy). 동작 세션이 잰 값: 0.10~0.30에 오른발이 높이 27m에 떠 있고, 0.44에 디디고, 0.50에 가장 낮게 주저앉고, 0.80에 다 일어선다.
            // 발을 다 든 0.20에서 0.30까지는 버티는 동안 천천히 이어 튼다.
            // 2026-12-05 선우: "다리가 너무 많이 올라갔다. 로봇은 육중하니까 적당히만". MS_stomp는 무릎을 엉덩이보다 36cm 위로 치켜드는 스모식 들기라
            // Cascadeur로 허벅지를 수평 조금 아래로 내리고 정강이를 세운 MS_stomp_low를 쓴다(Tools/cascadeur/lower_limb.py 두 번. 발 드는 높이 사람 크기 92cm → 41cm).
            var stomp = Clip("MS_stomp_low") ?? Clip("MS_stomp");
            if (stomp != null)
                motion.quake = new BossMotion.Move { clip = stomp, ready = 0.20f, hit = 0.44f, holdUntil = 0.30f, holdSpeed = 0.15f, end = 0.72f };
            // 0.72에서 끝낸다: 동작 파일의 0.75~0.775에서 오른발이 0.06초 만에 6m를 건너뛰며 다리가 뒤집힌다(Logs/motion-blade-ms.txt, 싸움에서 한 틱에 170도, 2026-12-05).
            // 나머지 일어서기는 서 있기로 섞어 넘어간다. 깨진 구간을 Cascadeur로 메우면 끝까지 쓸 수 있다.
            // 구조물 던지기(2026-12-05): MS_throw(Meshy). 잰 값(Logs/boss-blade.txt의 왼팔뚝 방향): 0.10~0.20에 몸을 숙여 왼손이 땅으로 내려가고(집는다),
            // 0.43~0.45에 왼팔이 뒤로 젖혀지고, 0.475~0.525에 머리 위로 곧게 서고, 0.55에 앞으로 뻗는다(손을 떠난다). 0.575에 팔이 아래로 내려온다.
            // 그 뒤는 앞으로 걸어 나가며 팔을 흔드는 동작이라 0.58에서 끝낸다(거두는 동안 그 구간을 세 배 빠르기로 틀어 팔이 휘청였다, 2026-12-05).
            if (Clip("MS_throw") != null)
                motion.hurl = new BossMotion.Move { clip = Clip("MS_throw"), ready = 0.50f, hit = 0.55f, end = 0.58f };
            // 왼팔 포(2026-12-05): Meshy의 글→동작으로 만든 것(docs/planning/boss-motions-meshy). 잰 값: 0.2에서 팔이 앞을 겨누고(왼팔뚝의 앞 성분 0.94),
            // 0.25~0.6에 반동으로 포구가 들리고 엉덩이가 2m 물러났다가, 0.85에 다시 수평으로 겨눈다. 그 뒤는 팔을 내린다.
            motion.cannon = new BossMotion.Move { clip = Clip("MS_cannon_fire"), start = 0f, ready = 0.2f, hit = 0.2f };
            motion.recoilFrom = 0.25f; motion.recoilUntil = 0.85f;
            // 모아 쏘기 = MS_cannon_charged3(Meshy, 4초, 2026-12-10 연결): 왼팔을 앞으로 곧게 겨누고(0.15) 모으는 동안 0.25까지 붙들다가,
            // 쏜 순간(0.275)부터 큰 반동으로 팔이 머리 위까지 튀어 오르고 몸이 뒤로 틀린 뒤(0.45~0.55) 다시 앞을 겨눈다(0.70). 출처-Meshy.md의 잰 값.
            // 2026-12-12: 원본 79→80장(0.66)에 왼허벅지가 한 장에 31도 건너뛰어 게임에서 왼다리가 한 틱 119도 뒤집혔다. 왼다리 세 뼈만 74~86장 사이를 이었고(BRIDGE),
            // 모으는 동안 두 무릎이 붙어 정강이가 겹쳐서 허벅지를 바깥으로 10도씩 벌렸다(8~20장에 들어가 100~112장에 풀림).
            // 같은 날 셋째: 그래도 왼무릎이 모으는 동안 발끝보다 50~110도 안쪽으로 모였다가, 쏜 뒤 다리가 곧게 펴지는 80장에서 바깥 뒤로 넘어가
            // 게임에서 디딘 왼다리의 무릎이 안팎으로 출렁였다(18초 부근). 왼다리(허벅지, 정강이)를 무릎이 앞을 향하는 60장의 자세(골반 기준)로 6~12장부터 끝까지 이었다
            // (blender-rotate-chain.py HOLD). 발목을 원래 자리에 맞추면 원본에서 발이 내려가는 77~81장에 다리가 다시 펴져 무릎이 1m 안으로 들어갔다 돌아와서 맞추지 않는다(게임에서 디딘 발은 땅에 묶인다).
            if (Clip("MS_cannon_charged3") != null)
            {
                motion.chargedCannon = new BossMotion.Move { clip = Clip("MS_cannon_charged3"), start = 0f, ready = 0.15f, holdUntil = 0.25f, holdSpeed = 0.15f, hit = 0.27f };
                motion.chargedRecoilFrom = 0.275f; motion.chargedRecoilUntil = 0.70f;
            }
            // 아래 셋은 받은 묶음에서 고른 동작이다(2026-12-01). 지점은 장면 사진만 보고 잡은 첫 값이라 움직이는 것을 보고 고쳐야 한다.
            // 속임 베기: 대검을 두 손으로 몸 앞에 세우고 버틴다. 베는 순간부터는 그쪽의 베기 동작으로 넘어가므로 닿는 지점은 쓰지 않는다.
            motion.feint = new BossMotion.Move { clip = Clip("GS_power_up_1"), ready = 0.25f, hit = 0.25f, holdUntil = 0.65f, holdSpeed = 0.4f };
            // 헬기를 노림: 대검을 앞으로 눕혀 겨눈다. GS_aim_1 은 GS_idle_5 에서 날이 앞을 향하는 토막(14~30프레임)의 오른팔을
            // Cascadeur에서 20도 올린 것이다(Tools/cascadeur/rotate_chain.py, 팔 사슬을 통째로 돌려 뼈 길이와 팔꿈치는 원본 그대로).
            // 보스는 이 동안 헬기 쪽으로 돌아선다(SkirmishView). 없으면 가리키는 동작으로 대신한다.
            var aim = Clip("GS_aim_1");
            motion.aimHeli = aim != null
                ? new BossMotion.Move { clip = aim, start = 0.062f, ready = 0.105f, hit = 0.125f, holdUntil = 0.112f, holdSpeed = 0.05f }
                : new BossMotion.Move { clip = Clip("spell_cast_1"), ready = 0.35f, hit = 0.6f, holdUntil = 0.5f, holdSpeed = 0.1f };
            // 자폭 떼 부르기: 대검은 뒤로 빼고 빈손을 앞으로 내뻗어 부른다(spell_cast_1). 내리치는 동작은 큰 내려베기가 쓴다.
            motion.callSwarm = new BossMotion.Move { clip = Clip("spell_cast_1"), ready = 0.35f, hit = 0.6f, holdUntil = 0.5f, holdSpeed = 0.06f };
            EditorUtility.SetDirty(motion);
            // 게임이 실제로 쓰는 동작의 목록(docs/동작-쓰는-목록.md)을 꽂힌 그대로 다시 쓴다.
            if (string.IsNullOrEmpty(ReviewName)) BossMotionList.Write(motion);
            Debug.Log($"{LogPrefix} BOSS_MOTION 온몸 동작 연결 (앞으로 걷기 = {(aForward ? "GS_walk_1" : "GS_walk_2")}, 쓰러짐 = {motion.death.name}, 속도 {d1?.averageSpeed.z:0.00} / {d2?.averageSpeed.z:0.00})");
        }

        [MenuItem("Anseong/Sandbox/Build Boss Act 1")]
        static void BuildBossAct1FromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(SkirmishSettings.BossAct1(), out _, out _);
            Directory.CreateDirectory(Path.GetDirectoryName(BossAct1ScenePath));
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), BossAct1ScenePath);
            Debug.Log($"{LogPrefix} 보스전 1막 저장: {BossAct1ScenePath}. Play 뒤 시작 화면에서 1(혼자) / 2(호스트 = 로봇) / 3(클라이언트 = 드론)을 고르세요.");
        }

        /// <summary>
        /// 배치 모드 확인용: 보스전 1막 장면을 만들어 저장하고, 자동 조작으로 돌리며 몇 순간을 P1 눈·P2 눈·옆에서 찍어 Logs/BossAct1Capture에 저장한다.
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureBossAct1
        /// </summary>
        public static void CaptureBossAct1() => CaptureBossAct1(false);

        /// <summary>같은 확인을 실제 맵 위 고로 앞에서 한다(맵 프로젝트에서만). -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureBossAct1OnMap</summary>
        public static void CaptureBossAct1OnMap() => CaptureBossAct1(true);

        [MenuItem("Anseong/Sandbox/Build Boss Act 1 On Map")]
        static void BuildBossAct1OnMapFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(SkirmishSettings.BossAct1OnMap(), true, out _, out _);
            Directory.CreateDirectory(Path.GetDirectoryName(MapBossAct1ScenePath));
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), MapBossAct1ScenePath);
            Debug.Log($"{LogPrefix} 보스전 1막(맵 위) 저장: {MapBossAct1ScenePath}. Play를 누르면 맵 장면을 겹쳐 불러옵니다.");
        }

        /// <summary>
        /// 전시용 실행 파일: 맵 위 보스전(준비 장면부터 결과까지)을 Builds/Anseong/Anseong.exe 로 만든다.
        /// 같은 실행 파일을 PC 두 대에 두고 바로가기만 다르게 쓴다: -mode host(P1 로봇), -mode client(P2 헬기, 같은 공유기면 호스트를 알아서 찾는다), -mode solo(혼자).
        /// 인자 없이 켜면 운영자 시작 화면에서 고른다. 켜면 헤드셋 안은 제목 화면이고 운영자가 Enter로 시작한다.
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.BuildExhibitionPlayer [-devBuild]
        /// </summary>
        public static void BuildExhibitionPlayer()
        {
            try
            {
                Build(SkirmishSettings.BossAct1OnMap(), true, out _, out _);
                Directory.CreateDirectory(Path.GetDirectoryName(MapBossAct1ScenePath));
                if (!EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), MapBossAct1ScenePath)) throw new System.Exception("scene save failed");
                bool dev = System.Environment.GetCommandLineArgs().Contains("-devBuild");
                const string folder = "Builds/Anseong";
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    // 맵 장면도 넣어야 실행 중에 겹쳐 불러올 수 있다. 프로젝트의 빌드 설정은 바꾸지 않는다.
                    scenes = new[] { MapBossAct1ScenePath, MapScenePath },
                    locationPathName = folder + "/Anseong.exe",
                    target = BuildTarget.StandaloneWindows64,
                    options = dev ? BuildOptions.Development : BuildOptions.None,
                });
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new System.Exception("build failed: " + report.summary.result);
                // 더블클릭으로 켜는 바로가기. 이름은 어느 PC에서나 깨지지 않게 영문으로 둔다.
                File.WriteAllText(folder + "/P1-host.bat", "@echo off\r\nstart \"\" \"%~dp0Anseong.exe\" -mode host\r\n");
                File.WriteAllText(folder + "/P2-client.bat", "@echo off\r\nstart \"\" \"%~dp0Anseong.exe\" -mode client\r\n");
                File.WriteAllText(folder + "/solo.bat", "@echo off\r\nstart \"\" \"%~dp0Anseong.exe\" -mode solo\r\n");
                Debug.Log($"{LogPrefix} EXHIBITION_BUILD_OK {(dev ? "dev" : "release")} {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalTime.TotalSeconds:0} s");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// 배치 모드 확인용: 보스전 1막(회색 상자) 장면을 만들어 저장하고 개발 빌드를 만든다. 한 PC에서 둘을 띄워 접속을 확인한다.
        /// 실행: AnseongBossAct1.exe -mode solo|host|client [-ip 127.0.0.1] -skirmishAuto 결과.json
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.BuildBossAct1Player
        /// </summary>
        public static void BuildBossAct1Player()
        {
            try
            {
                Build(SkirmishSettings.BossAct1(), false, out _, out _);
                Directory.CreateDirectory(Path.GetDirectoryName(BossAct1ScenePath));
                if (!EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), BossAct1ScenePath)) throw new System.Exception("scene save failed");
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { BossAct1ScenePath },
                    locationPathName = "Builds/BossAct1/AnseongBossAct1.exe",
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.Development,
                });
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new System.Exception("build failed: " + report.summary.result);
                Debug.Log($"{LogPrefix} BOSS_ACT1_BUILD_OK {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalTime.TotalSeconds:0} s");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        // 비교용 촬영은 장면과 동작 목록을 저장하지 않고, 각 판을 Logs 아래 따로 남긴다.
        static string ReviewName => System.Environment.GetEnvironmentVariable("BOSS_REVIEW");

        static void CaptureBossAct1(bool onMap)
        {
            try
            {
                var settings = onMap ? SkirmishSettings.BossAct1OnMap() : SkirmishSettings.BossAct1();
                Build(settings, onMap, out var view, out var camera);
                string scenePath = onMap ? MapBossAct1ScenePath : BossAct1ScenePath;
                string review = ReviewName;
                bool comparing = !string.IsNullOrEmpty(review);
                if (comparing && !System.Text.RegularExpressions.Regex.IsMatch(review, @"^[a-zA-Z0-9_-]+$"))
                    throw new System.ArgumentException("BOSS_REVIEW");
                if (!comparing)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(scenePath));
                    if (!EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), scenePath)) throw new System.Exception("scene save failed");
                }
                if (onMap) OpenMapForCapture(camera);
                var session = new SkirmishSession(settings);
                session.SetReady(true, true);
                string folder = onMap ? "Logs/BossAct1CaptureOnMap" : "Logs/BossAct1Capture";
                var facing = Quaternion.Euler(0f, settings.mechYaw, 0f);
                Directory.CreateDirectory(folder);
                if (comparing) folder += "/review-" + review;
                int W = comparing ? 960 : 1600, H = comparing ? 600 : 1000;
                // 사진 번호만 거른다. 화면 밖 구간의 판정과 궤적도 모두 진행한다.
                var windows = new Dictionary<string, (int start, int end)>();
                if (comparing)
                    foreach (var row in (System.Environment.GetEnvironmentVariable("BOSS_WINDOWS") ?? "").Split(','))
                    {
                        if (row.Length == 0) continue;
                        var parts = row.Split(':');
                        windows.Add(parts[0], (int.Parse(parts[1]), int.Parse(parts[2])));
                    }
                var target = new RenderTexture(W, H, 24) { antiAliasing = 4 };
                var image = new Texture2D(W, H, TextureFormat.RGB24, false);
                camera.targetTexture = target;
                var aim = Vector3.forward;
                var localInput = Object.FindAnyObjectByType<SkirmishLocalInput>();
                var holoHud = Object.FindAnyObjectByType<MechHoloHud>();
                var skins = Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);

                // 자폭 드론이 뜨는 12초까지는 막기만 한다(자동 조작이 다 하면 12초에 1막이 지나가 버린다).
                bool attack = false;
                SkirmishEffects effects = null;
                // 로봇을 이 방향으로 걷게 한다(없으면 자동 조작대로). 보스가 따라 걷는 모습을 찍을 때 쓴다.
                Vector3? walkTo = null;
                bool standOpen = false, standGuard = false;
                // 닿음 조사(BOSS_STRIP=contacts)의 로봇: "막기" 예고부터 바른 쪽으로 막음, "쳐내기" 닿기 0.25초 전에 막음, "맞기" 막지 않음. null이면 자동 조작.
                string surveyMode = null;
                // 닿음 판정: 화면의 판정 상자가 잰 닿음을 규칙에 넘긴다(게임과 같게). 환경 변수 BOSS_TOUCH=0이면 예전처럼 시간으로 정한다.
                bool touchRules = System.Environment.GetEnvironmentVariable("BOSS_TOUCH") != "0";
                BossMotion touchMotion = null;
                // 환경 변수 BOSS_GAP_HIT=1(2026-12-12): 줄을 찍을 때도 로봇이 틈(튕겨남, 쳐내짐)에 친다(틈에 서서 맞는 보스 동작을 보려고). 없으면 틈에도 치지 않는다.
                bool gapHit = System.Environment.GetEnvironmentVariable("BOSS_GAP_HIT") == "1";
                bool reactTail = gapHit || System.Environment.GetEnvironmentVariable("BOSS_DODGE") == "1" || System.Environment.GetEnvironmentVariable("BOSS_STRIP_TAIL") == "1";
                // 틈 밖에서도 친다(자세 무너짐 찍기의 앞부분: 대검으로 막아 내는 동작).
                bool poking = false;
                void Tick()
                {
                    var mech = SkirmishBots.Mech(session.State, settings);
                    float botPunch = mech.punchDamage;
                    if (!attack && !gapHit) mech.punchDamage = 0f;
                    if (poking) mech.punchDamage = 25f;
                    if (walkTo.HasValue) mech.move = walkTo.Value;
                    // 포격을 찍을 때: 막지 않고 서 있는다(조종석에서 방패에 가리지 않게).
                    if (standOpen) { mech.guard = false; mech.move = Vector3.zero; mech.dash = false; }
                    // 줄을 찍을 때: 막기는 하되 제자리에 서 있는다(따라 걸어가면 보스가 남은 포를 버려서 줄이 끝까지 안 나온다).
                    if (standGuard) { mech.move = Vector3.zero; mech.dash = false; }
                    if (surveyMode != null)
                    {
                        var now = session.State;
                        bool coming = now.gruntStep == GruntStep.Rise || now.gruntStep == GruntStep.Hold || now.gruntStep == GruntStep.Strike;
                        mech.move = Vector3.zero; mech.dash = false; mech.punchDamage = gapHit ? botPunch : 0f;
                        mech.guardSide = now.gruntSide;
                        mech.guard = surveyMode == "막기" ? coming : surveyMode == "쳐내기" && coming && now.gruntImpactIn <= 0.25f;
                    }
                    // 환경 변수 BOSS_DODGE=1: 예고가 닿기 0.7초 전에 막지 않고 뒤로 빠진다(큰 공격을 헛치게 해서 헛침 동작을 찍는다).
                    if (System.Environment.GetEnvironmentVariable("BOSS_DODGE") == "1")
                    {
                        var now = session.State;
                        bool coming = now.gruntStep == GruntStep.Rise || now.gruntStep == GruntStep.Hold || now.gruntStep == GruntStep.Strike;
                        if (coming && now.gruntImpactIn <= 0.7f) { mech.dash = true; mech.guard = false; }
                    }
                    if (SkirmishMath.Direction(ref mech.aim)) aim = mech.aim;
                    session.SetMech(mech);
                    // 1인 판에는 헬기 사수가 없다(2026-12-12: 켜 두었더니 자세 무너짐 찍기에서 사수의 포가 0.14초마다 맞혀 꿇은 보스가 떨었다).
                    session.SetGunner(attack && !settings.singlePlayer ? SkirmishBots.Gunner(session.State, settings) : default);
                    if (touchMotion == null) touchMotion = Object.FindAnyObjectByType<BossMotion>(FindObjectsInactive.Include);
                    session.ContactRules = touchRules && session.Settings.contactRules && touchMotion != null && touchMotion.HitsReady;
                    if (touchMotion != null) { var touch = touchMotion.TakeTouch(); if (session.ContactRules) session.SetBossTouch(touch); }
                    session.Tick(0.02f);
                    view.Show(session, aim, 0f);
                    // 효과(불꽃, 연기, 먼지)도 사진에 찍히게 같이 흘린다.
                    if (effects == null) effects = Object.FindFirstObjectByType<SkirmishEffects>();
                    if (effects != null) effects.Show(session.State, settings, session.Events, 0.02f);
                }
                Vector3 MechEye() => session.State.mech + facing * LastMechEye;
                Vector3 Center() => SkirmishSession.GruntCenter(session.State, settings);
                void Pilot(bool on)
                {
                    localInput.PlaceCockpit(MechEye(), on);
                    camera.transform.position = MechEye();
                    if (holoHud != null) holoHud.Show(session.State, settings, session.Events, false, 0f);
                }
                var bossHud = Object.FindAnyObjectByType<BossFightHud>();
                // 화면 표시: 자리에 맞는 것을 띄우거나(P1, P2) 밖에서 찍을 때는 숨긴다.
                // 조준점과 약점 표시는 카메라가 보는 쪽을 기준으로 놓이므로, 찍을 방향으로 카메라를 먼저 돌린 뒤에 부른다.
                void Hud(SkirmishSeat seat, bool hide = false)
                {
                    bossHud.Aim = Center() - settings.gunnerPost;
                    bossHud.Show(session.State, settings, seat, false, hide, "", 0.02f);
                }
                void Look(Vector3 eye, Vector3 lookAt) => camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lookAt - eye));
                bool p1Only = System.Environment.GetEnvironmentVariable("BOSS_P1_ONLY") == "1";
                bool gripView = System.Environment.GetEnvironmentVariable("BOSS_GRIP_VIEW") == "1";
                bool gapLog = System.Environment.GetEnvironmentVariable("BOSS_GAPLOG") == "1";
                // 환경 변수 BOSS_SHAPES=0: 닿음을 예전처럼 상자끼리 판정한다(모델 겉모양 판정과 견줄 때).
                HitQuery.Shapes = System.Environment.GetEnvironmentVariable("BOSS_SHAPES") != "0";
                void Until(System.Func<SkirmishState, bool> reached, string what)
                {
                    for (int i = 0; i < 6000; i++) { Tick(); if (reached(session.State)) return; }
                    throw new System.Exception("도달하지 못함: " + what + " / 상태 " + session.State.gruntStep);
                }
                void Shot(string name, Vector3 eye, Vector3 lookAt, float fov = 70f)
                {
                    // 환경 변수 BOSS_P1_ONLY=1: 연속 사진은 조종석(P1 눈) 것만 찍는다(2026-12-09 선우: 사람 시야에서만, 밖에서 보이는 것은 크게 상관없다).
                    if (windows.Count > 0)
                    {
                        var parts = Path.GetFileName(name).Split('-');
                        if (!windows.TryGetValue(parts[0], out var range) || !int.TryParse(parts[parts.Length - 1], out int frameNumber)
                            || frameNumber < range.start || frameNumber > range.end) return;
                    }
                    if (p1Only && name.StartsWith("strips/") && name.Contains("-side-")) return;
                    // 환경 변수 BOSS_GRIP_VIEW=1: 연속 사진의 옆 사진을 보스의 앞 오른쪽, 손 높이에서 가까이 찍는다(대검을 두 손으로 쥐었는지 볼 때, 2026-12-09).
                    if (gripView && name.StartsWith("strips/") && name.Contains("-side-"))
                    {
                        var boss = session.State.gruntPosition;
                        var ahead = SkirmishMath.Flat(session.State.mech - boss);
                        if (ahead == Vector3.zero) ahead = Vector3.forward;
                        ahead.Normalize();
                        var right = Vector3.Cross(Vector3.up, ahead);
                        lookAt = boss + Vector3.up * 20f + ahead * 5f;
                        // 보스의 오른손(대검을 쥔 손)에 맞춰 앞에서 조금 오른쪽으로 비껴 가까이.
                        var gripAnimator = Object.FindAnyObjectByType<BossMotion>(FindObjectsInactive.Include)?.GetComponentInChildren<Animator>();
                        var gripHand = gripAnimator != null && gripAnimator.isHuman ? gripAnimator.GetBoneTransform(HumanBodyBones.RightHand) : null;
                        if (gripHand != null) lookAt = gripHand.position;
                        eye = lookAt + ahead * 16f + right * 7f + Vector3.up * 3f;
                        fov = 50f;
                        Look(eye, lookAt);
                    }
                    // 창 없는 Unity에서는 뼈를 돌려도 스킨이 다시 계산되지 않는다. 찍는 동안만 지금 자세를 굳은 메시로 바꿔 그린다.
                    var frozen = new List<GameObject>();
                    foreach (var skin in skins)
                    {
                        if (skin == null || !skin.enabled || !skin.gameObject.activeInHierarchy || skin.sharedMesh == null) continue;
                        var mesh = new Mesh();
                        skin.BakeMesh(mesh, true);
                        var copy = new GameObject("Frozen");
                        copy.transform.SetParent(skin.transform, false);
                        copy.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var renderer = copy.AddComponent<MeshRenderer>();
                        renderer.sharedMaterials = skin.sharedMaterials;
                        renderer.shadowCastingMode = skin.shadowCastingMode;
                        skin.enabled = false;
                        frozen.Add(copy);
                    }
                    camera.fieldOfView = fov;
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lookAt - eye));
                    camera.Render();
                    foreach (var copy in frozen)
                    {
                        copy.transform.parent.GetComponent<SkinnedMeshRenderer>().enabled = true;
                        Object.DestroyImmediate(copy.GetComponent<MeshFilter>().sharedMesh);
                        Object.DestroyImmediate(copy);
                    }
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                    image.Apply();
                    File.WriteAllBytes($"{folder}/{name}.png", image.EncodeToPNG());
                }
                void Three(string name)
                {
                    var mech = session.State.mech;
                    Pilot(true);
                    Look(MechEye(), Center() + Vector3.up * 6f);
                    Hud(SkirmishSeat.Mech);
                    Shot(name + "-p1", MechEye(), Center() + Vector3.up * 6f, 90f);
                    Pilot(false);
                    Look(settings.gunnerPost, mech + facing * new Vector3(0f, 22f, 11f));
                    Hud(SkirmishSeat.Gunner);
                    Shot(name + "-p2", settings.gunnerPost, mech + facing * new Vector3(0f, 22f, 11f), 90f);
                    Hud(SkirmishSeat.Gunner, true);
                    Shot(name + "-side", mech + facing * new Vector3(-70f, 24f, 11f), mech + facing * new Vector3(0f, 19f, 11f), 60f);
                }

                // 환경 변수 BOSS_STRIP=cannon: 아래의 장면 사진(둘이 하던 때의 순서라 1인 게임에서는 중간에 멈춘다)을 건너뛰고 포격의 연속 사진만 찍는다.
                // BOSS_STRIP=slam,swing,sweep,kick,bigslam,cannon 처럼 여럿을 적을 수 있다. 줄은 shootin, cutshoot, shootjump, kickshoot.
                var onlyStrips = (System.Environment.GetEnvironmentVariable("BOSS_STRIP") ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
                bool cannonOnly = onlyStrips.Length > 0;
                if (!cannonOnly)
                {
                Until(st => st.gruntStep == GruntStep.Idle, "보스가 섬");
                Three("1-stance");
                Until(st => st.gruntAttack == GruntAttack.Slam && st.gruntStep == GruntStep.Hold, "왼쪽 베기 예고");
                Three("2-sword-up");
                Until(st => st.gruntStep == GruntStep.Stagger, "튕겨남");
                for (int i = 0; i < 10; i++) Tick();
                Three("3-open");
                Until(st => st.gruntAttack == GruntAttack.Swing && st.gruntStep == GruntStep.Hold, "오른쪽 베기 예고");
                Three("4-sword-side");
                Until(st => st.shells.Any(x => x.kind == ShellKind.BigShell && Vector3.Distance(x.position, settings.gunnerPost) < 90f), "자폭 드론이 다가옴");
                Pilot(false);
                Shot("5-drone-p2", settings.gunnerPost, session.State.shells.First(x => x.kind == ShellKind.BigShell).position, 90f);
                // P2의 스캔: 버튼을 누른 채 보스를 겨누는 중(고리가 차오름)과 약점이 뜬 순간.
                void ScanTick(bool cancel)
                {
                    var mechInput = SkirmishBots.Mech(session.State, settings);
                    mechInput.punchDamage = 0f;
                    session.SetMech(mechInput);
                    var at = (Center() - settings.gunnerPost).normalized;
                    session.SetGunner(new GunnerInput { aim = at, pointer = at, lockHeld = true, cancel = cancel });
                    session.Tick(0.02f);
                    view.Show(session, aim, 0f);
                }
                for (int i = 0; i < 400 && session.State.lockProgress < 0.6f; i++) ScanTick(false);
                var fight = session.State.mech + facing * new Vector3(0f, 22f, 11f);
                Pilot(false);
                // 고리는 카메라가 보는 쪽을 기준으로 놓이므로 먼저 카메라를 돌려 둔다.
                camera.transform.SetPositionAndRotation(settings.gunnerPost, Quaternion.LookRotation(fight - settings.gunnerPost));
                Hud(SkirmishSeat.Gunner);
                Shot("5b-scan-p2", settings.gunnerPost, fight, 90f);
                // 흔들림 고리(주황): 차오르는 중과 다 찬 때. 화면 표시만 보려고 값을 직접 넣는다.
                foreach (float shake in new[] { 0.6f, 1f })
                {
                    session.State.gruntShake = shake;
                    Hud(SkirmishSeat.Gunner);
                    Shot(shake < 1f ? "5b2-shake-filling-p2" : "5b3-shake-full-p2", settings.gunnerPost, fight, 90f);
                }
                session.State.gruntShake = 0f;
                // 약점 셋(등, 어깨, 옆구리)이 P2 눈에 보이는지 하나씩 찍는다. 취소하고 놓으면 쏘지 않고 다음 약점으로 넘어간다.
                string[] spots = { "back", "shoulder", "flank" };
                for (int spot = 0; spot < spots.Length; spot++)
                {
                    for (int i = 0; i < 400 && session.State.weakTimer <= 0f; i++) ScanTick(false);
                    Hud(SkirmishSeat.Gunner);
                    Shot($"5c-weak-point-{spot + 1}-{spots[spot]}-p2", settings.gunnerPost, fight, 90f);
                    ScanTick(true);
                    session.SetMech(default);
                    session.SetGunner(default);
                    session.Tick(0.02f);
                }
                attack = true;
                // 막 전환(막은 둘이다): 2막에 들어가며 검을 부러뜨리는 일격, 검을 잃은 뒤.
                Until(st => st.act == 1 && st.gruntStep == GruntStep.Hold, "검을 부러뜨리는 일격의 예고");
                Three("6b-act2-breaker");
                Until(st => st.swordBroken, "검을 잃음");
                for (int i = 0; i < 10; i++) Tick();
                Three("6c-act2-fist");
                // 마무리: P1이 받아 냄 → P2가 가슴을 터뜨림 → 둘이 같이.
                Until(st => st.finale == FinaleStep.Catch, "마무리: P1의 차례");
                Three("6d-finale-catch");
                Until(st => st.finale == FinaleStep.Open && st.finaleProgress > 0.5f, "마무리: P2가 가슴을 쏘는 중");
                Three("6e-finale-open");
                Until(st => st.finale == FinaleStep.Together, "마무리: 같이 끝내기");
                Three("6f-finale-together");
                Until(st => st.finale == FinaleStep.Blow, "마무리: 일격");
                for (int i = 0; i < 40; i++) Tick();
                Three("6g-finale-blow");
                Until(st => st.phase == SkirmishPhase.Cleared, "싸움 끝");
                Three("6-act-end");
                // 결과 화면: 끝난 뒤 3초의 정적이 지나야 뜬다.
                for (int i = 0; i < 160; i++) bossHud.Show(session.State, settings, SkirmishSeat.Mech, false, false, "", 0.02f);
                Three("6h-result");
                // P2의 헬기를 밖에서 본 모습과, 사수 자리에서 정면·아래를 본 모습(헬기를 켰을 때만).
                if (UseHelicopter)
                {
                var seat = Quaternion.Euler(0f, settings.gunnerYaw, 0f);
                Shot("8-heli-outside", settings.gunnerPost + seat * new Vector3(16f, 4f, 12f), settings.gunnerPost + seat * new Vector3(0f, 0f, -4f), 60f);
                Shot("8-heli-seat-level", settings.gunnerPost, settings.gunnerPost + seat * Vector3.forward, 90f);
                Shot("8-heli-seat-down", settings.gunnerPost, settings.gunnerPost + seat * new Vector3(0f, -1f, 0.35f), 90f);
                Shot("8-heli-and-robot", session.State.mech + facing * new Vector3(90f, 45f, -60f), (session.State.mech + settings.gunnerPost) * 0.5f + Vector3.up * 5f, 60f);
                }
                if (onMap)
                {
                    // 자리 확인: P1이 고개를 왼쪽(고로 쪽)·오른쪽으로 돌렸을 때와 위에서 본 모습.
                    Pilot(true);
                    Shot("7-p1-look-left", MechEye(), MechEye() + facing * new Vector3(-1f, 0.1f, 0.5f), 90f);
                    Shot("7-p1-look-right", MechEye(), MechEye() + facing * new Vector3(1f, -0.1f, 0.5f), 90f);
                    Pilot(false);
                    Shot("7-top", session.State.mech + new Vector3(0f, 190f, -1f) + facing * new Vector3(0f, 0f, 11f), session.State.mech + facing * new Vector3(0f, 0f, 11f), 60f);
                }

                // 보스전 앞의 장면들: 준비(이륙 중, 폐차 쏘기), 자폭 드론, 등장 영상 자리.
                {
                    var intro = onMap ? SkirmishSettings.BossAct1OnMap() : SkirmishSettings.BossAct1();
                    intro.intro = true;
                    session = new SkirmishSession(intro);
                    for (int i = 0; i < 20; i++) session.Reset();
                    session.SetReady(true, true);
                    attack = true;
                    void Intro(string name)
                    {
                        var mech = session.State.mech;
                        var eye = SkirmishSession.GunnerAt(session.State, intro);
                        var lookAt = mech + facing * new Vector3(0f, 22f, 11f);
                        Pilot(true);
                        Look(MechEye(), mech + facing * new Vector3(0f, 20f, 40f));
                        bossHud.Aim = facing * Vector3.forward;
                        bossHud.Show(session.State, intro, SkirmishSeat.Mech, false, false, "", 0.02f);
                        Shot(name + "-p1", MechEye(), mech + facing * new Vector3(0f, 20f, 40f), 90f);
                        Pilot(false);
                        Look(eye, lookAt);
                        bossHud.Aim = lookAt - eye;
                        bossHud.Show(session.State, intro, SkirmishSeat.Gunner, false, false, "", 0.02f);
                        Shot(name + "-p2", eye, lookAt, 90f);
                        bossHud.Show(session.State, intro, SkirmishSeat.Gunner, false, true, "", 0.02f);
                        Shot(name + "-side", mech + facing * new Vector3(-70f, 24f, 11f), mech + facing * new Vector3(0f, 19f, 11f), 60f);
                    }
                    Until(st => st.stage == SceneStage.Setup && st.lift > 0.45f, "준비: 떠오르는 중");
                    Intro("0a-liftoff");
                    Until(st => st.stage == SceneStage.Setup && st.lift >= 1f, "준비: 제자리");
                    for (int i = 0; i < 10; i++) Tick();
                    Intro("0b-wrecks");
                    Until(st => st.stage == SceneStage.Drones && st.shells.Any(x => x.kind == ShellKind.BigShell), "자폭 드론 장면");
                    // 이 사진에서는 P2가 쏘지 않는다(드론이 남아 있어야 방향 화살표가 찍힌다).
                    attack = false;
                    for (int i = 0; i < 40; i++) Tick();
                    Intro("0c-drones");
                    attack = true;
                    Until(st => st.stage == SceneStage.Entrance && st.stageTimer > 1f, "등장 영상");
                    for (int i = 0; i < 60; i++) bossHud.Show(session.State, intro, SkirmishSeat.Mech, false, false, "", 0.02f);
                    Intro("0d-entrance");
                    Until(st => st.stage == SceneStage.Fight && st.gruntIndex >= 0, "보스전으로 넘어감");
                    for (int i = 0; i < 60; i++) bossHud.Show(session.State, intro, SkirmishSeat.Mech, false, false, "", 0.02f);
                    Intro("0e-fight-begins");
                }

                }
                // 특별한 공격 다섯: 그 공격만 하는 싸움을 따로 돌려 예고를 찍는다(막기만 하고 치지 않는다).
                int round = 0;
                void Special(params GruntAttack[] attacks)
                {
                    var custom = onMap ? SkirmishSettings.BossAct1OnMap() : SkirmishSettings.BossAct1();
                    custom.grunts[0].spec.attacks = attacks;
                    // 공격을 정해 준 확인용 판은 줄(기획 문서 7절)을 쓰지 않는다.
                    if (attacks != null && attacks.Length > 0) custom.grunts[0].spec.lines = null;
                    custom.droneEvery = 0f;
                    // 줄 파일의 박자는 이 장면을 만들 때 채운 것을 옮겨 쓴다(BossMotionChains.FillTimes. 게임은 장면에 저장된 설정을 쓴다).
                    for (int g = 0; g < custom.grunts.Length && g < settings.grunts.Length; g++)
                        if (custom.grunts[g].spec != null && settings.grunts[g].spec != null) custom.grunts[g].spec.chainTimes = settings.grunts[g].spec.chainTimes;
                    session = new SkirmishSession(custom);
                    // 화면 표시가 새 판으로 알아보게 판 번호를 다르게 한다.
                    for (int i = 0; i <= round; i++) session.Reset();
                    round++;
                    session.SetReady(true, true);
                    attack = false;
                }
                bool Telegraph(SkirmishState st, GruntAttack what) => st.gruntAttack == what && st.gruntStep == GruntStep.Hold;
                if (!cannonOnly)
                {
                Special(GruntAttack.Feint);
                Until(st => Telegraph(st, GruntAttack.Feint), "속임 베기 예고(오른쪽 = 흰 불)");
                Three("9a-feint-white");
                Until(st => st.gruntStep == GruntStep.Idle, "속임 베기 끝");
                Until(st => Telegraph(st, GruntAttack.Feint), "속임 베기 예고(왼쪽 = 붉은 불)");
                Three("9a-feint-red");
                Special(GruntAttack.AimHeli, GruntAttack.Slam);
                Until(st => Telegraph(st, GruntAttack.AimHeli), "헬기를 노림 예고");
                Three("9b-aim-heli");
                Special(GruntAttack.CallSwarm, GruntAttack.Slam);
                Until(st => Telegraph(st, GruntAttack.CallSwarm), "자폭 떼 부르기 예고");
                Three("9c-swarm-call");
                Until(st => st.shells.Count(x => x.kind == ShellKind.BigShell) >= 4, "자폭 떼가 뜸");
                for (int i = 0; i < 200; i++) Tick();
                Three("9c-swarm-coming");
                Special(GruntAttack.BigSlam);
                Until(st => st.gruntAttack == GruntAttack.BigSlam && st.gruntImpactIn > 1f && st.gruntImpactIn < 1.4f, "큰 내려베기 예고(불 둘)");
                Three("9d-big-slam");
                Special(GruntAttack.Thrust);
                Until(st => Telegraph(st, GruntAttack.Thrust), "찌르며 돌진 예고");
                Three("9e-thrust");
                Until(st => st.gruntAttack == GruntAttack.Thrust && st.gruntStep == GruntStep.Stagger, "돌진이 지나침");
                for (int i = 0; i < 5; i++) Tick();
                Three("9e-thrust-passed");

                }
                // 동작을 촘촘히 보기(-motionStrips): 공격 하나를 예고부터 끝까지 0.1초마다 옆과 P1 눈에서 찍고,
                // 한 틱(0.02초) 사이에 뼈가 크게 튄 순간을 적는다(동작이 바뀌는 자리에서 자세가 끊기는지 숫자로 보려는 것).
                // 에디터에서는 동작 사이를 섞지 않고 바로 바꾸므로 여기 나오는 튐은 가장 나쁜 경우다.
                if (System.Environment.GetCommandLineArgs().Contains("-motionStrips"))
                {
                    // 환경 변수 BOSS_STRIP_EVERY=틱 수: 몇 틱(0.02초)마다 찍는가. 2면 1초에 25장(영상으로 묶어 제 빠르기로 본다). 없으면 공격 0.1초, 줄 0.2초마다.
                    // 환경 변수 BOSS_BLEND=1: 게임처럼 동작 사이를 섞어 찍는다(없으면 섞지 않아 튐이 가장 나쁘게 나온다).
                    int every = int.TryParse(System.Environment.GetEnvironmentVariable("BOSS_STRIP_EVERY"), out int everyTicks) && everyTicks > 0 ? everyTicks : 0;
                    BossMotion.BlendOutsidePlay = System.Environment.GetEnvironmentVariable("BOSS_BLEND") == "1";
                    Directory.CreateDirectory(folder + "/strips");
                    var jumps = new List<string>();
                    // 보스가 아직 나오지 않았으면 꺼져 있다. 꺼진 것도 찾는다.
                    var bossMotion = Object.FindAnyObjectByType<BossMotion>(FindObjectsInactive.Include);
                    // 환경 변수 BOSS_FEET_FREE=1: 발 고정을 끄고 찍는다(견주어 볼 때).
                    if (bossMotion != null && System.Environment.GetEnvironmentVariable("BOSS_FEET_FREE") == "1") bossMotion.feet.enabled = false;
                    // 환경 변수 BOSS_ONE_HAND=1: 왼손을 대검 자루에 붙이지 않고 찍는다(두 손 쥐기와 견주어 볼 때).
                    if (bossMotion != null && System.Environment.GetEnvironmentVariable("BOSS_ONE_HAND") == "1") bossMotion.twoHanded = false;
                    // 환경 변수 BOSS_FREE_ARM=1(2026-12-10): 한 손 판. 대검은 오른손만 쥐고 왼팔은 빌려 온 동작(BossMotion.freeArm)을 튼다.
                    if (bossMotion != null && System.Environment.GetEnvironmentVariable("BOSS_FREE_ARM") == "1") { bossMotion.twoHanded = false; bossMotion.freeLeftArm = true; }
                    // 환경 변수 BOSS_TWO_HAND=1: 예전 두 손 판(왼팔은 동작 파일 그대로, 가슴 위에서 두 손 쥐기).
                    if (bossMotion != null && System.Environment.GetEnvironmentVariable("BOSS_TWO_HAND") == "1") { bossMotion.twoHanded = true; bossMotion.freeLeftArm = false; }
                    // 환경 변수 BOSS_NO_SWAY=1: 왼팔의 관성을 끄고 찍는다(견줄 때).
                    if (bossMotion != null && System.Environment.GetEnvironmentVariable("BOSS_NO_SWAY") == "1") bossMotion.armSway = false;
                    // 환경 변수 BOSS_NO_COUNTER=1(2026-12-11): 왼팔을 박자마다 움직이지 않고 대기 자세에만 둔다(견줄 때).
                    if (bossMotion != null && System.Environment.GetEnvironmentVariable("BOSS_NO_COUNTER") == "1") bossMotion.armCounter = false;
                    // BOSS_NO_STEPS=1(2026-12-11): 동작 속 걸음을 따르지 않고 예전처럼 발을 디딘 자리에 묶어 둔다(견줄 때).
                    if (bossMotion != null && System.Environment.GetEnvironmentVariable("BOSS_NO_STEPS") == "1") bossMotion.stepWindows.Clear();
                    // BOSS_WALK_LOOSE=1(2026-12-13): 예전처럼 걷는 동안 발을 풀어 둔다(동작 속 보폭을 잴 때, 견줄 때).
                    if (bossMotion != null && System.Environment.GetEnvironmentVariable("BOSS_WALK_LOOSE") == "1") bossMotion.lockWhileWalking = false;
                    // 환경 변수 BOSS_FORCE_BLOCK=1: 방패를 들고 있으면 대검이나 발이 로봇의 어디에 닿든 방패로 막은 것으로 친다(막혔을 때의 보스 동작을 보려고, 2026-12-09).
                    BossMotion.ForceGuard = System.Environment.GetEnvironmentVariable("BOSS_FORCE_BLOCK") == "1";
                    BossMotion.ClearLog = System.Environment.GetEnvironmentVariable("BOSS_CLEAR_LOG") == "1";
                    var mechArms = Object.FindAnyObjectByType<SkirmishMechArms>(FindObjectsInactive.Include);
                    // 환경 변수 BOSS_GUARD_Y=수(2026-12-10): 자동 조작이 막을 때 방패를 드는 높이(어깨 기준, 팔 길이의 비율. 게임 값은 왼쪽 0.15, 오른쪽 0.1).
                    // 가로 베기를 가슴 높이로 낮춘 뒤 자동 조작의 방패가 날 위에 떠 있어서, 방패로 받는 모습을 찍을 때 낮춘다. 찍기에서만 바꾸고 게임 값은 그대로.
                    if (mechArms != null && float.TryParse(System.Environment.GetEnvironmentVariable("BOSS_GUARD_Y"), System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out float guardY))
                    {
                        var arms = new SerializedObject(mechArms);
                        foreach (var field in new[] { "guardLeftPose", "guardRightPose" })
                        {
                            var pose = arms.FindProperty(field);
                            if (pose != null) { var v = pose.vector3Value; v.y = guardY; pose.vector3Value = v; }
                        }
                        arms.ApplyModifiedPropertiesWithoutUndo();
                    }
                    var bones = bossMotion != null ? bossMotion.GetComponentsInChildren<Transform>(true) : new Transform[0];
                    var before = new Quaternion[bones.Length];
                    // 발바닥이 붙어 있는지: 틱마다 두 발이 다 평평하게 닿아 있었는지와, 닿은 채로 발이 땅 위를 움직인 거리를 센다.
                    int flatTicks = 0, allTicks = 0; float slid = 0f;
                    // 엉덩이가 보스의 자리(규칙이 정한 자리)에서 로봇 쪽으로 가장 멀리 나간 거리. 동작이 몸을 실제로 얼마나 내보내는지 본다.
                    float hipsOut = 0f;
                    // 한 손 판 왼팔의 관성: 동작의 자리에서 가장 크게 벗어난 각도와 그 평균(도).
                    float swayMax = 0f, swaySum = 0f;
                    var hipsBone = bossMotion != null && bossMotion.GetComponentInChildren<Animator>(true) is Animator bossAnimator && bossAnimator.isHuman
                        ? bossAnimator.GetBoneTransform(HumanBodyBones.Hips) : null;
                    var lastAnkle = new Vector3[2]; var wasFlat = new bool[2];
                    void FeetTick()
                    {
                        if (bossMotion == null) return;
                        var lockFeet = bossMotion.feet;
                        bool all = true;
                        for (int f = 0; f < 2; f++)
                        {
                            var foot = f == 0 ? lockFeet.left : lockFeet.right;
                            bool flat = lockFeet.IsFlat(foot, bossMotion.transform);
                            if (!foot.Bound) continue;
                            var at = foot.foot.position; at.y = 0f;
                            if (flat && wasFlat[f]) slid += Vector3.Distance(at, lastAnkle[f]);
                            lastAnkle[f] = at; wasFlat[f] = flat;
                            all &= flat;
                        }
                        allTicks++;
                        if (all) flatTicks++;
                        swayMax = Mathf.Max(swayMax, bossMotion.ArmSwayAngle); swaySum += bossMotion.ArmSwayAngle;
                        if (hipsBone != null)
                        {
                            var ahead = session.State.mech - session.State.gruntPosition; ahead.y = 0f;
                            if (ahead.sqrMagnitude > 1f) hipsOut = Mathf.Max(hipsOut, Vector3.Dot(hipsBone.position - session.State.gruntPosition, ahead.normalized));
                        }
                    }
                    void FeetReport(string name)
                    {
                        jumps.Add($"{name}	두 발바닥이 다 붙어 있던 시간 {(allTicks > 0 ? 100f * flatTicks / allTicks : 0f):0}%	붙은 채 움직인 거리 {slid:0.0}m	엉덩이가 앞으로 가장 멀리 나간 거리 {hipsOut:0.0}m	왼팔 관성 가장 큼 {swayMax:0}° 평균 {(allTicks > 0 ? swaySum / allTicks : 0f):0.0}°	({allTicks * 0.02f:0.0}초)");
                        swayMax = swaySum = 0f;
                        flatTicks = allTicks = 0; slid = 0f; hipsOut = 0f; wasFlat[0] = wasFlat[1] = false;
                    }
                    // 환경 변수 BOSS_LIMB_LOG=1(2026-12-11): 줄을 찍는 동안 틱(0.02초)마다 몸·팔·다리 뼈의 자리와 방향, 대검 손잡이·끝, 포, 발바닥 기울기와 발 고정 상태를
                    // 보스 기준(오른쪽·위·앞 m)으로 strips/limbs-<이름>.csv에 적는다. 궤적에서 튐, 꺾임, 몸이나 칼에 파고듦, 끌림, 떨림을 찾으려고.
                    // 둘째 줄(#굵기)은 마디마다 겉모양의 굵기(m): 꼭짓점을 가장 무겁게 잡은 사람 뼈로 나누고, 그 뼈에서 다음 뼈까지 선분과의 거리 가운데 70%째와 95%째.
                    bool limbOn = System.Environment.GetEnvironmentVariable("BOSS_LIMB_LOG") == "1";
                    var limbAnimator = bossMotion != null ? bossMotion.GetComponentInChildren<Animator>(true) : null;
                    var limbIds = new[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head,
                        HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                        HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
                        HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes,
                        HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes };
                    var limbT = new Transform[limbIds.Length];
                    if (limbAnimator != null && limbAnimator.isHuman) for (int i = 0; i < limbIds.Length; i++) limbT[i] = limbAnimator.GetBoneTransform(limbIds[i]);
                    var limbCulture = System.Globalization.CultureInfo.InvariantCulture;
                    List<string> LimbStart()
                    {
                        if (!limbOn || bossMotion == null || limbAnimator == null || !limbAnimator.isHuman) return null;
                        var head = new List<string> { "t", "step", "attack", "beat", "shown" };
                        for (int i = 0; i < limbIds.Length; i++)
                            if (limbT[i] != null) foreach (var c in new[] { "x", "y", "z", "qx", "qy", "qz", "qw" }) head.Add(limbIds[i] + "." + c);
                        head.AddRange(new[] { "hilt.x", "hilt.y", "hilt.z", "tip.x", "tip.y", "tip.z", "cannon.x", "cannon.y", "cannon.z", "cannonF.x", "cannonF.y", "cannonF.z",
                            "footL.flat", "footL.tilt", "footL.up", "footL.planted", "footL.free", "footR.flat", "footR.tilt", "footR.up", "footR.planted", "footR.free", "mech.x", "mech.z",
                            "fix.grip", "fix.swordSway", "fix.armSway", "fix.swordClear", "fix.armClear", "fix.freeArm", "fix.swordArm", "root.x", "root.z", "root.yaw", "rate", "footL.lock", "footL.lifted", "footL.step", "footR.lock", "footR.lifted", "footR.step", "hipShift" });
                        var rows = new List<string> { string.Join(",", head) };
                        var owner = new Dictionary<Transform, int>();
                        for (int i = 0; i < limbT.Length; i++) if (limbT[i] != null) owner[limbT[i]] = i;
                        int Owner(Transform t) { for (; t != null; t = t.parent) if (owner.TryGetValue(t, out int i)) return i; return -1; }
                        Transform Next(int i)
                        {
                            for (int j = i + 1; j < limbIds.Length; j++)
                                if (limbT[j] != null && limbT[j].parent != null && Owner(limbT[j].parent) == i) return limbT[j];
                            return null;
                        }
                        var dist = new List<float>[limbT.Length];
                        for (int i = 0; i < dist.Length; i++) dist[i] = new List<float>();
                        foreach (var skin in bossMotion.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        {
                            if (skin.sharedMesh == null || skin.bones == null || skin.bones.Length == 0) continue;
                            var baked = new Mesh();
                            skin.BakeMesh(baked, false);
                            var verts = baked.vertices;
                            // 구운 꼭짓점에 크기가 들어 있는지 판마다 달라서, 렌더러의 월드 상자와 크기가 맞는 쪽으로 옮긴다.
                            float worldSize = skin.bounds.size.magnitude;
                            float withScale = skin.transform.TransformVector(baked.bounds.size).magnitude, without = baked.bounds.size.magnitude;
                            bool scaleIt = Mathf.Abs(Mathf.Log(withScale / Mathf.Max(worldSize, 1e-6f))) < Mathf.Abs(Mathf.Log(without / Mathf.Max(worldSize, 1e-6f)));
                            var weights = skin.sharedMesh.boneWeights;
                            var boneOwner = new int[skin.bones.Length];
                            for (int b = 0; b < boneOwner.Length; b++) boneOwner[b] = Owner(skin.bones[b]);
                            for (int v = 0; v < verts.Length && v < weights.Length; v++)
                            {
                                int i = boneOwner[weights[v].boneIndex0];
                                if (i < 0) continue;
                                var p = scaleIt ? skin.transform.TransformPoint(verts[v]) : skin.transform.position + skin.transform.rotation * verts[v];
                                var a = limbT[i].position; var nb = Next(i);
                                var b2 = nb != null ? nb.position : a;
                                var ab = b2 - a; float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                                dist[i].Add(Vector3.Distance(p, a + ab * t));
                            }
                            Object.DestroyImmediate(baked);
                        }
                        var radius = new List<string> { "#굵기" };
                        for (int i = 0; i < limbT.Length; i++)
                        {
                            if (limbT[i] == null) continue;
                            dist[i].Sort();
                            float Pct(float q) => dist[i].Count == 0 ? 0f : dist[i][Mathf.Min(dist[i].Count - 1, (int)(q * dist[i].Count))];
                            var nb = Next(i);
                            radius.Add($"{limbIds[i]}={Pct(0.7f).ToString("0.00", limbCulture)}/{Pct(0.95f).ToString("0.00", limbCulture)}/{(nb != null ? nb.name : "-")}");
                        }
                        rows.Add(string.Join(",", radius));
                        return rows;
                    }
                    void LimbRow(List<string> rows, int tick)
                    {
                        if (rows == null) return;
                        var root = bossMotion.transform;
                        var back = Quaternion.Inverse(root.rotation);
                        var sb = new System.Text.StringBuilder();
                        sb.Append((tick * 0.02f).ToString("0.00", limbCulture)).Append(',').Append(session.State.gruntStep).Append(',').Append(session.State.gruntAttack)
                          .Append(',').Append(session.State.gruntBeat).Append(',').Append(bossMotion.Shown);
                        void N(float f) => sb.Append(',').Append(f.ToString("0.###", limbCulture));
                        void V(Vector3 p) { var v = back * (p - root.position); N(v.x); N(v.y); N(v.z); }
                        void D(Vector3 d) { var v = back * d; N(v.x); N(v.y); N(v.z); }
                        for (int i = 0; i < limbT.Length; i++)
                        {
                            if (limbT[i] == null) continue;
                            V(limbT[i].position);
                            var q = back * limbT[i].rotation; N(q.x); N(q.y); N(q.z); N(q.w);
                        }
                        if (bossMotion.BladeNow(out var hilt, out var tip)) { V(hilt); V(tip); } else sb.Append(",,,,,,");
                        var mount = bossMotion.CannonMount;
                        if (mount != null) { V(mount.position); D(mount.forward); } else sb.Append(",,,,,,");
                        foreach (var f in new[] { bossMotion.feet.left, bossMotion.feet.right })
                        {
                            if (!f.Bound) { sb.Append(",,,,,"); continue; }
                            N(bossMotion.feet.IsFlat(f, root) ? 1 : 0);
                            N(Vector3.Angle(f.foot.rotation * (Quaternion.Inverse(f.restInRoot) * Vector3.up), Vector3.up));
                            N(f.foot.position.y - (root.position.y + f.ankleHeight));
                            N(f.planted ? 1 : 0); N(f.free);
                        }
                        var mech = back * (session.State.mech - root.position); N(mech.x); N(mech.z);
                        // 팔을 고치는 보정들(2026-12-13): 두 손 쥐기, 오른팔·왼팔 관성, 팔 비키기, 빌린 왼팔·오른팔의 몫. 떨림이 어디서 오는지 가린다.
                        N(bossMotion.GripWeight); N(bossMotion.SwordSwayAngle); N(bossMotion.ArmSwayAngle); N(bossMotion.SwordClearNow); N(bossMotion.ArmClearNow); N(bossMotion.FreeArmNow); N(bossMotion.SwordArmNow);
                        // 보스 자리(땅 좌표 m)와 방향(도), 걷기·돌기 동작을 트는 빠르기(2026-12-13 이동 찍기).
                        N(root.position.x); N(root.position.z); N(root.eulerAngles.y); N(bossMotion.MoveRate);
                        // 발 고정의 속(2026-12-13): 발마다 묶인 자리에 맞춘 정도, 동작의 걸음을 따라 들렸나, 스스로 옮겨 딛는 중인가, 골반을 당긴 거리.
                        foreach (var f in new[] { bossMotion.feet.left, bossMotion.feet.right }) { N(bossMotion.feet.LockOf(f)); N(f.lifted ? 1 : 0); N(f.Stepping ? 1 : 0); }
                        N(bossMotion.feet.HipShift);
                        rows.Add(sb.ToString());
                    }
                    void Strip(string name, params GruntAttack[] attacks)
                    {
                        Special(attacks);
                        // 환경 변수 BOSS_GUARD=guard|parry|open: 로봇이 제자리에서 예고부터 막는다 / 닿기 0.25초 전에 막는다 / 막지 않는다(자동 조작은 무작위로 틀린다).
                        string guardMode = System.Environment.GetEnvironmentVariable("BOSS_GUARD");
                        surveyMode = guardMode == "guard" ? "막기" : guardMode == "parry" ? "쳐내기" : guardMode == "open" ? "맞기" : null;
                        Until(st => st.gruntAttack == attacks[0] && st.gruntStep == GruntStep.Rise, name + " 예고 시작");
                        for (int i = 0; i < bones.Length; i++) before[i] = bones[i].localRotation;
                        int frame = 0, gapAfter = 0; bool left = false, parryLogged = false;
                        for (int tick = 0; tick < 800; tick++)
                        {
                            if (tick % (every > 0 ? every : 5) == 0)
                            {
                                var mid = (session.State.mech + session.State.gruntPosition) * 0.5f + Vector3.up * 17f;
                                // 멀어질수록 물러나서 둘 다 화면에 담는다.
                                var eye = mid + facing * new Vector3(Mathf.Max(62f, Vector3.Distance(session.State.mech, session.State.gruntPosition) * 1.45f), 6f, 0f);
                                Pilot(false);
                                Look(eye, mid);
                                Hud(SkirmishSeat.Mech, true);
                                Shot($"strips/{name}-side-{frame:000}", eye, mid, 50f);
                                Look(MechEye(), Center() + Vector3.up * 6f);
                                Hud(SkirmishSeat.Mech, true);
                                // P1 눈에서 찍을 때는 조종사 자신의 화면처럼(든 방패가 비친다) 찍는다.
                                if (mechArms != null) { mechArms.SetLocalPilot(true); mechArms.Apply(0f, true); }
                                Shot($"strips/{name}-p1-{frame:000}", MechEye(), Center() + Vector3.up * 6f, 90f);
                                if (mechArms != null) { mechArms.SetLocalPilot(false); mechArms.Apply(0f, true); }
                                frame++;
                            }
                            var stepBefore = session.State.gruntStep;
                            Tick();
                            float worst = 0f; string which = "";
                            for (int i = 0; i < bones.Length; i++)
                            {
                                float angle = Quaternion.Angle(before[i], bones[i].localRotation);
                                if (angle > worst) { worst = angle; which = bones[i].name; }
                                before[i] = bones[i].localRotation;
                            }
                            if (worst > 20f) jumps.Add($"{name}	{tick * 0.02f:0.00}s	{stepBefore}->{session.State.gruntStep}	{worst:0}°	{which}");
                            // 환경 변수 BOSS_GAPLOG=1: 내려치는 동안 틱마다 보스의 대검과 로봇의 방패·몸 사이 실제 거리(겉면끼리, m)와 판정 상자가 잰 닿음.
                            if (gapLog && bossMotion != null && bossMotion.SwordRenderer != null && mechArms != null
                                && (stepBefore == GruntStep.Strike || session.State.gruntStep == GruntStep.Strike || session.State.gruntStep == GruntStep.Stagger && gapAfter++ < 8))
                            {
                                var robotAll = mechArms.GetComponentsInChildren<Renderer>(false);
                                var shields = robotAll.Where(r => r.name.Contains("Shield")).ToArray();
                                var bodyOnly = robotAll.Where(r => !r.name.Contains("Shield")).ToArray();
                                var swordTris = MeshGap.Triangles(new[] { bossMotion.SwordRenderer }, bossMotion.SwordRenderer.bounds.center, 40f);
                                var near = bossMotion.SwordRenderer.bounds.center;
                                float toShield = MeshGap.Distance(swordTris, MeshGap.Triangles(shields, near, 40f));
                                float toBody = MeshGap.Distance(swordTris, MeshGap.Triangles(bodyOnly, near, 40f));
                                string hit = bossMotion.BladeHit ? $"{bossMotion.BladeHitContact.part.name} 틱 사이 {bossMotion.BladeHitContact.at:0.00}" : "-";
                                // 가장 가까운 로봇 렌더러, 그리고 지금 자세에서 보스 대검의 겉모양과 겹친 로봇의 겉모양(물리 엔진이 본 것).
                                string nearest = "";
                                if (toBody >= 0f && toBody < 0.5f)
                                {
                                    float best = float.MaxValue;
                                    foreach (var r in bodyOnly)
                                    {
                                        var rt = MeshGap.Triangles(new[] { r }, near, 40f);
                                        float d = MeshGap.Distance(swordTris, rt);
                                        if (d >= 0f && d < best)
                                        {
                                            best = d;
                                            float lo = float.MaxValue, hi = float.MinValue;
                                            foreach (var v in rt) { lo = Mathf.Min(lo, v.y); hi = Mathf.Max(hi, v.y); }
                                            var sk = r as SkinnedMeshRenderer;
                                            string bone = sk != null && sk.bones != null && sk.bones.Length > 0 && sk.bones[0] != null ? sk.bones[0].name + (sk.bones.Length > 1 ? $"+{sk.bones.Length - 1}" : "") : r.transform.parent != null ? "부모 " + r.transform.parent.name : "";
                                            nearest = $"{r.name}({d:0.00}, {r.GetType().Name}, 뼈 {bone}, 높이 {lo - session.State.mech.y:0}~{hi - session.State.mech.y:0}m)";
                                        }
                                    }
                                }
                                var overl = new List<string>();
                                if (bossMotion.BossHits != null && bossMotion.RobotHits != null)
                                    foreach (var bp in bossMotion.BossHits.Parts)
                                    {
                                        if (bp.kind != HitBody.Kind.Blade) continue;
                                        foreach (var bh in bp.hulls)
                                            foreach (var rp in bossMotion.RobotHits.Parts)
                                                foreach (var rh in rp.hulls)
                                                    if (bh != null && rh != null && bh.enabled && rh.enabled && Physics.ComputePenetration(bh, bh.transform.position, bh.transform.rotation, rh, rh.transform.position, rh.transform.rotation, out _, out float dd))
                                                        overl.Add($"{bp.name}×{rp.name}({dd:0.00})");
                                    }
                                // 보스의 손, 칼끝, 엉덩이(로봇 발 자리 기준, m)와 보스 자리. 한 틱에 칼이 튀면 무엇이 움직였는지 본다.
                                var swordT = bossMotion.SwordRenderer.transform;
                                var tipNow = bossMotion.SwordRenderer.bounds.center;
                                var bossAnim = bossMotion.GetComponentInChildren<Animator>();
                                var handBone = bossAnim != null && bossAnim.isHuman ? bossAnim.GetBoneTransform(HumanBodyBones.RightHand) : null;
                                var hipBone = bossAnim != null && bossAnim.isHuman ? bossAnim.GetBoneTransform(HumanBodyBones.Hips) : null;
                                var o = session.State.mech;
                                string pose = $"손 {(handBone != null ? (handBone.position - o).ToString("F1") : "-")} 칼 가운데 {(tipNow - o).ToString("F1")} 칼 방향 {swordT.forward.ToString("F2")} 엉덩이 {(hipBone != null ? (hipBone.position - o).ToString("F1") : "-")} 보스 {(session.State.gruntPosition - o).ToString("F1")}";
                                jumps.Add($"{name}	{tick * 0.02f:0.00}s	{session.State.gruntStep}	방패까지 {(toShield < 0f ? "-" : toShield.ToString("0.00"))}	몸·검까지 {(toBody < 0f ? "-" : toBody.ToString("0.00"))} {nearest}	판정 {hit}	겉모양 겹침 {string.Join(",", overl)}	동작 {bossMotion.Shown}	{pose}");
                            }
                            FeetTick();
                            // 쳐내졌으면 어느 튕겨나는 동작을 골랐는지와 닿을 때 대검 끝이 움직이던 쪽(보스 기준 x 오른쪽, y 위, z 앞).
                            if (!parryLogged && bossMotion != null && bossMotion.ParryClip != null)
                            {
                                jumps.Add($"{name}	{tick * 0.02f:0.00}s	쳐내짐 → {bossMotion.ParryClip.name}	대검 끝이 움직이던 쪽 {bossMotion.StrikeSweep.normalized:F2}");
                                parryLogged = true;
                            }
                            if (session.State.gruntStep != GruntStep.Rise && session.State.gruntStep != GruntStep.Hold) left = true;
                            // 날아가는 것(충격, 던진 구조물)이 있으면 그것이 끝날 때까지 찍는다.
                            if (left && (session.State.gruntStep == GruntStep.Idle || session.State.gruntStep == GruntStep.Rise) && session.State.shells.Count == 0) break;
                        }
                        jumps.Add($"{name}	frames={frame}");
                        FeetReport(name);
                        surveyMode = null;
                    }
                    // 발: 로봇이 뒤로, 그다음 옆으로 걸을 때 보스가 따라오는 모습. 발 동작을 튼 빠르기도 같이 적는다.
                    void Walk(string name, Vector3 direction)
                    {
                        Special(GruntAttack.Slam);
                        Until(st => st.gruntIndex >= 0 && st.gruntStep == GruntStep.Idle, name + " 시작");
                        walkTo = facing * direction;
                        var rates = new List<string>();
                        for (int tick = 0; tick < 90; tick++)
                        {
                            if (tick % 5 == 0)
                            {
                                var mid = (session.State.mech + session.State.gruntPosition) * 0.5f + Vector3.up * 17f;
                                Pilot(false);
                                Look(mid + facing * new Vector3(62f, 6f, 0f), mid);
                                Hud(SkirmishSeat.Mech, true);
                                Shot($"strips/{name}-side-{tick / 5:00}", mid + facing * new Vector3(62f, 6f, 0f), mid, 50f);
                                Look(MechEye(), Center() + Vector3.up * 6f);
                                Hud(SkirmishSeat.Mech, true);
                                Shot($"strips/{name}-p1-{tick / 5:00}", MechEye(), Center() + Vector3.up * 6f, 90f);
                            }
                            Tick();
                            if (bossMotion != null && tick % 5 == 0) rates.Add($"{session.State.gruntStep}:{bossMotion.MoveRate:0.00}/{bossMotion.Footfalls}");
                        }
                        walkTo = null;
                        jumps.Add($"{name}\tfeet " + string.Join(" ", rates));
                    }
                    // 줄 하나를 처음부터 끝까지 0.2초마다 찍는다. open이면 로봇은 막지 않고 서 있는다(조종석에서 방패에 가리지 않게). 아니면 자동 조작이 막는다.
                    // pool은 그 싸움에서 쓸 수 있는 공격, range는 포를 쏠 때 서는 거리(0 = 멀리).
                    System.Action forceLine = null;
                    // 환경 변수 BOSS_FRONT=1(2026-12-10 선우): 줄 찍기의 옆 사진 대신 보스 정면에서 몸 전체를 찍는다(strips/<이름>-front-NNN).
                    // 플레이어 시야가 아닌 보스만 보는 사진이라 로봇은 숨긴다(로봇 뒤에서 찍으면 보스 아래쪽이 가린다).
                    bool frontView = System.Environment.GetEnvironmentVariable("BOSS_FRONT") == "1";
                    void FrontShot(string shot)
                    {
                        var bossAt = session.State.gruntPosition;
                        var ahead = SkirmishMath.Flat(session.State.mech - bossAt);
                        if (ahead.sqrMagnitude < 1f) ahead = -(facing * Vector3.forward);
                        ahead.Normalize();
                        // 머리 위로 든 대검 끝(땅에서 55m쯤)까지 화면에 들어오게: 보는 높이 24m, 거리 80m, 세로 시야 50도면 -13m ~ 61m가 담긴다.
                        var look = bossAt + Vector3.up * 24f;
                        var eye = look + ahead * 80f;
                        Pilot(false);
                        Look(eye, look);
                        Hud(SkirmishSeat.Mech, true);
                        var hidden = new List<Renderer>();
                        if (view.Mech != null)
                            foreach (var r in view.Mech.GetComponentsInChildren<Renderer>())
                                if (r.enabled) { r.enabled = false; hidden.Add(r); }
                        Shot(shot, eye, look, 50f);
                        foreach (var r in hidden) r.enabled = true;
                    }
                    // 줄 찍기의 한 틱: 사진(BOSS_STRIP_EVERY마다), 틱 진행, 뼈 튐·단계 바뀜 기록, 발·궤적 기록. 이동 찍기(move, fight)도 같이 쓴다.
                    void StripTick(string name, int tick, ref int frame, List<string> limbRows)
                    {
                        if (tick % (every > 0 ? every : 10) == 0)
                        {
                            if (frontView) FrontShot($"strips/{name}-front-{frame:000}");
                            else
                            {
                                var mid = (session.State.mech + session.State.gruntPosition) * 0.5f + Vector3.up * 17f;
                                // 멀어질수록 물러나서 둘 다 화면에 담는다.
                                float apart = Vector3.Distance(session.State.mech, session.State.gruntPosition);
                                var eye = mid + facing * new Vector3(Mathf.Max(62f, apart * 1.45f), 10f, 0f);
                                Pilot(false);
                                Look(eye, mid);
                                Hud(SkirmishSeat.Mech, true);
                                Shot($"strips/{name}-side-{frame:000}", eye, mid, 55f);
                            }
                            Look(MechEye(), Center() + Vector3.up * 6f);
                            Hud(SkirmishSeat.Mech, true);
                            if (mechArms != null) { mechArms.SetLocalPilot(true); mechArms.Apply(0f, true); }
                            Shot($"strips/{name}-p1-{frame:000}", MechEye(), Center() + Vector3.up * 6f, 90f);
                            if (mechArms != null) { mechArms.SetLocalPilot(false); mechArms.Apply(0f, true); }
                            frame++;
                        }
                        var stepBefore = session.State.gruntStep;
                        Tick();
                        float worst = 0f; string which = "";
                        for (int i = 0; i < bones.Length; i++)
                        {
                            float angle = Quaternion.Angle(before[i], bones[i].localRotation);
                            if (angle > worst) { worst = angle; which = bones[i].name; }
                            before[i] = bones[i].localRotation;
                        }
                        if (worst > 20f) jumps.Add($"{name}	{tick * 0.02f:0.00}s	{stepBefore}->{session.State.gruntStep}	{worst:0}°	{which}");
                        // 단계가 바뀔 때 보스가 트는 동작과 그 자리(줄 파일이면 일격 사이에도 같은 동작이 이어진다).
                        if (stepBefore != session.State.gruntStep && bossMotion != null)
                            jumps.Add($"{name}	{tick * 0.02f:0.00}s	{stepBefore}->{session.State.gruntStep}	{session.State.gruntAttack} {session.State.gruntBeat}째	동작 {bossMotion.Shown}");
                        FeetTick();
                        LimbRow(limbRows, tick);
                        // 환경 변수 BOSS_SWAY_LOG=1: 0.1초마다 왼팔 관성(벗어난 각도, 어깨 가속이 민 몫, 동작의 팔 방향이 도는 빠르기)과 빌린 자세의 무게(내밂, 접음, 당김)를 적는다.
                        if (bossMotion != null && tick % 5 == 0 && System.Environment.GetEnvironmentVariable("BOSS_SWAY_LOG") == "1")
                            jumps.Add($"{name}	{tick * 0.02f:0.00}s	{session.State.gruntStep}	관성 {bossMotion.ArmSwayAngle:0}°	어깨 가속 몫 {bossMotion.ArmSwayCarryPush:0.0}	팔 방향 회전 {bossMotion.ArmSwayTargetTurn:0}°/초	" +
                                      $"내밂 {bossMotion.ArmReachWeight:0.00} 접음 {bossMotion.ArmTuckWeight:0.00} 당김 {bossMotion.ArmPullWeight:0.00}");
                        // 환경 변수 BOSS_CLEAR_LOG=1(2026-12-13): 0.1초마다 오른팔 비키기(헛침·무릎 꿇기에서 칼을 다리에서 비키는 보정)의 값.
                        if (bossMotion != null && tick % 5 == 0 && System.Environment.GetEnvironmentVariable("BOSS_CLEAR_LOG") == "1")
                            jumps.Add($"{name}	{tick * 0.02f:0.00}s	{session.State.gruntStep}	동작 {bossMotion.Shown}	{bossMotion.ClearDebug}");
                        // 환경 변수 BOSS_FEET_LOG=1(2026-12-11): 0.1초마다 발 고정의 상태(걸음 따르기, 들림, 묶인 자리와 발의 자리, 보스 기준 오른쪽·위·앞 m)를 적는다.
                        if (bossMotion != null && tick % 5 == 0 && System.Environment.GetEnvironmentVariable("BOSS_FEET_LOG") == "1")
                        {
                            var root = bossMotion.transform;
                            string Local(Vector3 p) { var v = Quaternion.Inverse(root.rotation) * (p - root.position); return $"{v.x:0.0},{v.y:0.0},{v.z:0.0}"; }
                            string Foot(BossFootLock.Foot f, BossFootLock.Follow follow) => f.foot == null ? "-" :
                                $"따름 {(int)follow} 묶임 {(f.planted ? 1 : 0)} 무게 {f.weight:0.0} 들림 {(f.lifted ? 1 : 0)} 풂 {f.free:0.0} 자리 {Local(f.at)} 발 {Local(f.foot.position)}";
                            var hipsBone = bossMotion.GetComponentInChildren<Animator>()?.GetBoneTransform(HumanBodyBones.Hips);
                            // 오른발(차는 발)에서 가장 가까운 로봇 부위(맞음 판정 상자의 볼록 껍질)와 거리.
                            string robot = "-";
                            var kickFoot = bossMotion.feet.right.foot;
                            if (kickFoot != null && bossMotion.RobotHits != null)
                            {
                                float best = float.MaxValue;
                                foreach (var rp in bossMotion.RobotHits.Parts)
                                    foreach (var rh in rp.hulls)
                                    {
                                        if (rh == null || !rh.enabled) continue;
                                        var cp = rh.ClosestPoint(kickFoot.position);
                                        float dd = Vector3.Distance(cp, kickFoot.position);
                                        if (dd < best) { best = dd; robot = $"{rp.name} {dd:0.0}m @{Local(cp)}"; }
                                    }
                            }
                            jumps.Add($"{name}	{tick * 0.02f:0.00}s	{session.State.gruntStep}	동작 {bossMotion.Shown}	골반 {(hipsBone != null ? Local(hipsBone.position) : "-")}	" +
                                      $"왼발 {Foot(bossMotion.feet.left, bossMotion.feet.followLeft)}	오른발 {Foot(bossMotion.feet.right, bossMotion.feet.followRight)}	차는 발→로봇 {robot}");
                        }
                    }
                    void LineStrip(string name, bool open, float range, GruntAttack[] pool, params GruntAttack[] line)
                    {
                        Special(pool);
                        Until(st => st.gruntIndex >= 0 && st.gruntStep == GruntStep.Idle, name + " 시작");
                        if (forceLine != null) forceLine(); else session.ForceBossLine(range, line);
                        // BOSS_STRIP_STANCE=1(2026-12-11): 줄을 억지로 고르면 그 전 서 있기의 남은 시간(0.46초쯤)에 첫 일격을 들어 시작 자세가 잡히기 전에 끊겼다.
                        // 게임처럼 줄을 고른 때의 서 있는 시간((idleSeconds + 그 줄의 쉼) × 템포)으로 맞춘다. 시작 자세가 있는 줄은 쉼이 시작 자세 시간이다.
                        if (System.Environment.GetEnvironmentVariable("BOSS_STRIP_STANCE") == "1" && session.Boss != null && session.Boss.Step == GruntStep.Idle)
                        {
                            var boss = session.Boss;
                            var pause = typeof(GruntDuel).GetField("nextPause", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            var timer = typeof(GruntDuel).GetProperty("Timer");
                            if (pause != null && timer != null) timer.SetValue(boss, (boss.Settings.idleSeconds + (float)pause.GetValue(boss)) * boss.Tempo);
                        }
                        standOpen = open; standGuard = !open;
                        // 환경 변수 BOSS_GUARD=guard|parry: 막는 패턴(open이 아닌 것)에서 로봇이 자동 조작 대신 정해진 대로 막는다(예고부터 / 닿기 0.25초 전에).
                        string lineGuard = System.Environment.GetEnvironmentVariable("BOSS_GUARD");
                        if (!open && (lineGuard == "guard" || lineGuard == "parry")) surveyMode = lineGuard == "guard" ? "막기" : "쳐내기";
                        int patterns = session.BossPatterns;
                        // 환경 변수 BOSS_STRIP_STANCE=1: 줄을 고른 직후(시작 자세를 잡는 동안)부터 찍는다. 없으면 첫 예고부터.
                        if (System.Environment.GetEnvironmentVariable("BOSS_STRIP_STANCE") != "1")
                            Until(st => st.gruntStep == GruntStep.Rise || st.gruntAiming, name + " 첫 예고");
                        for (int i = 0; i < bones.Length; i++) before[i] = bones[i].localRotation;
                        int frame = 0;
                        var limbRows = LimbStart();
                        for (int tick = 0; tick < 1700; tick++)
                        {
                            StripTick(name, tick, ref frame, limbRows);
                            // 줄을 다 쳤고(다음 줄을 골랐거나 끊겨서 틈이 났다), 날아가는 것이 없으면 끝.
                            bool flying = session.State.shells.Count > 0;
                            // 반응을 찍을 때(BOSS_GAP_HIT, BOSS_DODGE, BOSS_STRIP_TAIL=1, 2026-12-12)는 마지막 틈을 끝까지 찍는다: 보스가 다음 줄을 고를 때까지.
                            // 예전 조건은 틈이 1.5초 남으면 멈춰서, 쳐내져 줄이 끊긴 보스의 튕겨나는 동작과 막혀 튕겨난 동작이 0.5초쯤에서 잘렸다.
                            bool over = session.BossPatterns != patterns
                                        || !reactTail && session.BossPlannedLeft == 0 && session.State.gruntStep == GruntStep.Stagger && session.State.gruntTimer < 1.5f;
                            if (tick > 100 && !flying && over) break;
                        }
                        standOpen = standGuard = false;
                        surveyMode = null;
                        if (limbRows != null) File.WriteAllLines(folder + "/strips/limbs-" + name + ".csv", limbRows);
                        jumps.Add($"{name}	frames={frame}");
                        FeetReport(name);
                    }
                    // 왼팔 포(2026-12-05): 물러나서 세 발과 모아 쏘기.
                    void CannonStrip() => LineStrip("cannon", true, 0f, new[] { GruntAttack.Shot, GruntAttack.ChargedShot },
                        GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.ChargedShot);
                    // 포와 근접을 엮은 줄(2026-12-05). 로봇은 자동 조작이 막는다.
                    var linePool = new[] { GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Kick, GruntAttack.Slide, GruntAttack.JumpSlam, GruntAttack.Shot, GruntAttack.ChargedShot };
                    float mid36 = SkirmishSettings.BossAct1().grunts[0].spec.shotMidDistance;
                    var lineStrips = new Dictionary<string, System.Action>
                    {
                        // 쏘고 들어오기, 베고 빠지며 쏘기, 포로 묶어 두고 뛰어들기, 차서 밀어내고 쏘고 들어오기.
                        // 패턴 2에서 밀려난 뒤의 진입을 따로 찍는다. 한 발 쏘고 거리를 좁히는 경우와 이미 가까운 경우.
                        ["entry"] = () => LineStrip("entry", true, mid36, linePool, GruntAttack.Shot, GruntAttack.Slide, GruntAttack.Slam),
                        ["closecut"] = () => LineStrip("closecut", false, 0f, linePool, GruntAttack.Slide, GruntAttack.Slam),
                        ["shootin"] = () => LineStrip("shootin", false, mid36, linePool, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Slide, GruntAttack.Slam),
                        ["cutshoot"] = () => LineStrip("cutshoot", false, 0f, linePool, GruntAttack.Swing, GruntAttack.Slam, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.ChargedShot),
                        ["shootjump"] = () => LineStrip("shootjump", false, 0f, linePool, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.JumpSlam),
                        ["kickshoot"] = () => LineStrip("kickshoot", false, mid36, linePool, GruntAttack.Kick, GruntAttack.Shot, GruntAttack.Shot, GruntAttack.Slide),
                    };
                    // 기획 문서 7절의 줄(2026-12-05): BOSS_STRIP=doc1 … doc13. 로봇은 제자리에서 자동 조작이 막는다. 끝에 o를 붙이면(doc9o) 막지 않고 서서 맞는다.
                    // v를 붙이면(doc5v) 2막처럼 끝이 갈린다. 모아 돌진은 doc10w(조금 모음, 흰빛), doc10r(끝까지 모음, 붉은빛).
                    bool DocStrip(string which)
                    {
                        if (!which.StartsWith("doc")) return false;
                        string rest = which.Substring(3);
                        bool open = rest.EndsWith("o"); if (open) rest = rest.Substring(0, rest.Length - 1);
                        bool variants = rest.EndsWith("v"); if (variants) rest = rest.Substring(0, rest.Length - 1);
                        int charge = rest.EndsWith("w") ? 1 : rest.EndsWith("r") ? 3 : 0; if (charge != 0) rest = rest.Substring(0, rest.Length - 1);
                        if (!int.TryParse(rest, out int number)) return false;
                        forceLine = () => session.ForceBossDocLine((BossLine)number, variants, charge);
                        LineStrip(which, open, 0f, null);
                        forceLine = null;
                        return true;
                    }
                    // 이동(BOSS_STRIP=move, 2026-12-13): 보스는 공격하지 않고 서 있는 단계에 둔 채(쉬는 시간을 계속 채운다) 로봇이 서고, 뒤로, 앞으로, 오른쪽, 왼쪽으로 걷는다.
                    // 보스가 따라 다가가고, 물러서고, 옆걸음하고, 제자리에서 도는 것과 서기 ↔ 걷기 넘어가기를 본다. 로봇은 막지도 치지도 않는다.
                    void MoveStrip()
                    {
                        Special(null);
                        Until(st => st.gruntIndex >= 0 && st.gruntStep == GruntStep.Idle, "move 시작");
                        var timer = typeof(GruntDuel).GetProperty("Timer");
                        var legs = new (Vector3 dir, float seconds)[]
                        {
                            // 28.5초: 0.04초마다 찍어도(BOSS_STRIP_EVERY=2) 한 번에 770장 아래(그보다 많으면 d3d12 장치 오류로 멈춘다).
                            (Vector3.zero, 1f), (Vector3.back, 4f), (Vector3.zero, 1.5f), (Vector3.forward, 3f), (Vector3.zero, 1f),
                            (Vector3.right, 5f), (Vector3.zero, 1f), (Vector3.left, 5f), (Vector3.zero, 1.5f), (Vector3.back + Vector3.right, 4f), (Vector3.zero, 1.5f),
                        };
                        for (int i = 0; i < bones.Length; i++) before[i] = bones[i].localRotation;
                        int frame = 0, tick = 0;
                        var limbRows = LimbStart();
                        foreach (var leg in legs)
                        {
                            walkTo = facing * leg.dir.normalized;
                            jumps.Add($"move\t{tick * 0.02f:0.00}s\t로봇 걸음 {leg.dir} {leg.seconds:0.0}초");
                            for (int n = Mathf.RoundToInt(leg.seconds / 0.02f); n > 0; n--, tick++)
                            {
                                if (session.Boss != null && session.Boss.Step == GruntStep.Idle && timer != null) timer.SetValue(session.Boss, 2f);
                                StripTick("move", tick, ref frame, limbRows);
                            }
                        }
                        walkTo = null;
                        if (limbRows != null) File.WriteAllLines(folder + "/strips/limbs-move.csv", limbRows);
                        jumps.Add($"move\tframes={frame}");
                        FeetReport("move");
                    }
                    // 실제 싸움(BOSS_STRIP=fight, 2026-12-13): 패턴을 억지로 고르지 않고 게임처럼 보스가 패턴을 고르고, 패턴 사이에 걷고 돈다. 로봇은 자동 조작대로 막고 움직이되 치지 않는다.
                    // BOSS_FIGHT_SECONDS(기본 60초)만큼. 공격 사이의 발놀림, 포를 쏘러 물러나기, 다가오기, 달리기를 게임의 차례대로 본다.
                    void FightStrip()
                    {
                        Special(null);
                        Until(st => st.gruntIndex >= 0 && st.gruntStep == GruntStep.Idle, "fight 시작");
                        float seconds = float.TryParse(System.Environment.GetEnvironmentVariable("BOSS_FIGHT_SECONDS"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var fs) ? fs : 60f;
                        for (int i = 0; i < bones.Length; i++) before[i] = bones[i].localRotation;
                        int frame = 0;
                        var limbRows = LimbStart();
                        for (int tick = 0; tick < Mathf.RoundToInt(seconds / 0.02f); tick++) StripTick("fight", tick, ref frame, limbRows);
                        if (limbRows != null) File.WriteAllLines(folder + "/strips/limbs-fight.csv", limbRows);
                        jumps.Add($"fight\tframes={frame}\thull={session.State.hull:0}\tbossHp={session.State.gruntHp:0}\tpatterns={session.BossPatterns}");
                        FeetReport("fight");
                    }
                    // 등장(BOSS_STRIP=intro, 2026-12-09): 준비 장면부터 시작해 보스가 걸어 들어와 로봇 앞에 서고 첫 예고를 시작할 때까지 조종석에서 찍는다.
                    // 다른 찍기와 따로 새 판을 연다(줄 파일의 박자는 이 장면을 만들 때 채운 것을 옮겨 쓴다). 찍고 나면 원래 판으로 돌아간다.
                    void IntroStrip()
                    {
                        var keep = session;
                        var intro = onMap ? SkirmishSettings.BossAct1OnMap() : SkirmishSettings.BossAct1();
                        intro.intro = true;
                        for (int g = 0; g < intro.grunts.Length && g < settings.grunts.Length; g++)
                            if (intro.grunts[g].spec != null && settings.grunts[g].spec != null) intro.grunts[g].spec.chainTimes = settings.grunts[g].spec.chainTimes;
                        session = new SkirmishSession(intro);
                        for (int i = 0; i < 20; i++) session.Reset();
                        session.SetReady(true, true);
                        // 준비 장면은 폐차를 쏴야 넘어간다(자동 조작이 쏜다).
                        attack = true;
                        Until(st => st.stage == SceneStage.Entrance, "등장 시작");
                        attack = false;
                        int frame = 0;
                        for (int tick = 0; tick < 3000; tick++)
                        {
                            if (tick % (every > 0 ? every : 5) == 0)
                            {
                                Look(MechEye(), Center() + Vector3.up * 6f);
                                Hud(SkirmishSeat.Mech, true);
                                if (mechArms != null) { mechArms.SetLocalPilot(true); mechArms.Apply(0f, true); }
                                Shot($"strips/intro-p1-{frame:000}", MechEye(), Center() + Vector3.up * 6f, 90f);
                                if (mechArms != null) { mechArms.SetLocalPilot(false); mechArms.Apply(0f, true); }
                                frame++;
                            }
                            Tick();
                            if (session.State.stage == SceneStage.Fight && session.State.gruntIndex >= 0 && session.State.gruntStep == GruntStep.Rise) break;
                        }
                        jumps.Add($"intro	frames={frame}");
                        session = keep;
                    }
                    // 자세 무너짐(BOSS_STRIP=break): 서 있는 보스의 자세 피해를 다 채워 무너뜨리고, 무릎 꿇기 → 꿇은 채 맞기(로봇이 친다) → 일어서기를 찍는다.
                    // BOSS_POKE=1(2026-12-12): 무너뜨리기 전에 로봇이 틈 밖에서 1.8초 동안 쳐서, 보스가 대검으로 막아 내는 동작부터 찍는다.
                    // BOSS_FRONT=1이면 옆 대신 보스 정면에서 몸 전체를 찍고, BOSS_LIMB_LOG=1이면 줄 찍기처럼 strips/limbs-break.csv를 적는다.
                    void BreakStrip()
                    {
                        Special(GruntAttack.Slam);
                        Until(st => st.gruntIndex >= 0 && st.gruntStep == GruntStep.Idle, "자세 무너짐 시작");
                        var grunt = session.Grunt;
                        void Topple() => typeof(GruntDuel).GetProperty(nameof(GruntDuel.Posture)).GetSetMethod(true).Invoke(grunt, new object[] { grunt.Spec.postureBreak + 5f });
                        int pokeTicks = System.Environment.GetEnvironmentVariable("BOSS_POKE") == "1" ? 90 : 0;
                        if (pokeTicks == 0) { Topple(); Until(st => st.gruntBroken, "자세 무너짐"); }
                        // 치는 동안 보스가 내려치기를 들지 않고 서 있게 서 있는 시간을 늘린다(처음 찍었을 때 0.5초 만에 들어서 막아 내는 동작이 안 나왔다).
                        else typeof(GruntDuel).GetProperty("Timer")?.SetValue(grunt, pokeTicks * 0.02f + 0.6f);
                        attack = true;
                        for (int i = 0; i < bones.Length; i++) before[i] = bones[i].localRotation;
                        int frame = 0, after = 0;
                        var limbRows = LimbStart();
                        bool broke = pokeTicks == 0;
                        for (int tick = 0; tick < 600 + pokeTicks && after < 50; tick++)
                        {
                            poking = !broke && tick < pokeTicks;
                            if (!broke && tick == pokeTicks) Topple();
                            if (session.State.gruntBroken) broke = true;
                            if (tick % (every > 0 ? every : 5) == 0)
                            {
                                if (frontView) FrontShot($"strips/break-front-{frame:000}");
                                else
                                {
                                    var mid = (session.State.mech + session.State.gruntPosition) * 0.5f + Vector3.up * 17f;
                                    var eye = mid + facing * new Vector3(62f, 6f, 0f);
                                    Pilot(false);
                                    Look(eye, mid);
                                    Hud(SkirmishSeat.Mech, true);
                                    Shot($"strips/break-side-{frame:000}", eye, mid, 50f);
                                }
                                Look(MechEye(), Center() + Vector3.up * 6f);
                                Hud(SkirmishSeat.Mech, true);
                                if (mechArms != null) { mechArms.SetLocalPilot(true); mechArms.Apply(0f, true); }
                                Shot($"strips/break-p1-{frame:000}", MechEye(), Center() + Vector3.up * 6f, 90f);
                                if (mechArms != null) { mechArms.SetLocalPilot(false); mechArms.Apply(0f, true); }
                                frame++;
                            }
                            var stepBefore = session.State.gruntStep;
                            Tick();
                            LimbRow(limbRows, tick);
                            if (stepBefore != session.State.gruntStep && bossMotion != null)
                                jumps.Add($"break	{tick * 0.02f:0.00}s	{stepBefore}->{session.State.gruntStep}	동작 {bossMotion.Shown}");
                            float worst = 0f; string which = "";
                            for (int i = 0; i < bones.Length; i++)
                            {
                                float angle = Quaternion.Angle(before[i], bones[i].localRotation);
                                if (angle > worst) { worst = angle; which = bones[i].name; }
                                before[i] = bones[i].localRotation;
                            }
                            if (worst > 20f) jumps.Add($"break	{tick * 0.02f:0.00}s	{stepBefore}->{session.State.gruntStep}	{worst:0}°	{which}	동작 {(bossMotion != null ? bossMotion.Shown : "")}");
                            if (broke && session.State.gruntStep != GruntStep.Stagger) after++;
                        }
                        attack = poking = false;
                        if (limbRows != null) File.WriteAllLines(folder + "/strips/limbs-break.csv", limbRows);
                        jumps.Add($"break	frames={frame}");
                    }
                    // 마무리(BOSS_STRIP=finale): 보스 체력을 끝까지 내려 마무리를 시작시키고, 자동 조작이 받아내고 치는 것부터 쓰러진 뒤 4초까지 찍는다.
                    void FinaleStrip()
                    {
                        Special(GruntAttack.Slam);
                        attack = true;
                        Until(st => st.gruntIndex >= 0 && st.gruntStep == GruntStep.Idle, "마무리 앞");
                        // 게임에서는 막 전환 때 포를 떨쳐 냈다: 마무리만 찍을 때도 포 없이(2026-12-13. 붙은 채 찍혀 포가 머리와 가슴을 지나갔다).
                        session.Grunt.BreakCannon();
                        if (bossMotion != null) bossMotion.DropCannon();
                        session.Grunt.ForceHp(0.5f);
                        Until(st => st.finale != FinaleStep.None, "마무리 시작");
                        for (int i = 0; i < bones.Length; i++) before[i] = bones[i].localRotation;
                        int frame = 0, after = 0;
                        // BOSS_FRONT=1이면 옆 대신 보스 정면에서 몸 전체를, BOSS_LIMB_LOG=1이면 strips/limbs-finale.csv를 적는다(2026-12-13).
                        var limbRows = LimbStart();
                        for (int tick = 0; tick < 4000 && after < 200; tick++)
                        {
                            if (tick % (every > 0 ? every : 5) == 0)
                            {
                                var mid = (session.State.mech + session.State.gruntPosition) * 0.5f + Vector3.up * 17f;
                                float apart = Vector3.Distance(session.State.mech, session.State.gruntPosition);
                                var eye = mid + facing * new Vector3(Mathf.Max(62f, apart * 1.45f), 6f, 0f);
                                if (frontView) FrontShot($"strips/finale-front-{frame:000}");
                                else
                                {
                                    Pilot(false);
                                    Look(eye, mid);
                                    Hud(SkirmishSeat.Mech, true);
                                    Shot($"strips/finale-side-{frame:000}", eye, mid, 50f);
                                }
                                Look(MechEye(), Center() + Vector3.up * 6f);
                                Hud(SkirmishSeat.Mech);
                                if (mechArms != null) { mechArms.SetLocalPilot(true); mechArms.Apply(0f, true); }
                                Shot($"strips/finale-p1-{frame:000}", MechEye(), Center() + Vector3.up * 6f, 90f);
                                if (mechArms != null) { mechArms.SetLocalPilot(false); mechArms.Apply(0f, true); }
                                frame++;
                            }
                            var stepBefore = session.State.gruntStep; var finaleBefore = session.State.finale;
                            Tick();
                            LimbRow(limbRows, tick);
                            if (stepBefore != session.State.gruntStep && bossMotion != null)
                                jumps.Add($"finale	{tick * 0.02f:0.00}s	{stepBefore}->{session.State.gruntStep}	동작 {bossMotion.Shown}");
                            if (bossMotion != null && tick % 5 == 0 && System.Environment.GetEnvironmentVariable("BOSS_CLEAR_LOG") == "1")
                                jumps.Add($"finale	{tick * 0.02f:0.00}s	{session.State.finale}	동작 {bossMotion.Shown}	{bossMotion.ClearDebug}");
                            float worst = 0f; string which = "";
                            for (int i = 0; i < bones.Length; i++)
                            {
                                float angle = Quaternion.Angle(before[i], bones[i].localRotation);
                                if (angle > worst) { worst = angle; which = bones[i].name; }
                                before[i] = bones[i].localRotation;
                            }
                            if (worst > 20f) jumps.Add($"finale	{tick * 0.02f:0.00}s	{finaleBefore}/{stepBefore}->{session.State.finale}/{session.State.gruntStep}	{worst:0}°	{which}");
                            if (session.State.finale != finaleBefore) jumps.Add($"finale	{tick * 0.02f:0.00}s	단계 {finaleBefore} -> {session.State.finale}");
                            if (session.State.gruntStep == GruntStep.Dead) after++;
                        }
                        attack = false;
                        if (limbRows != null) File.WriteAllLines(folder + "/strips/limbs-finale.csv", limbRows);
                        jumps.Add($"finale	frames={frame}");
                    }
                    // 막 전환(BOSS_STRIP=act2): 보스 체력을 2막 선 아래로 내려 막 전환을 일으키고, 물러나기 → 포효 → 달려오기 → 내리찍기 → 힘겨루기 → 검이 부러진 뒤 3초까지 찍는다.
                    void Act2Strip()
                    {
                        Special(GruntAttack.Slam);
                        Until(st => st.gruntIndex >= 0 && st.gruntStep == GruntStep.Idle, "막 전환 앞");
                        session.Grunt.ForceHp(session.Grunt.MaxHp * 0.39f);
                        Until(st => st.gruntBreaker != 0, "막 전환 시작");
                        BossMotion.MeetLog = new List<string>();
                        BossMotion.HitLog = new List<string>();
                        // 판정 상자: 몇 개를 어떻게 맞췄는지 적고, BOSS_HITBOX=1이면 반투명하게 그려 찍는다(모양에 맞는지 본다).
                        {
                            var motion = Object.FindAnyObjectByType<BossMotion>(FindObjectsInactive.Include);
                            bool show = System.Environment.GetEnvironmentVariable("BOSS_HITBOX") == "1";
                            foreach (var hits in new[] { motion != null ? motion.BossHits : null, motion != null ? motion.RobotHits : null })
                            {
                                if (hits == null) { BossMotion.HitLog.Add("판정 상자 없음"); continue; }
                                hits.ShowBoxes = show;
                                foreach (var part in hits.Parts)
                                {
                                    var size = Vector3.Scale(part.box.size, part.box.transform.lossyScale);
                                    BossMotion.HitLog.Add($"상자 {hits.name}	{part.name}	{part.kind}	크기 {size.x:0.0}×{size.y:0.0}×{size.z:0.0}m");
                                }
                            }
                        }
                        // 로봇 몸의 너비를 높이마다 잰다(보스의 대검이 비켜 갈 거리). 부품마다의 경계 상자로 어림한다. 검과 방패는 뺀다.
                        {
                            var arms = Object.FindAnyObjectByType<SkirmishMechArms>(FindObjectsInactive.Include);
                            if (arms != null)
                            {
                                var toward = session.State.gruntPosition - session.State.mech; toward.y = 0f; toward.Normalize();
                                var side = Vector3.Cross(Vector3.up, toward);
                                var width = new float[8]; var depth = new float[8];
                                foreach (var r in arms.GetComponentsInChildren<Renderer>())
                                {
                                    if (r.name.Contains("sword") || r.name.Contains("Sword") || r.name.Contains("Shield") || !r.enabled) continue;
                                    var b = r.bounds;
                                    for (int c = 0; c < 8; c++)
                                    {
                                        var corner = b.center + Vector3.Scale(b.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                                        var rel = corner - session.State.mech;
                                        int band = Mathf.Clamp((int)(rel.y / 5f), 0, 7);
                                        width[band] = Mathf.Max(width[band], Mathf.Abs(Vector3.Dot(rel, side)));
                                        depth[band] = Mathf.Max(depth[band], Vector3.Dot(rel, toward));
                                    }
                                }
                                for (int i = 0; i < 8; i++) BossMotion.MeetLog.Add($"몸 {i * 5}~{i * 5 + 5}m: 옆 {width[i]:0.0} 앞 {depth[i]:0.0}");
                            }
                        }
                        for (int i = 0; i < bones.Length; i++) before[i] = bones[i].localRotation;
                        int frame = 0, after = 0;
                        byte lastStage = 255;
                        // BOSS_FRONT=1이면 옆·위·손 대신 보스 정면에서 몸 전체만, BOSS_LIMB_LOG=1이면 strips/limbs-act2.csv를 적는다(2026-12-13).
                        var limbRows = LimbStart();
                        for (int tick = 0; tick < 3000 && after < 150; tick++)
                        {
                            if (tick % (every > 0 ? every : 5) == 0)
                            {
                                if (frontView) FrontShot($"strips/act2-front-{frame:000}");
                                else
                                {
                                var mid = (session.State.mech + session.State.gruntPosition) * 0.5f + Vector3.up * 17f;
                                float apart = Vector3.Distance(session.State.mech, session.State.gruntPosition);
                                var eye = mid + facing * new Vector3(Mathf.Max(62f, apart * 1.45f), 6f, 0f);
                                Pilot(false);
                                Look(eye, mid);
                                Hud(SkirmishSeat.Mech, true);
                                Shot($"strips/act2-side-{frame:000}", eye, mid, 50f);
                                // 위 뒤에서(로봇 등 뒤 높이): 대검이 로봇 몸을 뚫는지, 옆으로 지나가는지 본다.
                                var back = session.State.mech - session.State.gruntPosition; back.y = 0f;
                                var high = mid + back.normalized * 6f + Vector3.up * 85f;
                                Look(high, mid);
                                Shot($"strips/act2-top-{frame:000}", high, mid - Vector3.up * 17f, 45f);
                                // 로봇의 검 쥔 손을 가까이(오른쪽 앞에서): 검을 제대로 쥐었는지 본다.
                                if (mechArms != null && mechArms.SwordHand != null)
                                {
                                    var handAt = mechArms.SwordHand.position;
                                    var toBoss = session.State.gruntPosition - session.State.mech; toBoss.y = 0f; toBoss.Normalize();
                                    var near = handAt + Vector3.Cross(Vector3.up, toBoss) * 22f + toBoss * 14f + Vector3.up * 6f;
                                    Look(near, handAt);
                                    Shot($"strips/act2-hand-{frame:000}", near, handAt + Vector3.up * 4f, 50f);
                                    // 한 장만 손바닥 쪽(로봇 앞 왼쪽)에서: 손잡이가 접은 손가락 안을 지나는지 본다.
                                    if (frame == 170)
                                    {
                                        var palmSide = handAt - Vector3.Cross(Vector3.up, toBoss) * 10f + toBoss * 12f + Vector3.up * 2f;
                                        Look(palmSide, handAt);
                                        Shot($"strips/act2-palm-{frame:000}", palmSide, handAt, 40f);
                                    }
                                }
                                }
                                Look(MechEye(), Center() + Vector3.up * 6f);
                                Hud(SkirmishSeat.Mech);
                                if (mechArms != null) { mechArms.SetLocalPilot(true); mechArms.Apply(0f, true); }
                                Shot($"strips/act2-p1-{frame:000}", MechEye(), Center() + Vector3.up * 6f, 90f);
                                if (mechArms != null) { mechArms.SetLocalPilot(false); mechArms.Apply(0f, true); }
                                frame++;
                            }
                            var stepBefore = session.State.gruntStep;
                            Tick();
                            float worst = 0f; string which = "";
                            for (int i = 0; i < bones.Length; i++)
                            {
                                float angle = Quaternion.Angle(before[i], bones[i].localRotation);
                                if (angle > worst) { worst = angle; which = bones[i].name; }
                                before[i] = bones[i].localRotation;
                            }
                            LimbRow(limbRows, tick);
                            if (stepBefore != session.State.gruntStep && bossMotion != null)
                                jumps.Add($"act2	{tick * 0.02f:0.00}s	{stepBefore}->{session.State.gruntStep}	동작 {bossMotion.Shown}");
                            if (session.State.gruntBreaker != lastStage) { jumps.Add($"act2	{tick * 0.02f:0.00}s	단계 {(BreakerStage)session.State.gruntBreaker} ({session.State.gruntStep})"); lastStage = session.State.gruntBreaker; }
                            if (worst > 20f) jumps.Add($"act2	{tick * 0.02f:0.00}s	{stepBefore}->{session.State.gruntStep}	{worst:0}°	{which}");
                            if (session.State.swordBroken) after++;
                        }
                        if (limbRows != null) File.WriteAllLines(folder + "/strips/limbs-act2.csv", limbRows);
                        jumps.Add($"act2	frames={frame}");
                        // 칼끼리 맞대기: 틱마다 상체를 튼 각도, 두 날이 닿았는지, 대검이 로봇 몸에 들어간 깊이.
                        File.WriteAllLines(folder + "/strips/meet-act2.txt", BossMotion.MeetLog);
                        BossMotion.MeetLog = null;
                        // 판정 상자: 보스의 대검이 로봇의 무엇에 닿고 떨어졌는지.
                        File.WriteAllLines(folder + "/strips/hits-act2.txt", BossMotion.HitLog);
                        BossMotion.HitLog = null;
                    }
                    // 포의 과부하(BOSS_STRIP=burst): 열을 한계 바로 아래까지 채워 두고 한 발과 모아 쏘기를 시킨다. 달아오른 포가 모아 쏘기에서 터지고 휘청이는 것까지 찍는다.
                    void BurstStrip()
                    {
                        Special(GruntAttack.Shot, GruntAttack.ChargedShot);
                        Until(st => st.gruntIndex >= 0 && st.gruntStep == GruntStep.Idle, "과부하 앞");
                        var grunt = session.Grunt;
                        typeof(GruntDuel).GetProperty(nameof(GruntDuel.CannonHeat)).GetSetMethod(true).Invoke(grunt, new object[] { grunt.Spec.cannonHeatLimit - 0.5f });
                        session.ForceBossLine(0f, GruntAttack.Shot, GruntAttack.ChargedShot);
                        standOpen = true;
                        int frame = 0, after = 0;
                        // BOSS_FRONT=1, BOSS_LIMB_LOG=1(2026-12-13): 정면 사진과 strips/limbs-burst.csv.
                        var limbRows = LimbStart();
                        for (int tick = 0; tick < 4000 && after < 300; tick++)
                        {
                            if (tick % (every > 0 ? every : 5) == 0)
                            {
                                var mid = (session.State.mech + session.State.gruntPosition) * 0.5f + Vector3.up * 17f;
                                float apart = Vector3.Distance(session.State.mech, session.State.gruntPosition);
                                var eye = mid + facing * new Vector3(Mathf.Max(62f, apart * 1.45f), 6f, 0f);
                                if (frontView) FrontShot($"strips/burst-front-{frame:000}");
                                else
                                {
                                    Pilot(false);
                                    Look(eye, mid);
                                    Hud(SkirmishSeat.Mech, true);
                                    Shot($"strips/burst-side-{frame:000}", eye, mid, 50f);
                                }
                                Look(MechEye(), Center() + Vector3.up * 6f);
                                Hud(SkirmishSeat.Mech);
                                Shot($"strips/burst-p1-{frame:000}", MechEye(), Center() + Vector3.up * 6f, 90f);
                                frame++;
                            }
                            var burstStep = session.State.gruntStep;
                            Tick();
                            LimbRow(limbRows, tick);
                            if (burstStep != session.State.gruntStep && bossMotion != null)
                                jumps.Add($"burst	{tick * 0.02f:0.00}s	{burstStep}->{session.State.gruntStep}	동작 {bossMotion.Shown}");
                            if (session.Events.Any(e => e.Kind == SkirmishEventKind.BossCannonBurst)) jumps.Add($"burst	{tick * 0.02f:0.00}s	포가 터짐");
                            if (session.State.gruntCannonBroken) after++;
                        }
                        standOpen = false;
                        if (limbRows != null) File.WriteAllLines(folder + "/strips/limbs-burst.csv", limbRows);
                        jumps.Add($"burst	frames={frame}");
                    }
                    // 닿음 조사(BOSS_STRIP=contacts): 근접 공격마다 보스의 대검이나 발이 실제로 로봇의 무엇에 닿는지와 그 판정을 적는다. 사진은 찍지 않는다.
                    // 로봇은 제자리에 서서 세 가지로 받는다(surveyMode). 공격마다 두 번씩. strips/contacts.txt
                    void ContactSurvey()
                    {
                        var rows = new List<string> { $"닿음 판정 {(touchRules ? "켬" : "끔(시간으로 판정)")}", "공격	받기	거리	막기(쪽)/공격쪽	처음 닿음(단계, 남은 시간)	판정	규칙이 본 닿음	대검과 로봇 모델의 실제 거리(닿은 틱/뒤 세 틱, 0 = 겹침)" };
                        // BOSS_HITBOX=1이면 판정 상자를 그리고, 판정이 난 순간마다 옆에서 한 장 찍는다(strips/contacts/공격-받기-번째.png).
                        bool shoot = System.Environment.GetEnvironmentVariable("BOSS_HITBOX") == "1";
                        HitBody.ShowNew = shoot;
                        Directory.CreateDirectory(folder + "/strips/contacts");
                        if (shoot)
                        {
                            // 방패 상자가 펴진 방패와 맞는지: 서 있는 로봇을 앞쪽 비스듬히, 왼쪽(방패 쪽), 위에서 상자 없이 한 번, 상자를 그려 한 번 찍는다.
                            Special(GruntAttack.Slam);
                            surveyMode = "맞기";
                            Until(st => st.gruntIndex >= 0 && st.gruntStep == GruntStep.Idle, "방패 보기");
                            for (int i = 0; i < 3; i++) Tick();
                            var chest = session.State.mech + Vector3.up * 22f;
                            var ahead = SkirmishMath.Flat(session.State.gruntPosition - session.State.mech);
                            var rightSide = Vector3.Cross(Vector3.up, ahead);
                            var views = new (string name, Vector3 eye)[]
                            {
                                ("front", chest + (ahead - rightSide).normalized * 48f + Vector3.up * 4f),
                                ("left", chest - rightSide * 48f),
                                ("top", chest + Vector3.up * 50f - ahead * 6f),
                            };
                            foreach (bool boxes in new[] { false, true })
                                foreach (var v in views)
                                {
                                    foreach (var hb in Object.FindObjectsByType<HitBody>(FindObjectsSortMode.None)) hb.ShowBoxes = boxes;
                                    Pilot(false);
                                    Look(v.eye, chest);
                                    Hud(SkirmishSeat.Mech, true);
                                    Shot($"strips/contacts/robot-{v.name}-{(boxes ? "box" : "plain")}", v.eye, chest, 50f);
                                }
                            surveyMode = null;
                        }
                        var tries = new[] { GruntAttack.Slam, GruntAttack.Swing, GruntAttack.Kick, GruntAttack.LowCut, GruntAttack.Backhand, GruntAttack.Slide,
                            GruntAttack.TurnCut, GruntAttack.Sweep, GruntAttack.BigSlam, GruntAttack.JumpSlam, GruntAttack.Thrust, GruntAttack.Rush };
                        // BOSS_STRIP=contacts BOSS_SHIELD_REVIEW=1이면 막을 때 판의 각도와 실제 닿은 부위를 비교하고 옆에서 찍는다.
                        bool guardReview = System.Environment.GetEnvironmentVariable("BOSS_SHIELD_REVIEW") == "1";
                        if (guardReview) tries = new[] { GruntAttack.Swing, GruntAttack.Slide, GruntAttack.LowCut, GruntAttack.Backhand, GruntAttack.TurnCut, GruntAttack.Slam, GruntAttack.Sweep };
                        var plate = guardReview && mechArms != null ? mechArms.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.name == "Shield_Common_Center") : null;
                        if (plate != null && System.Environment.GetEnvironmentVariable("BOSS_SHIELD_ROLL") == "1")
                        {
                            // 자동 조작의 대기→막기→대기. 실제 LateUpdate와 같은 방식으로 팔만 움직인다.
                            Special(GruntAttack.Swing);
                            surveyMode = "맞기";
                            Until(st => st.gruntIndex >= 0 && st.gruntStep == GruntStep.Idle, "방패 회전");
                            surveyMode = null;
                            Pilot(false);
                            Hud(SkirmishSeat.Mech, true);
                            var target = session.State.mech + facing * new Vector3(-5f, 24f, 5f);
                            var eye = target + facing * new Vector3(-28f, 1f, 14f);
                            Look(eye, target);
                            mechArms.SetPose(false, Anseong.Pilot.PilotSide.Left, false);
                            mechArms.Apply(0f, true);
                            for (int i = 0; i < 80; i++)
                            {
                                mechArms.SetPose(i >= 12 && i < 54, Anseong.Pilot.PilotSide.Left, false);
                                mechArms.Apply(0.02f, false);
                                Shot($"strips/contacts/roll-{i:000}", eye, target, 46f);
                            }
                            return;
                        }
                        view.StepPreviewArms = System.Environment.GetEnvironmentVariable("BOSS_STEP_ARMS") == "1";
                        foreach (var a in tries)
                            foreach (var mode in new[] { "막기", "쳐내기", "맞기" })
                            {
                                Special(a);
                                surveyMode = mode;
                                try { Until(st => st.gruntAttack == a && st.gruntStep == GruntStep.Rise, a + " 예고"); }
                                catch (System.Exception) { rows.Add($"{a}	{mode}	나오지 않음"); surveyMode = null; continue; }
                                int verdicts = 0; string first = null; float distance = 0f; string guardText = "";
                                // 닿았다고 잰 틱과 그 뒤 세 틱에 보스의 대검과 로봇 모델 사이 실제 거리(겉면끼리, m. 0이면 겹침).
                                int gapLeft = 0, gapRow = -1; var gaps = new List<string>(); Vector3 gapAt = default; string gapText = "";
                                var robotRenderers = mechArms != null ? mechArms.GetComponentsInChildren<Renderer>(false) : new Renderer[0];
                                for (int tick = 0; tick < 1500 && verdicts < 2; tick++)
                                {
                                    var stepBefore = session.State.gruntStep;
                                    Tick();
                                    var st = session.State;
                                    if (gapLeft > 0 && bossMotion != null && bossMotion.SwordRenderer != null)
                                    {
                                        float g = MeshGap.Distance(MeshGap.Triangles(new[] { bossMotion.SwordRenderer }, gapAt, 5f), MeshGap.Triangles(robotRenderers, gapAt, 5f));
                                        gaps.Add(g < 0f ? "-" : g.ToString("0.00"));
                                        if (--gapLeft == 0)
                                        {
                                            gapText = $"{string.Join("/", gaps)}m";
                                            if (gapRow >= 0) { rows[gapRow] += "	" + gapText; gapRow = -1; gapText = ""; }
                                        }
                                    }
                                    if (stepBefore == GruntStep.Rise && st.gruntStep != GruntStep.Rise || stepBefore != GruntStep.Strike && st.gruntStep == GruntStep.Strike)
                                    {
                                        var gap = st.gruntPosition - st.mech; gap.y = 0f; distance = gap.magnitude;
                                    }
                                    bool strikeStep = st.gruntStep == GruntStep.Rise || st.gruntStep == GruntStep.Hold || st.gruntStep == GruntStep.Strike || stepBefore == GruntStep.Strike;
                                    if (bossMotion != null && strikeStep && first == null)
                                    {
                                        bool kick = a == GruntAttack.Kick;
                                        bool hit = kick ? bossMotion.LegHit : bossMotion.BladeHit;
                                        if (hit)
                                        {
                                            var c = kick ? bossMotion.LegHitContact : bossMotion.BladeHitContact;
                                            first = $"{c.part.name}({c.part.kind}) {stepBefore} {st.gruntImpactIn:0.00}s 깊이 {c.depth:0.0}";
                                            if (!guardReview && !kick && bossMotion.SwordRenderer != null)
                                            {
                                                gapAt = c.point; gaps.Clear();
                                                float g = MeshGap.Distance(MeshGap.Triangles(new[] { bossMotion.SwordRenderer }, gapAt, 5f), MeshGap.Triangles(robotRenderers, gapAt, 5f));
                                                gaps.Add(g < 0f ? "-" : g.ToString("0.00"));
                                                gapLeft = 3;
                                            }
                                        }
                                    }
                                    if (st.gruntStep == GruntStep.Strike) guardText = $"{(st.guarding ? st.guardSide.ToString() : "-")}/{st.gruntSide}";
                                    foreach (var e in session.Events)
                                    {
                                        string verdict = e.Kind == SkirmishEventKind.MechHit ? "맞음" : e.Kind == SkirmishEventKind.GruntBlocked ? "막음"
                                            : e.Kind == SkirmishEventKind.GruntPerfectBlock ? "쳐냄" : e.Kind == SkirmishEventKind.GruntWhiffed ? "헛침"
                                            : e.Kind == SkirmishEventKind.ThrustPassed ? "지나침" : null;
                                        if (verdict == null) continue;
                                        var boss = session.Boss;
                                        string ruled = boss != null && session.ContactRules ? $"{boss.LastTouch} {boss.LastTouchPart}" : "-";
                                        rows.Add($"{a}	{mode}	{distance:0.0}m	{guardText}	{first ?? "안 닿음"}	{verdict}	{ruled}" + (gapText.Length > 0 ? "	" + gapText : ""));
                                        if (gapLeft > 0) gapRow = rows.Count - 1;
                                        gapText = "";
                                        verdicts++; first = null;
                                        if (plate != null && verdicts == 1 && mode == "막기")
                                        {
                                            var target = st.mech + facing * new Vector3(-4f, 23f, 7f);
                                            var eye = target + facing * new Vector3(-39f, 5f, 20f);
                                            Pilot(false);
                                            Look(eye, target);
                                            Hud(SkirmishSeat.Mech, true);
                                            Shot($"strips/contacts/{a}-guard", eye, target, 50f);
                                            var normal = plate.transform.up;
                                            rows.Add($"판 {a} 지면과 이루는 각도 {Mathf.Acos(Mathf.Clamp01(Mathf.Abs(normal.y))) * Mathf.Rad2Deg:F1}°");
                                        }
                                        if (shoot)
                                        {
                                            foreach (var hb in Object.FindObjectsByType<HitBody>(FindObjectsSortMode.None)) hb.ShowBoxes = true;
                                            var mid = (st.mech + st.gruntPosition) * 0.5f + Vector3.up * 17f;
                                            var eye = mid + facing * new Vector3(Mathf.Max(62f, Vector3.Distance(st.mech, st.gruntPosition) * 1.45f), 6f, 0f);
                                            Pilot(false);
                                            Look(eye, mid);
                                            Hud(SkirmishSeat.Mech, true);
                                            string modeName = mode == "막기" ? "guard" : mode == "쳐내기" ? "parry" : "open";
                                            Shot($"strips/contacts/{a}-{modeName}-{verdicts}", eye, mid, 50f);
                                        }
                                    }
                                }
                                if (verdicts == 0) rows.Add($"{a}	{mode}	판정이 안 남");
                                surveyMode = null;
                            }
                        if (view.StepPreviewArms) rows[0] += " / 팔 이동 0.02초 간격";
                        view.StepPreviewArms = false;
                        File.WriteAllLines(folder + "/strips/contacts" + (touchRules ? "" : "-timer") + ".txt", rows);
                    }
                    // 환경 변수 BOSS_STRIP=cannon 이면 포격만 찍는다.
                    if (cannonOnly)
                    {
                        foreach (var asked in onlyStrips)
                        {
                            // slide@side3 처럼 적으면 쳐내졌을 때 그 튕겨나는 동작을 쓴다(파일 이름은 slide-side3).
                            var picked = asked.Split('@');
                            string which = picked[0];
                            BossMotion.ForceParry = picked.Length > 1 ? picked[1] : null;
                            if (which == "cannon") CannonStrip();
                            else if (which == "break") BreakStrip();
                            else if (which == "intro") IntroStrip();
                            else if (which == "finale") FinaleStrip();
                            else if (which == "act2") Act2Strip();
                            else if (which == "burst") BurstStrip();
                            else if (which == "move") MoveStrip();
                            else if (which == "fight") FightStrip();
                            else if (which == "contacts") ContactSurvey();
                            // quakehit, throwhit: 막지 않고 서서 맞는다.
                            else if (which == "quakehit") { standOpen = true; Strip("quakehit", GruntAttack.Quake); standOpen = false; }
                            else if (which == "throwhit") { standOpen = true; Strip("throwhit", GruntAttack.Throw); standOpen = false; }
                            // rushhit: 모아 돌진을 막지 않고 서서 맞는다(조종석에서 본 모습).
                            else if (which == "rushhit") { standOpen = true; Strip("rushhit", GruntAttack.Rush); standOpen = false; }
                            else if (lineStrips.TryGetValue(which, out var lineStrip)) lineStrip();
                            else if (DocStrip(which)) { }
                            else if (System.Enum.TryParse(which, true, out GruntAttack one)) Strip(asked.Replace('@', '-'), one);
                        }
                        BossMotion.ForceParry = null;
                        File.WriteAllLines(folder + "/strips/jumps-" + string.Join("-", onlyStrips) + (System.Environment.GetEnvironmentVariable("BOSS_FEET_FREE") == "1" ? "-free" : "") + ".txt", jumps);
                    }
                    else
                    {
                    // 발놀림: 막혀 튕겨난 보스가 일어나 로봇 둘레를 옆으로 돌고 다음 공격을 드는 데까지.
                    {
                        Special(GruntAttack.Slam);
                        Until(st => st.gruntIndex >= 0 && st.gruntStep == GruntStep.Stagger, "circle 튕겨남");
                        Until(st => st.gruntStep == GruntStep.Idle, "circle 일어남");
                        var rates = new List<string>();
                        for (int tick = 0; tick < 120; tick++)
                        {
                            if (tick % 5 == 0)
                            {
                                var mid = (session.State.mech + session.State.gruntPosition) * 0.5f + Vector3.up * 17f;
                                Pilot(false);
                                Look(mid + facing * new Vector3(0f, 55f, -45f), mid);
                                Hud(SkirmishSeat.Mech, true);
                                Shot($"strips/circle-top-{tick / 5:00}", mid + facing * new Vector3(0f, 55f, -45f), mid, 55f);
                                Look(MechEye(), Center() + Vector3.up * 6f);
                                Hud(SkirmishSeat.Mech, true);
                                Shot($"strips/circle-p1-{tick / 5:00}", MechEye(), Center() + Vector3.up * 6f, 90f);
                                if (bossMotion != null) rates.Add($"{session.State.gruntStep}:{bossMotion.MoveRate:0.00}/{bossMotion.Footfalls}");
                            }
                            Tick();
                        }
                        jumps.Add("circle	feet " + string.Join(" ", rates));
                    }
                    Walk("walkback", Vector3.back);
                    Walk("walkside", Vector3.right);
                    Strip("slam", GruntAttack.Slam);
                    Strip("swing", GruntAttack.Swing);
                    Strip("feint", GruntAttack.Feint);
                    Strip("aimheli", GruntAttack.AimHeli, GruntAttack.Slam);
                    Strip("swarm", GruntAttack.CallSwarm, GruntAttack.Slam);
                    Strip("bigslam", GruntAttack.BigSlam);
                    Strip("thrust", GruntAttack.Thrust);
                    CannonStrip();
                    File.WriteAllLines(folder + "/strips/jumps.txt", jumps);
                    }
                }

                RenderTexture.active = null;
                camera.targetTexture = null;
                camera.fieldOfView = 70f;
                Debug.Log($"{LogPrefix} BOSS_ACT1_CAPTURE_OK elapsed={session.State.elapsed:0.0} hull={session.State.hull:0} bossHp={session.State.gruntHp:0}");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }
    }
}
