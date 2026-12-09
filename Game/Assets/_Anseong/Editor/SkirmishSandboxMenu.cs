using System.IO;
using System.Linq;
using Anseong.Net;
using Anseong.Skirmish;
using Anseong.UI;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

namespace Anseong.EditorTools
{
    /// <summary>
    /// Z2 교전 회색 상자 씬(공중포대 사수 + 메카 + 일반병 둘). 건물은 확대 맵 좌표의 상자 대역이다.
    /// 씬 저장은 사람이 한다. 권장 위치: Assets/_Anseong/Scenes/Sandbox/Sandbox_Z2Skirmish.unity
    /// </summary>
    public static partial class SkirmishSandboxMenu
    {
        const string LogPrefix = "[SkirmishSandboxMenu]";
        const string DebugFolder = "Assets/_Anseong/Art/Debug";
        const string GruntFolder = "Assets/_Anseong/Art/Enemies/G01";
        const string GruntModel = GruntFolder + "/G01_fire.fbx";
        public const string ScenePath = "Assets/_Anseong/Scenes/Sandbox/Sandbox_Z2Skirmish.unity";
        public const string DuelScenePath = "Assets/_Anseong/Scenes/Sandbox/Sandbox_Scene1Duel.unity";
        /// <summary>성재 전달본(v066). 없으면 상자 로봇으로 만든다.</summary>
        const string RobotPrefab = "Assets/RobotDelivery_v066/Prefabs/Robot_v066_Shield_35m.prefab";
        const float RobotHeight = 35f;
        /// <summary>머리 뼈에서 조종사 눈까지(m, 35m 로봇 기준).</summary>
        static readonly Vector3 RobotEyeFromHead = new Vector3(0f, 1f, 1.5f);
        const float GruntPoseTime = 1.3f;   // 사격 클립에서 팔을 들고 조준하는 시점(초)

        [MenuItem("Anseong/Sandbox/Build Z2 Skirmish")]
        static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(out _, out _);
            Debug.Log($"{LogPrefix} Z2 교전 씬 생성 완료. {ScenePath}로 저장한 뒤 Play, 시작 화면에서 1(혼자) / 2(호스트 = 메카) / 3(클라이언트 = 공중포대)을 고르세요.");
        }

        static Material Mat(string name, string shaderName, Color color)
        {
            string path = $"{DebugFolder}/Skirmish_{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
            {
                // 이미 만든 재질도 색은 코드의 값으로 맞춘다(색을 바꾸면 다시 만들지 않아도 반영).
                material.SetColor("_BaseColor", color);
                material.color = color;
                return material;
            }
            // 에디터에서만 셰이더를 찾는다(런타임 Shader.Find 금지).
            // 맵 프로젝트는 기본 렌더링(Built-in)이라 URP 셰이더가 없다. 같은 역할의 기본 셰이더로 바꾼다.
            if (BuiltIn) shaderName = shaderName.EndsWith("/Unlit") ? "Unlit/Color" : "Standard";
            material = new Material(Shader.Find(shaderName));
            material.SetColor("_BaseColor", color);
            material.color = color;
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>URP 없이 기본 렌더링으로 도는 프로젝트인가(맵 프로젝트).</summary>
        static bool BuiltIn => UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null;

        const string BuiltInFolder = "Assets/_Anseong/Art/BuiltIn";

        /// <summary>
        /// URP 재질을 기본 렌더링용(Standard)으로 옮긴 사본을 만든다. 원본은 건드리지 않는다.
        /// URP 셰이더가 없는 프로젝트에서는 재질 값을 셰이더로 읽을 수 없어서 저장된 값을 직접 읽는다.
        /// </summary>
        static Material ToBuiltIn(Material source)
        {
            if (source == null) return null;
            if (!AssetDatabase.IsValidFolder(BuiltInFolder)) AssetDatabase.CreateFolder("Assets/_Anseong/Art", "BuiltIn");
            string path = $"{BuiltInFolder}/{source.name}_BuiltIn.mat";
            var made = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (made != null) return made;
            made = new Material(Shader.Find("Standard")) { name = source.name + "_BuiltIn" };
            var saved = new SerializedObject(source).FindProperty("m_SavedProperties");
            Texture Tex(string name)
            {
                var list = saved.FindPropertyRelative("m_TexEnvs");
                for (int i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue == name)
                        return list.GetArrayElementAtIndex(i).FindPropertyRelative("second.m_Texture").objectReferenceValue as Texture;
                return null;
            }
            float? Float(string name)
            {
                var list = saved.FindPropertyRelative("m_Floats");
                for (int i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue == name)
                        return list.GetArrayElementAtIndex(i).FindPropertyRelative("second").floatValue;
                return null;
            }
            Color? Col(string name)
            {
                var list = saved.FindPropertyRelative("m_Colors");
                for (int i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue == name)
                        return list.GetArrayElementAtIndex(i).FindPropertyRelative("second").colorValue;
                return null;
            }
            made.SetTexture("_MainTex", Tex("_BaseMap") ?? Tex("_MainTex"));
            made.color = Col("_BaseColor") ?? Col("_Color") ?? Color.white;
            var bump = Tex("_BumpMap");
            if (bump != null) { made.SetTexture("_BumpMap", bump); made.EnableKeyword("_NORMALMAP"); }
            var metal = Tex("_MetallicGlossMap");
            if (metal != null) { made.SetTexture("_MetallicGlossMap", metal); made.EnableKeyword("_METALLICGLOSSMAP"); }
            made.SetFloat("_Metallic", Float("_Metallic") ?? 0f);
            float smooth = Float("_Smoothness") ?? Float("_Glossiness") ?? 0.5f;
            made.SetFloat("_Glossiness", smooth);
            made.SetFloat("_GlossMapScale", smooth);
            var occlusion = Tex("_OcclusionMap");
            if (occlusion != null) made.SetTexture("_OcclusionMap", occlusion);
            var glow = Tex("_EmissionMap");
            var glowColor = Col("_EmissionColor") ?? Color.black;
            if (glow != null || glowColor.maxColorComponent > 0.01f)
            {
                made.SetTexture("_EmissionMap", glow);
                made.SetColor("_EmissionColor", glowColor);
                made.EnableKeyword("_EMISSION");
                made.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            AssetDatabase.CreateAsset(made, path);
            return made;
        }

        /// <summary>기본 렌더링 프로젝트에서, 이 물건이 쓰는 URP 재질을 Standard 사본으로 바꿔 끼운다.</summary>
        static void UseBuiltInMaterials(GameObject root)
        {
            if (!BuiltIn) return;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                renderer.sharedMaterials = renderer.sharedMaterials.Select(m => m != null && m.shader != null && m.shader.name == "Standard" ? m : ToBuiltIn(m)).ToArray();
        }

        static Material Lit(string name, Color color) => Mat(name, "Universal Render Pipeline/Lit", color);
        static Material Unlit(string name, Color color) => Mat(name, "Universal Render Pipeline/Unlit", color);

        static Transform Shape(PrimitiveType type, string name, Transform parent, Vector3 localPosition, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go.transform;
        }

        static Transform Box(string name, Transform parent, Vector3 localPosition, Vector3 size, Material material) =>
            Shape(PrimitiveType.Cube, name, parent, localPosition, size, material);

        static LineRenderer Tracer(string name, Transform parent, Material material, float width)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.startWidth = line.endWidth = width;
            line.sharedMaterial = material;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.enabled = false;
            return line;
        }

        /// <summary>Meshy 일반병 G01을 24m로 맞춰 세운다. 모델이 없으면 상자 대역.</summary>
        static void Grunt(Transform root, float height, Material fallback)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(GruntModel);
            if (model == null)
            {
                Box("Body proxy", root, new Vector3(0f, height * 0.5f, 0f), new Vector3(10f, height, 7f), fallback);
                return;
            }
            var importer = (ModelImporter)AssetImporter.GetAtPath(GruntModel);
            if (importer.animationType != ModelImporterAnimationType.Generic)
            {
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.importAnimation = true;
                importer.SaveAndReimport();
                model = AssetDatabase.LoadAssetAtPath<GameObject>(GruntModel);
            }
            string materialPath = GruntFolder + "/G01.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                string normalPath = GruntFolder + "/G01_normal.png";
                if (AssetImporter.GetAtPath(normalPath) is TextureImporter normal && normal.textureType != TextureImporterType.NormalMap)
                {
                    normal.textureType = TextureImporterType.NormalMap;
                    normal.SaveAndReimport();
                }
                // 기본 렌더링에서는 밝기를 올리고 테두리 빛을 내는 전용 셰이더를 쓴다(없으면 Standard).
                var rimLit = BuiltIn ? Shader.Find("Anseong/RimLit") : null;
                material = new Material(rimLit != null ? rimLit : Shader.Find(BuiltIn ? "Standard" : "Universal Render Pipeline/Lit"));
                material.SetTexture(BuiltIn ? "_MainTex" : "_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(GruntFolder + "/G01_base_color.png"));
                var bump = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
                if (bump != null) { material.SetTexture("_BumpMap", bump); material.EnableKeyword("_NORMALMAP"); }
                material.SetFloat(BuiltIn ? "_Glossiness" : "_Smoothness", 0.35f);
                // 기본 렌더링에서는 금속성이 높으면 흐린 하늘 아래에서 거의 검게 나온다.
                material.SetFloat("_Metallic", BuiltIn ? 0.15f : 0.6f);
                AssetDatabase.CreateAsset(material, materialPath);
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            instance.transform.SetParent(root, false);
            var clip = AssetDatabase.LoadAllAssetsAtPath(GruntModel).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            if (clip != null) clip.SampleAnimation(instance, Mathf.Min(GruntPoseTime, clip.length));
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>())
                renderer.sharedMaterials = renderer.sharedMaterials.Select(_ => material).ToArray();
            foreach (var skin in instance.GetComponentsInChildren<SkinnedMeshRenderer>()) skin.updateWhenOffscreen = true;
            if (RobotSandboxUtility.TryGetRendererBounds(instance, out var bounds) && bounds.size.y > 0.01f)
            {
                float scale = height / bounds.size.y;
                instance.transform.localScale = Vector3.one * scale;
                instance.transform.localPosition = new Vector3(0f, -bounds.min.y * scale, 0f);
            }
        }

        /// <summary>움직인 정점으로 잰 실제 높이(SkinnedMeshRenderer.bounds는 넉넉하게 잡혀 있어 쓰지 않는다).</summary>
        static bool MeasureHeight(GameObject root, out float min, out float max)
        {
            min = float.MaxValue; max = float.MinValue;
            var baked = new Mesh();
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (skin.sharedMesh == null) continue;
                skin.BakeMesh(baked, true);
                // 이 모델은 구운 정점에 렌더러의 배율(0.51)을 한 번 더 곱해야 실제 자리가 된다(머리 뼈 높이와 맞춰 확인).
                var matrix = skin.transform.localToWorldMatrix;
                foreach (var v in baked.vertices)
                {
                    float y = matrix.MultiplyPoint3x4(v).y;
                    if (y < min) min = y;
                    if (y > max) max = y;
                }
            }
            Object.DestroyImmediate(baked);
            return max > min;
        }

        static bool ArmBones(Transform robot, bool isLeft, out SkirmishMechArms.Arm arm)
        {
            string prefix = isLeft ? RobotSandboxUtility.LeftPrefix : RobotSandboxUtility.RightPrefix;
            var all = robot.GetComponentsInChildren<Transform>(true);
            Transform Bone(string suffix) => all.FirstOrDefault(t => t.name == prefix + suffix);
            arm = new SkirmishMechArms.Arm
            {
                upper = Bone(RobotSandboxUtility.ArmSuffix), fore = Bone(RobotSandboxUtility.ForeArmSuffix), hand = Bone(RobotSandboxUtility.HandSuffix),
            };
            if (arm.upper == null || arm.fore == null || arm.hand == null) return false;
            if (RobotArmSetup.TryMeasureFist(arm.hand, prefix, out _, out _, out var forward, out var back, out _))
            {
                arm.fistForwardLocal = forward; arm.fistBackLocal = back;
            }
            return true;
        }

        /// <summary>
        /// 성재 전달본 로봇을 35m로 줄여 세우고 팔을 연결한다. 프리팹 이름은 35m지만 실제 높이는 50.7m라서 잰 값으로 줄인다.
        /// </summary>
        /// <param name="eye">발밑에서 조종사 눈까지.</param>
        static SkirmishMechArms Robot(Transform mech, out Vector3 eye)
        {
            eye = new Vector3(0f, 30f, 0f);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RobotPrefab);
            if (prefab == null) return null;
            var robot = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            robot.transform.SetParent(mech, false);
            UseBuiltInMaterials(robot);
            if (!MeasureHeight(robot, out float min, out float max)) { Object.DestroyImmediate(robot); return null; }
            float scale = RobotHeight / (max - min);
            robot.transform.localScale = Vector3.one * scale;
            robot.transform.localPosition = new Vector3(0f, -min * scale, 0f);
            foreach (var skin in robot.GetComponentsInChildren<SkinnedMeshRenderer>()) skin.updateWhenOffscreen = true;
            if (!ArmBones(robot.transform, true, out var left) || !ArmBones(robot.transform, false, out var right))
            {
                Debug.LogWarning($"{LogPrefix} 로봇 팔 뼈를 찾지 못해 팔은 움직이지 않습니다.");
                return null;
            }
            var head = robot.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == RobotSandboxUtility.HeadBone);
            if (head != null) eye = mech.InverseTransformPoint(head.position) + RobotEyeFromHead;
            var arms = robot.AddComponent<SkirmishMechArms>();
            arms.Bind(mech, left, right, robot.GetComponentsInChildren<MonoBehaviour>(true).FirstOrDefault(c => c != null && c.GetType().Name == "ShieldController"));
            // 조종사가 방패를 든 동안 자기 화면에서만 쓰는 비치는 재질(방패가 보스를 가리지 않게).
            // 면은 거의 비우고 가장자리만 빛내는 셰이더(맨 앞의 한 겹만 그린다)를 쓴다. 없는 프로젝트(v2, URP)에서는
            // 양쪽에 다 있는, 색 하나로 비치게 그리는 셰이더로 대신한다(겹쳐 그려지는 면이 많아서 아주 옅게 둔다).
            string ghostPath = $"{DebugFolder}/Skirmish_ShieldGhost.mat";
            var ghostShader = Shader.Find("Anseong/ShieldGhost");
            bool rimGhost = ghostShader != null;
            if (!rimGhost) ghostShader = Shader.Find("Sprites/Default");
            var ghost = AssetDatabase.LoadAssetAtPath<Material>(ghostPath);
            if (ghost == null)
            {
                ghost = new Material(ghostShader);
                AssetDatabase.CreateAsset(ghost, ghostPath);
            }
            ghost.shader = ghostShader;
            ghost.renderQueue = -1;   // 셰이더가 정한 차례를 따른다
            ghost.color = rimGhost ? new Color(0.55f, 0.9f, 1f, 0.55f) : new Color(0.55f, 0.9f, 1f, 0.07f);
            EditorUtility.SetDirty(ghost);
            arms.BindShieldGhost(ghost);
            Debug.Log($"{LogPrefix} ROBOT_FIT 원래 높이 {max - min:F2} m → {RobotHeight} m (배율 {scale:F4}), 눈 {eye}, 차폐판 {(arms != null)}");
            return arms;
        }

        public static Vector3 LastMechEye { get; private set; } = new Vector3(0f, 30f, 0f);

        /// <summary>a에서 b까지 잇는 각진 막대.</summary>
        static void Bar(string name, Transform parent, Vector3 a, Vector3 b, float thickness, Material material)
        {
            var bar = Box(name, parent, (a + b) * 0.5f, new Vector3(thickness, thickness, Vector3.Distance(a, b)), material);
            bar.localRotation = Quaternion.LookRotation(b - a);
        }

        /// <summary>
        /// P1 조종석(사람 크기, 원점 = 조종사 발밑, 정면 = +Z). 적과 자기 팔이 눈보다 아래에 있으므로 앞 아래쪽은 비운다: 앞 창턱은 0.5m.
        /// 앞 창틀은 시안 C의 모델(Art/Cockpit, 출처.md)이다: 양옆 기둥, 위 아치와 아래 창턱의 가로 보, 그 사이의 유리. 모델이 없으면 막대로 대신한다.
        /// 계기판은 두지 않는다(선우 2026-12-09: "계기판 없이 깔끔하게"). 뒷벽, 지붕, 옆판, 발판은 아직 임시 상자다.
        /// </summary>
        /// <param name="hudMount">예전 계기판 글자가 붙던 자리(교전 시험 장면의 헤드셋 화면이 쓴다. 보스전은 쓰지 않는다).</param>
        static Transform Cockpit(out Transform hudMount)
        {
            var frame = Lit("CockpitFrame", new Color(0.24f, 0.27f, 0.3f));
            var root = new GameObject("Cockpit (P1)").transform;
            // 뒷벽은 눈(발밑 위 원점) 뒤 0.5m. 더 뒤로 두면 자기 로봇 몸통(v066 Spine)의 등 위쪽이 조종석 안으로 들어와
            // 뒤나 옆 아래를 볼 때 검은 덩어리로 보인다(2026-12-09 사진: 조종석 기준 z -1.14 ~ -0.52에 들어옴).
            const float half = 1.02f, back = -0.5f, front = 1.15f, top = 2.38f, sill = 0.5f;

            // 바닥판은 창턱 바로 밑까지 오고, 창턱 아래(바닥에서 sill까지)는 옆판과 같은 낮은 벽으로 막는다.
            // 예전에는 그 자리를 유리로 비워 발아래 앞이 내려다보였는데, 앞의 U자 틀 밑에 바닥이 없어 보여 어색했다(선우 2026-12-09).
            // 바닥판, 뒷벽, 옆 낮은 벽, 앞 낮은 벽은 창틀과 같은 결의 판 모델이다. 모델이 없으면 상자로 대신한다.
            // 바닥판의 청록 등은 앞(창 쪽) 변에, 낮은 벽들의 빛줄은 윗변에 오게 한다.
            // 낮은 벽은 앞과 양옆 모두 창턱 높이(sill)로 뒷벽부터 앞까지 이어 바닥을 빙 두른다.
            // 양옆이 뚫려 있으면 바닥 가장자리 밖이 바로 낭떠러지로 보여 위험해 보였다(선우 2026-12-09).
            const float floorFront = front, roofFront = front - 0.2f, wallHeight = top + 0.05f;
            float floorMid = (back + floorFront) * 0.5f, floorLength = floorFront - back;
            if (CockpitPanel("CockpitFloor", root, new Vector3(0f, 0f, floorMid), Vector3.up, Vector3.forward, new Vector2(2f * half, floorLength), true) == null)
                Box("Floor plate", root, new Vector3(0f, -0.03f, floorMid), new Vector3(2f * half, 0.06f, floorLength), frame);
            if (CockpitPanel("CockpitSide", root, new Vector3(0f, sill * 0.5f, front), Vector3.back, Vector3.up, new Vector2(2f * half, sill), true) == null)
                Box("Front low wall", root, new Vector3(0f, sill * 0.5f, front + 0.02f), new Vector3(2f * half, sill, 0.04f), frame);
            if (CockpitPanel("CockpitWall", root, new Vector3(0f, wallHeight * 0.5f, back), Vector3.forward, Vector3.up, new Vector2(2f * half + 0.08f, wallHeight), false) == null)
                Box("Rear wall", root, new Vector3(0f, 1.2f, back), new Vector3(2.1f, 2.4f, 0.06f), frame);
            foreach (float x in new[] { -half, half })
                if (CockpitPanel("CockpitSide", root, new Vector3(x, sill * 0.5f, (back + front) * 0.5f), new Vector3(-Mathf.Sign(x), 0f, 0f), Vector3.up, new Vector2(front - back, sill), true) == null)
                    Box("Side low wall", root, new Vector3(x + Mathf.Sign(x) * 0.02f, sill * 0.5f, (back + front) * 0.5f), new Vector3(0.04f, sill, front - back), frame);

            // 앞 창틀. 기둥은 휜 바깥쪽(빛줄이 붙은 짙은 뼈대 면)이 옆 바깥을, 흰 장갑 면이 조종사를 보게 놓는다.
            // 그러면 창이 가운데에서 넓어진다(시안 C의 모양). 한쪽을 놓아 보고 흰 면이 조종사를 못 보면 반대쪽을 놓는다:
            // 모델을 돌리기만 해서는 흰 면의 앞뒤를 못 바꾸므로, 맞게 놓인 쪽을 거울로 비춰 다른 쪽을 만든다.
            // 기둥의 양 끝은 가로 보 안으로 조금 들어가게(extra) 길게 둔다.
            var toPilot = new Vector3(0f, 0f, -1f);
            Transform Post(Transform parent, float x, out bool whiteToPilot) =>
                CockpitPart("CockpitPost", parent, new Vector3(x, sill, front), new Vector3(x, top, front - 0.2f), new Vector3(Mathf.Sign(x), 0f, 0f), 0.08f, toPilot, out whiteToPilot);
            var firstPost = Post(root, -half, out bool leftWhite);
            float baseX = -half;
            if (firstPost != null && !leftWhite)
            {
                Object.DestroyImmediate(firstPost.gameObject);
                firstPost = Post(root, half, out _);
                baseX = half;
            }
            var mirror = new GameObject("Post mirror (반대쪽 기둥의 거울)").transform;
            mirror.SetParent(root, false);
            mirror.localScale = new Vector3(-1f, 1f, 1f);
            var secondPost = firstPost != null ? Post(mirror, baseX, out _) : null;
            // 거울에 비친 쪽은 반대편이다. 보스전 화면 표시가 왼쪽·오른쪽 기둥의 빛줄 색을 바꾼다.
            var leftPost = baseX < 0f ? firstPost : secondPost;
            var rightPost = baseX < 0f ? secondPost : firstPost;
            LastLeftPost = leftPost != null ? leftPost.GetComponentsInChildren<Renderer>() : new Renderer[0];
            LastRightPost = rightPost != null ? rightPost.GetComponentsInChildren<Renderer>() : new Renderer[0];
            // 가로 보: 흰 면이 조종사를 보게(위 아치는 아래로 비스듬히, 아래 창턱은 위로 비스듬히). 빛줄은 흰 면에 수직인 면에 있어서
            // 빛줄 쪽을 둘 중 하나로 놓아 보고, 흰 면이 반대를 보면 다른 하나로 놓는다(가로 보는 좌우가 같아서 거울이 필요 없다).
            Transform Beam(Vector3 from, Vector3 to, Vector3 white)
            {
                var strip = Vector3.Cross((to - from).normalized, white).normalized;
                var beam = CockpitPart("CockpitBeam", root, from, to, strip, 0f, white, out bool whiteOk);
                if (beam != null && !whiteOk)
                {
                    Object.DestroyImmediate(beam.gameObject);
                    beam = CockpitPart("CockpitBeam", root, from, to, -strip, 0f, white, out _);
                }
                return beam;
            }
            var topBeam = Beam(new Vector3(-half - 0.08f, top, roofFront), new Vector3(half + 0.08f, top, roofFront), new Vector3(0f, -0.5f, -1f));
            var sillBeam = Beam(new Vector3(-half - 0.08f, sill, front), new Vector3(half + 0.08f, sill, front), new Vector3(0f, 0.5f, -1f));
            // 지붕은 유리이고 가장자리를 같은 가로 보로 두른다: 뒤(뒷벽 위)와 양옆. 판으로 덮으면 올려다볼 때 새까만 천장이 된다(2026-12-09 사진).
            var roofParts = new[]
            {
                Beam(new Vector3(-half - 0.08f, top, back + 0.06f), new Vector3(half + 0.08f, top, back + 0.06f), new Vector3(0f, -0.5f, 1f)),
                Beam(new Vector3(-half, top, back), new Vector3(-half, top, roofFront), new Vector3(1f, -1f, 0f)),
                Beam(new Vector3(half, top, back), new Vector3(half, top, roofFront), new Vector3(-1f, -1f, 0f)),
            };
            if (roofParts.Any(p => p == null))
            {
                foreach (var part in roofParts) if (part != null) Object.DestroyImmediate(part.gameObject);
                Box("Roof", root, new Vector3(0f, top + 0.04f, -0.15f), new Vector3(2.1f, 0.05f, 2.1f), frame);
            }
            if (firstPost == null || secondPost == null || topBeam == null || sillBeam == null)
            {
                foreach (var part in new[] { firstPost, secondPost, topBeam, sillBeam }) if (part != null) Object.DestroyImmediate(part.gameObject);
                Bar("Top front bar", root, new Vector3(-half, top, front - 0.2f), new Vector3(half, top, front - 0.2f), 0.08f, frame);
                Bar("Front sill", root, new Vector3(-half, sill, front), new Vector3(half, sill, front), 0.06f, frame);
                foreach (float x in new[] { -half, half }) Bar("Pillar", root, new Vector3(x, sill, front), new Vector3(x, top, front - 0.2f), 0.07f, frame);
            }
            // 유리: 기둥 사이 앞면 한 장. 면은 거의 비치고 하늘과 빛만 옅게 비친다.
            var glassMaterial = CockpitGlass();
            void Glass(string name, Vector3 from, Vector3 to)
            {
                var up = to - from;
                var pane = Box(name, root, (from + to) * 0.5f, new Vector3(2f * half, up.magnitude, 0.006f), glassMaterial);
                pane.localRotation = Quaternion.LookRotation(Vector3.Cross(Vector3.right, up).normalized, up.normalized);
            }
            Glass("Front glass", new Vector3(0f, sill, front), new Vector3(0f, top, front - 0.2f));
            // 옆 유리: 옆 낮은 벽 위에서 지붕까지, 뒷벽부터 기둥 앞까지 한 장씩(시안 C처럼 유리가 옆을 두른다). 지붕 유리는 보 위에 한 장.
            // 옆 유리는 앞 유리보다 조금 더 보이게 한다(알파 0.1). 거의 안 보이면 옆이 뚫린 것처럼 보인다. 앞 유리는 보스를 봐야 해서 옅게 둔다.
            var sideGlass = CockpitGlass("CockpitSideGlass", 0.1f);
            foreach (float x in new[] { -half, half })
                Box("Side glass", root, new Vector3(x + Mathf.Sign(x) * 0.02f, (sill + top) * 0.5f, (back + front - 0.15f) * 0.5f), new Vector3(0.006f, top - sill, front - 0.15f - back), sideGlass);
            if (!roofParts.Any(p => p == null))
                Box("Roof glass", root, new Vector3(0f, top + 0.05f, (back + roofFront) * 0.5f), new Vector3(2f * half, 0.006f, roofFront - back), glassMaterial);

            // 뒤로 빠지기 준비등 자리: 앞 낮은 벽 안쪽 면의 오른쪽 위. 등은 보스전 화면 표시가 그린다.
            // 눈에서 45도 넘게 아래라 세워 두면 납작하게 눌려 보인다. 눈 쪽으로 40도 젖혀 둔다(앞이 아래로 숙는 쪽).
            LastDashMount = new GameObject("Dash lamps mount").transform;
            LastDashMount.SetParent(root, false);
            LastDashMount.localPosition = new Vector3(0.55f, sill - 0.12f, front - 0.05f);
            LastDashMount.localRotation = Quaternion.Euler(40f, 0f, 0f);

            hudMount = new GameObject("HUD mount").transform;
            hudMount.SetParent(root, false);
            hudMount.localPosition = new Vector3(0f, 0.72f, 0.6f);
            hudMount.localRotation = Quaternion.Euler(50f, 0f, 0f);
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return root;
        }

        const string CockpitFolder = "Assets/_Anseong/Art/Cockpit/";
        /// <summary>조종석 빛줄의 평소 색(청록).</summary>
        static readonly Color CockpitGlow = new Color(0.3f, 0.86f, 0.95f) * 1.1f;
        /// <summary>마지막으로 만든 조종석의 왼쪽·오른쪽 기둥(보스전 화면 표시가 막을 쪽을 기둥 빛줄로 알린다). 모델이 없으면 빈 배열.</summary>
        public static Renderer[] LastLeftPost { get; private set; } = new Renderer[0];
        public static Renderer[] LastRightPost { get; private set; } = new Renderer[0];
        /// <summary>마지막으로 만든 조종석의 뒤로 빠지기 준비등 자리(앞 낮은 벽의 안쪽 면, 오른쪽 위).</summary>
        public static Transform LastDashMount { get; private set; }

        /// <summary>
        /// 창틀 부품 모델 하나(Art/Cockpit/name.fbx)를 a에서 b까지 눕힌다: 긴 축이 a→b, 길이가 두 점 사이에 extra를 더한 만큼이 되게 키운다.
        /// 빛줄 쪽(빛 질감에 칠해진 꼭짓점들이 몸통 가운데에서 벗어난 쪽)이 face를 보게 돌린다. 기둥은 빛줄이 휜 바깥쪽 면에 있다.
        /// whiteTo를 주면 흰 장갑 쪽(바탕색이 밝은 꼭짓점들이 벗어난 쪽)이 그쪽을 보는지 whiteFacing으로 알려 준다.
        /// 돌리기만 해서는 흰 면의 앞뒤를 고를 수 없어서, 틀리면 부르는 쪽이 거울로 비춘 자리를 쓴다.
        /// 모델이나 질감이 없으면 null.
        /// </summary>
        static Transform CockpitPart(string name, Transform parent, Vector3 a, Vector3 b, Vector3 face, float extra, Vector3 whiteTo, out bool whiteFacing)
        {
            whiteFacing = false;
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(CockpitFolder + name + ".fbx");
            string glowPath = CockpitFolder + name + "_emission.png", basePath = CockpitFolder + name + "_base_color.png";
            if (asset == null || !File.Exists(glowPath) || !File.Exists(basePath)) return null;
            var glow = new Texture2D(2, 2);
            glow.LoadImage(File.ReadAllBytes(glowPath));
            var paint = new Texture2D(2, 2);
            paint.LoadImage(File.ReadAllBytes(basePath));
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.name = name;
            model.transform.SetParent(parent, false);
            // 꼭짓점을 모델 뿌리 기준으로 옮겨 재고, 빛 질감이 칠해진 꼭짓점과 흰 장갑 꼭짓점을 따로 모은다.
            Vector3 sum = Vector3.zero, litSum = Vector3.zero, whiteSum = Vector3.zero, min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            int count = 0, litCount = 0, whiteCount = 0;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var toRoot = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var vertices = mesh.vertices;
                var uv = mesh.uv;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var p = toRoot.MultiplyPoint3x4(vertices[i]);
                    sum += p; count++;
                    min = Vector3.Min(min, p); max = Vector3.Max(max, p);
                    if (i >= uv.Length) continue;
                    if (glow.GetPixelBilinear(uv[i].x, uv[i].y).maxColorComponent > 0.3f) { litSum += p; litCount++; }
                    else if (paint.GetPixelBilinear(uv[i].x, uv[i].y).grayscale > 0.65f) { whiteSum += p; whiteCount++; }
                }
            }
            Object.DestroyImmediate(glow);
            Object.DestroyImmediate(paint);
            if (count == 0 || litCount == 0) { Object.DestroyImmediate(model); return null; }
            var size = max - min;
            int longAxis = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            var along = Vector3.zero;
            along[longAxis] = 1f;
            var lightSide = Vector3.ProjectOnPlane(litSum / litCount - sum / count, along).normalized;
            var direction = (b - a).normalized;
            var rotation = Quaternion.LookRotation(direction, Vector3.ProjectOnPlane(face, direction).normalized)
                * Quaternion.Inverse(Quaternion.LookRotation(along, lightSide));
            float scale = ((b - a).magnitude + extra) / size[longAxis];
            model.transform.localRotation = rotation;
            model.transform.localScale = Vector3.one * scale;
            model.transform.localPosition = (a + b) * 0.5f - rotation * ((min + max) * 0.5f * scale);
            var whiteSide = whiteCount > 0 ? Vector3.ProjectOnPlane(Vector3.ProjectOnPlane(whiteSum / whiteCount - sum / count, along), lightSide) : Vector3.zero;
            whiteFacing = whiteTo != Vector3.zero && Vector3.Dot(rotation * whiteSide, whiteTo) > 0f;

            UseCockpitMaterial(model, name);
            Debug.Log($"{LogPrefix} COCKPIT_PART {name} @{parent.name}: 긴 축 {"XYZ"[longAxis]}, 빛줄 쪽 {lightSide}, 흰 면 {whiteSide.normalized} (맞음 {whiteFacing}), 배율 {scale:0.000}, 빛 {litCount} 흰 {whiteCount} / {count}");
            return model.transform;
        }

        /// <summary>조종석 부품 모델에 재질(Art/Cockpit/name_* 질감)을 입히고 충돌체를 뗀다.</summary>
        static void UseCockpitMaterial(GameObject model, string name)
        {
            var material = ModelMaterial(CockpitFolder, name);
            // Meshy가 준 쇠 값(평균 0.3~0.5)대로 두면 흐린 하늘 아래 조종석 안쪽 면이 시안보다 훨씬 어둡게 보인다(2026-12-09 첫 사진).
            // 흰 장갑이 희게 보이도록 쇠 질감을 빼고 쇠 느낌을 낮게 고정한다.
            material.SetTexture("_MetallicGlossMap", null);
            material.DisableKeyword("_METALLICGLOSSMAP");
            material.SetFloat("_Metallic", 0.15f);
            material.SetFloat("_Glossiness", 0.4f);
            // 빛줄: 빛 질감은 흰 판(빛나는 자리만)이고 색은 여기서 정한다. 보스전 화면 표시가 기둥 빛줄을 붉게(막아라)·노랗게(비켜라) 바꿀 수 있게.
            // 다른 모델처럼 2.5배로 두면 눈앞 1m에서 하얗게 타 버린다. 청록으로 보이게 낮게 둔다.
            material.SetColor("_EmissionColor", CockpitGlow);
            EditorUtility.SetDirty(material);
            foreach (var renderer in model.GetComponentsInChildren<Renderer>()) renderer.sharedMaterial = material;
            foreach (var collider in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(collider);
        }

        /// <summary>
        /// 판 모양 부품(Art/Cockpit/name.fbx: 벽판, 옆판, 바닥판)을 놓는다. 가장 얇은 축이 두께이고, 빛 질감이 칠해진 쪽이 앞면이다.
        /// 앞면이 faceTo를, 판의 위쪽이 upTo를 보게 돌리고, 앞면의 가운데를 faceCenter에 둔다(판은 그 뒤로 붙는다).
        /// 가로·세로는 size에 맞춰 따로 늘이고, 두께는 둘 중 작은 배율을 쓴다.
        /// 판의 위쪽: lightsUp이면 앞면 안에서 빛이 몰린 쪽(옆판은 빛줄이 있는 윗변, 바닥판은 등이 있는 변), 아니면 모델의 위(+Y).
        /// 모델이나 빛 질감이 없으면 null.
        /// </summary>
        static Transform CockpitPanel(string name, Transform parent, Vector3 faceCenter, Vector3 faceTo, Vector3 upTo, Vector2 size, bool lightsUp)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(CockpitFolder + name + ".fbx");
            string glowPath = CockpitFolder + name + "_emission.png";
            if (asset == null || !File.Exists(glowPath)) return null;
            var glow = new Texture2D(2, 2);
            glow.LoadImage(File.ReadAllBytes(glowPath));
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.name = name;
            model.transform.SetParent(parent, false);
            Vector3 litSum = Vector3.zero, min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            int litCount = 0;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var toRoot = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var vertices = mesh.vertices;
                var uv = mesh.uv;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var p = toRoot.MultiplyPoint3x4(vertices[i]);
                    min = Vector3.Min(min, p); max = Vector3.Max(max, p);
                    if (i < uv.Length && glow.GetPixelBilinear(uv[i].x, uv[i].y).maxColorComponent > 0.3f) { litSum += p; litCount++; }
                }
            }
            Object.DestroyImmediate(glow);
            if (litCount == 0 || min.x > max.x) { Object.DestroyImmediate(model); return null; }
            var extent = max - min;
            var middle = (min + max) * 0.5f;
            int n = extent.x <= extent.y && extent.x <= extent.z ? 0 : extent.y <= extent.z ? 1 : 2;
            var lit = litSum / litCount - middle;
            float frontSign = lit[n] >= 0f ? 1f : -1f;
            var normal = Vector3.zero;
            normal[n] = frontSign;
            // 위쪽은 앞면 안의 두 축 가운데 하나(부호 포함)로 고른다. 가로·세로를 축마다 따로 늘이려면 축에 맞아야 한다.
            var wantUp = lightsUp ? lit : Vector3.up;
            wantUp[n] = 0f;
            int u = -1;
            for (int axis = 0; axis < 3; axis++)
                if (axis != n && (u < 0 || Mathf.Abs(wantUp[axis]) > Mathf.Abs(wantUp[u]))) u = axis;
            var up = Vector3.zero;
            up[u] = wantUp[u] < 0f ? -1f : 1f;
            int w = 3 - n - u;
            var rotation = Quaternion.LookRotation(faceTo.normalized, upTo.normalized) * Quaternion.Inverse(Quaternion.LookRotation(normal, up));
            var scale = Vector3.zero;
            scale[w] = size.x / extent[w];
            scale[u] = size.y / extent[u];
            scale[n] = Mathf.Min(scale[w], scale[u]);
            var frontMiddle = middle;
            frontMiddle[n] = frontSign > 0f ? max[n] : min[n];
            model.transform.localRotation = rotation;
            model.transform.localScale = scale;
            model.transform.localPosition = faceCenter - rotation * Vector3.Scale(frontMiddle, scale);
            UseCockpitMaterial(model, name);
            Debug.Log($"{LogPrefix} COCKPIT_PANEL {name}: 두께 축 {"XYZ"[n]}{(frontSign > 0f ? "+" : "-")}, 위 축 {"XYZ"[u]}{(up[u] > 0f ? "+" : "-")}, 두께 {extent[n] * scale[n]:0.000} m, 빛 {litCount}");
            return model.transform;
        }

        /// <summary>조종석 유리. 면은 거의 비치고(기본 알파 0.05) 매끈해서 하늘과 빛만 옅게 비친다.</summary>
        static Material CockpitGlass(string name = "CockpitGlass", float alpha = 0.05f)
        {
            var material = Lit(name, new Color(0.78f, 0.88f, 0.92f, alpha));
            if (BuiltIn)
            {
                // Standard의 Transparent: 면의 색은 알파만큼, 반사는 그대로 더한다.
                material.SetFloat("_Mode", 3f);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.DisableKeyword("_ALPHATEST_ON");
                material.DisableKeyword("_ALPHABLEND_ON");
                material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                material.SetFloat("_Glossiness", 0.93f);
                material.SetFloat("_Metallic", 0f);
            }
            else
            {
                // URP Lit의 투명(미리 곱한 알파: 반사는 남긴다).
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 1f);
                material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                material.SetFloat("_Smoothness", 0.93f);
            }
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        public static Transform LastCockpit { get; private set; }

        public static void Build(out SkirmishView view, out Camera camera) => Build(new SkirmishSettings(), out view, out camera);

        /// <summary>실제 맵(전시용 장면). 맵 프로젝트에만 있다.</summary>
        public const string MapScenePath = "Assets/MapShowcase/Scenes/Steelworks35m_Showcase.unity";
        public const string MapDuelScenePath = "Assets/_Anseong/Scenes/Sandbox/Scene1Duel_OnMap.unity";
        /// <summary>맵 장면에서 끌 검토용 물건(이름의 앞부분).</summary>
        static readonly string[] MapReviewRoots =
        {
            "Map35 review controls", "04 Scale proxies", "05 Routes", "06 Labels", "07 Reserved volumes",
            "08 Review cameras", "09 Control view frusta", "13 Scenario spatial rehearsal",
        };

        public static void Build(SkirmishSettings settings, out SkirmishView view, out Camera camera) => Build(settings, false, out view, out camera);

        /// <param name="settings">장면별 수치. 돌격형이 들어 있으면 돌격형 표시도 만든다.</param>
        /// <param name="onMap">회색 상자 배경 대신 실제 맵 장면을 겹쳐 쓴다(교전 장면에는 맵을 복사하지 않는다).</param>
        public static void Build(SkirmishSettings settings, bool onMap, out SkirmishView view, out Camera camera)
        {
            if (onMap && AssetDatabase.LoadAssetAtPath<SceneAsset>(MapScenePath) == null)
                throw new System.InvalidOperationException($"맵 장면이 없습니다: {MapScenePath} (맵 프로젝트에서만 됩니다)");
            if (!AssetDatabase.IsValidFolder(DebugFolder)) AssetDatabase.CreateFolder("Assets/_Anseong/Art", "Debug");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var concrete = Lit("Ground", new Color(0.23f, 0.24f, 0.25f));
            var yard = Lit("Yard", new Color(0.33f, 0.33f, 0.31f));
            var building = Lit("Building", new Color(0.36f, 0.27f, 0.22f));
            var steel = Lit("MechSteel", new Color(0.12f, 0.42f, 0.47f));
            var enemy = Lit("EnemyProxy", new Color(0.12f, 0.1f, 0.1f));
            var hot = Unlit("Hot", new Color(1f, 0.45f, 0.08f));
            var danger = Unlit("Danger", new Color(1f, 0.12f, 0.05f));
            var white = Unlit("Missile", new Color(0.95f, 0.95f, 0.9f));
            var tracer = Unlit("Tracer", new Color(1f, 0.9f, 0.4f));
            var lamp = Unlit("FurnaceLamp", new Color(0.2f, 0.9f, 0.3f));

            Transform furnaceLamp = null;
            if (onMap)
            {
                new GameObject("Map loader").AddComponent<SkirmishMapLoader>().Bind(MapScenePath, MapReviewRoots);
            }
            else
            {
            var sun = new GameObject("Overcast key light").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.1f; sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, 150f, 0f);

            var world = new GameObject("Z2 graybox world (확대 맵 좌표 대역)").transform;
            Box("Ground", world, new Vector3(0f, -0.5f, 330f), new Vector3(1200f, 1f, 1200f), concrete);
            Box("Z2 yard X-110..110 Z180..360", world, new Vector3(0f, 0.02f, 270f), new Vector3(220f, 0.05f, 180f), yard);
            Box("Connector 1 X-16..16 Z100..180", world, new Vector3(0f, 0.02f, 140f), new Vector3(32f, 0.05f, 80f), yard);
            Box("B04 steelmaking hall 79.6x46.7x73", world, new Vector3(85f, 23.35f, 145f), new Vector3(79.6f, 46.7f, 73f), building);
            Box("B05 rolling mill 75x21.5x112", world, new Vector3(-155f, 10.75f, 235f), new Vector3(75f, 21.5f, 112.4f), building);
            Box("B06 silos 31x25.7x25", world, new Vector3(-155f, 12.85f, 340f), new Vector3(30.8f, 25.7f, 25.5f), building);
            Box("B07 crane beam 116 wide 68 high", world, new Vector3(90f, 64f, 555f), new Vector3(116f, 8f, 20f), Lit("Crane", new Color(0.8f, 0.6f, 0.1f)));
            foreach (float x in new[] { 34f, 146f })
                Box("B07 crane leg", world, new Vector3(x, 30f, 555f), new Vector3(6f, 60f, 6f), Lit("Crane", Color.yellow));
            Box("B08 blast furnace 103x90x104", world, new Vector3(100f, 45f, 715f), new Vector3(103f, 90f, 104f), building);
            furnaceLamp = Shape(PrimitiveType.Sphere, "B08 furnace status lamp", world, new Vector3(100f, 60f, 660f), Vector3.one * 16f, lamp);
            }

            var mech = new GameObject("Mech 35m").transform;
            var mechArms = Robot(mech, out var mechEye);
            LastMechEye = mechEye;
            if (mechArms != null && settings.swordDamage > 0f) RobotSword(mech, mechArms);
            Transform rightArm = null, leftArm = null;
            if (mechArms == null)
            {
            Box("Torso", mech, new Vector3(0f, 21f, 0f), new Vector3(11f, 12f, 5f), steel);
            foreach (float x in new[] { -3.2f, 3.2f }) Box("Leg", mech, new Vector3(x, 7.5f, 0f), new Vector3(3.6f, 15f, 4.5f), steel);
            rightArm = new GameObject("Right arm pivot (cannon)").transform;
            rightArm.SetParent(mech, false); rightArm.localPosition = new Vector3(7f, 26f, 0f);
            Box("Forearm cannon", rightArm, new Vector3(0f, 0f, 6.5f), new Vector3(2.4f, 2.4f, 13f), steel);
            leftArm = new GameObject("Left arm pivot (shield)").transform;
            leftArm.SetParent(mech, false); leftArm.localPosition = new Vector3(-7f, 26f, 0f);
            Box("Forearm", leftArm, new Vector3(0f, 0f, 5f), new Vector3(2.2f, 2.2f, 10f), steel);
            Box("Shield", leftArm, new Vector3(0f, 0f, 10.5f), new Vector3(8f, 10f, 0.8f), Lit("Shield", new Color(0.2f, 0.7f, 0.75f)));
            }

            var enemyRoots = new Transform[2];
            var glows = new Renderer[2];
            for (int i = 0; i < 2; i++)
            {
                enemyRoots[i] = new GameObject(i == 0 ? "G3 grunt (정면)" : "G4 grunt (고로 포격)").transform;
                Grunt(enemyRoots[i], settings.enemyHeight, enemy);
                glows[i] = Shape(PrimitiveType.Sphere, i == 0 ? "G3 muzzle glow" : "G4 muzzle glow", null, Vector3.zero, Vector3.one * 2f,
                    i == 0 ? hot : danger).GetComponent<Renderer>();
                glows[i].enabled = false;
            }

            var viewRoot = new GameObject("Skirmish view");
            var bigShell = Shape(PrimitiveType.Sphere, "Big shell template", viewRoot.transform, Vector3.zero, Vector3.one * 6f, hot);
            var furnaceShell = Shape(PrimitiveType.Sphere, "Furnace shell template", viewRoot.transform, Vector3.zero, Vector3.one * 5f, danger);
            var missile = Box("Missile template", viewRoot.transform, Vector3.zero, new Vector3(1.4f, 1.4f, 7f), white);
            foreach (var template in new[] { bigShell, furnaceShell, missile }) template.gameObject.SetActive(false);

            // 공중포대 조종석. 사수 머리가 원점이고, 아래·앞 시야가 핵심이라 앞쪽 바닥은 비운다
            // (첫 캡처에서 바닥판이 메카와 G3를 가렸다). 바깥에서 보이는 큰 몸체는 뒤 아래에 둔다.
            var gunner = new GameObject("Gunship cockpit (P2)").transform;
            // 숙인 각도는 헬기를 놓은 뒤에 준다(상자 조종석은 숙이지 않는다).
            gunner.SetPositionAndRotation(settings.gunnerPost, Quaternion.Euler(0f, settings.gunnerYaw, 0f));
            Box("Rear footplate", gunner, new Vector3(0f, -1.5f, -0.6f), new Vector3(1.6f, 0.08f, 1.4f), steel);
            // 보스전의 P2는 싸움을 가파르게 내려다봐서 앞으로 뻗은 옆 틀이 보스를 가로지른다. 그 장면에서는 뺀다.
            if (!SkirmishSettings.IsBoss(settings, 0))
                foreach (float x in new[] { -0.9f, 0.9f })
                    Box("Side frame", gunner, new Vector3(x, -0.75f, 0.5f), new Vector3(0.06f, 0.06f, 2.2f), steel);
            Box("Hull", gunner, new Vector3(0f, -2.8f, -4f), new Vector3(5f, 1.6f, 7f), steel);
            var barrel = new GameObject("Cannon pivot").transform;
            barrel.SetParent(gunner, false); barrel.localPosition = new Vector3(0.7f, -0.9f, 0.5f);
            Box("Cannon barrel", barrel, new Vector3(0f, 0f, 1.6f), new Vector3(0.22f, 0.22f, 3f), steel);
            // 보스전의 P2는 싸움을 가파르게 내려다봐서 포신이 눈앞을 가로지른다. 더 아래 오른쪽으로 내린다.
            if (SkirmishSettings.IsBoss(settings, 0)) barrel.localPosition = new Vector3(1.3f, -1.9f, 0.2f);
            // 보스전의 P2는 헬기를 탄다(모델이 있으면 상자 조종석을 헬기로 바꾼다).
            if (SkirmishSettings.IsBoss(settings, 0)) FightLights(settings);
            if (SkirmishSettings.IsBoss(settings, 0) && Helicopter(gunner, barrel))
                gunner.rotation = Quaternion.Euler(settings.gunnerPitch, settings.gunnerYaw, 0f);

            view = viewRoot.AddComponent<SkirmishView>();
            view.Bind(mech, rightArm, leftArm, enemyRoots, glows, bigShell, furnaceShell, missile,
                Tracer("Cannon tracer", viewRoot.transform, tracer, 0.7f), Tracer("Mech gun tracer", viewRoot.transform, tracer, 1.2f),
                furnaceLamp != null ? furnaceLamp.GetComponent<Renderer>() : null, gunner, barrel);
            view.BindMechArms(mechArms);

            if (settings.grunts != null && settings.grunts.Length > 0)
            {
                bool isBoss = SkirmishSettings.IsBoss(settings, 0);
                var gruntRoot = new GameObject(isBoss ? "Boss (보스)" : "Charger grunt (돌격형)").transform;
                if (isBoss)
                {
                    view.BindBossPuppet(Boss(gruntRoot, settings.gruntHeight, enemy));
                    // 줄 파일(ST_n)의 박자를 보스 규칙에 넣는다. 그 줄의 일격은 규칙의 시간 대신 줄 파일 속 박자로 든다.
                    BossMotionChains.FillTimes(settings, gruntRoot.GetComponentInChildren<BossMotion>(true));
                    var weak =Shape(PrimitiveType.Sphere, "Boss weak point marker (약점 표시)", null, Vector3.zero, Vector3.one * 1.5f, Unlit("WeakPoint", new Color(0.3f, 0.95f, 0.45f)));
                    weak.gameObject.SetActive(false);
                    view.BindWeakMarker(weak);
                    // 준비 장면에서 P2가 쏴 보는 폐차 셋(임시 상자). 그 장면에서만 보인다.
                    var wreckMaterial = Lit("Wreck", new Color(0.32f, 0.2f, 0.12f));
                    var wreckRoots = new Transform[settings.wrecks != null ? settings.wrecks.Length : 0];
                    for (int i = 0; i < wreckRoots.Length; i++)
                    {
                        wreckRoots[i] = Box("Wreck " + (i + 1) + " (폐차, 임시)", null, settings.wrecks[i] + Vector3.up * 2f, new Vector3(5f, 4f, 10f), wreckMaterial);
                        wreckRoots[i].rotation = Quaternion.Euler(0f, settings.mechYaw + 25f * (i - 1), 6f * (i - 1));
                        wreckRoots[i].gameObject.SetActive(false);
                    }
                    view.BindWrecks(wreckRoots);
                }
                else Grunt(gruntRoot, settings.gruntHeight, enemy);
                var telegraph = Shape(PrimitiveType.Sphere, "Charger telegraph glow", null, Vector3.zero, Vector3.one * 3f, danger).GetComponent<Renderer>();
                var guardPlate = Box("Charger guard plate", null, Vector3.zero, new Vector3(13f, 12f, 1.2f), Lit("GuardPlate", new Color(0.05f, 0.05f, 0.06f))).GetComponent<Renderer>();
                telegraph.enabled = guardPlate.enabled = false;
                view.BindGrunt(gruntRoot, telegraph, guardPlate);
                // 둘이 같이 오는 장면: 뒤에서 기다리는 적을 하나 더 세운다.
                if (settings.grunts.Any(w => w.withPrevious))
                {
                    var backRoot = new GameObject("Charger grunt waiting (기다리는 돌격형)").transform;
                    Grunt(backRoot, settings.gruntHeight, enemy);
                    backRoot.gameObject.SetActive(false);
                    view.BindGruntBack(backRoot);
                }
            }

            // XR 리그: 자리에 맞춰 SkirmishLocalInput이 옮긴다. 헤드셋이 없으면 같은 카메라를 마우스로 돌린다.
            var rig = new GameObject("XR Origin (Skirmish)");
            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(rig.transform, false);
            camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.transform.SetParent(offset.transform, false);
            camera.gameObject.AddComponent<AudioListener>();
            camera.nearClipPlane = 0.1f; camera.farClipPlane = onMap ? 9000f : 1500f; camera.fieldOfView = 70f;
            var origin = rig.AddComponent<XROrigin>();
            origin.CameraFloorOffsetObject = offset;
            origin.Camera = camera;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            var driver = camera.gameObject.AddComponent<TrackedPoseDriver>();
            driver.positionInput = new InputActionProperty(new InputAction("Head position", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
            driver.rotationInput = new InputActionProperty(new InputAction("Head rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
            var mechFacing = Quaternion.Euler(0f, settings.mechYaw, 0f);
            rig.transform.SetPositionAndRotation(settings.mechStart + mechFacing * mechEye, mechFacing);

            var handMaterial = Unlit("Hand", new Color(0.3f, 0.9f, 1f));
            var leftHand = Box("Left hand marker", rig.transform, Vector3.zero, new Vector3(0.06f, 0.06f, 0.12f), handMaterial);
            var rightHand = Box("Right hand marker", rig.transform, Vector3.zero, new Vector3(0.06f, 0.06f, 0.12f), handMaterial);
            var aimLine = Tracer("Right hand aim line", rig.transform, Unlit("AimLine", new Color(1f, 0.35f, 0.2f)), 0.02f);
            var pointerLine = Tracer("Left hand pointer line", rig.transform, Unlit("PointerLine", new Color(0.3f, 0.8f, 1f)), 0.02f);
            aimLine.endWidth = pointerLine.endWidth = 0.6f;

            var input = viewRoot.AddComponent<SkirmishLocalInput>();
            input.Bind(rig.transform, offset.transform, camera.transform, leftHand, rightHand, aimLine, pointerLine);
            input.BindMech(mechArms, mechEye);
            var cockpit = Cockpit(out var hudMount);
            LastCockpit = cockpit;
            var headMeshes = mech.GetComponentsInChildren<Renderer>(true).Where(r => r.name.EndsWith("_Head")).ToArray();
            input.BindCockpit(cockpit, headMeshes);
            input.MechYaw = settings.mechYaw;
            input.PlaceCockpit(settings.mechStart + mechFacing * mechEye, true);
            var hud = viewRoot.AddComponent<SkirmishHud>();
            hud.Bind(rig.transform, camera.transform);
            hud.BindCockpit(hudMount);
            // 보스전은 얇은 줄 화면 표시만 쓴다. 홀로그램 계기는 보스 둘레에 뜨는 표시(속임 베기의 쪽, 딱 맞춰 막을 때)만 켠다.
            bool bossScene = SkirmishSettings.IsBoss(settings, 0);
            var holo = viewRoot.AddComponent<MechHoloHud>();
            holo.Bind(cockpit, camera.transform, mechArms);
            holo.BindGlow(Shader.Find("Anseong/HoloUI"));
            holo.SetCuesOnly(bossScene);
            // 테두리 빛이 되는 프로젝트(기본 렌더링)에서는 예고용 빨간 공을 뺀다: 몸의 붉은 빛과 표적 테두리로 충분하다.
            view.TelegraphGlow = !BuiltIn;
            if (holo != null) hud.BindHolo(holo);
            if (bossScene)
            {
                var bossHud = viewRoot.AddComponent<BossFightHud>();
                bossHud.Bind(rig.transform, camera.transform);
                bossHud.BindCockpit(cockpit, LastLeftPost, LastRightPost, LastDashMount);
                hud.BindBossHud(bossHud);
            }

            // 헤드셋을 쓴 채 값을 바꾸고 확인 결과를 적는 메뉴. 오른손 B는 P2의 잠금 취소라서 왼손 메뉴 버튼으로 연다.
            var tuning = SceneSetupMenu.AddTuningMenu(camera.transform, null);
            var tuningFields = new SerializedObject(tuning);
            var toggles = tuningFields.FindProperty("toggleBindings");
            string[] toggleKeys = { "<XRController>{LeftHand}/menu", "<XRController>{LeftHand}/menuButton", "<Keyboard>/f1" };
            toggles.arraySize = toggleKeys.Length;
            for (int i = 0; i < toggleKeys.Length; i++) toggles.GetArrayElementAtIndex(i).stringValue = toggleKeys[i];
            tuningFields.FindProperty("keysHint").stringValue = "왼손 메뉴 버튼(F1) 닫기    스틱 ↑↓ 고르기    ←→ 바꾸기    A(Backspace) 처음 값으로";
            tuningFields.ApplyModifiedPropertiesWithoutUndo();
            input.BindMenu(tuning);

            // 접속: 기존 세션·운영자 시작 화면을 그대로 쓴다(1 = 혼자, 2 = 호스트·메카, 3 = 클라이언트·공중포대).
            var sessionObject = new GameObject("Network Session");
            var network = sessionObject.AddComponent<NetworkManager>();
            var transport = sessionObject.AddComponent<UnityTransport>();
            network.NetworkConfig ??= new NetworkConfig();
            network.NetworkConfig.NetworkTransport = transport;
            sessionObject.AddComponent<SessionBootstrap>();
            sessionObject.AddComponent<OperatorStartScreen>();

            var serverObject = new GameObject("Skirmish Server");
            serverObject.AddComponent<NetworkObject>();
            var server = serverObject.AddComponent<SkirmishServer>();
            server.Bind(view, input, hud);
            // 실제 장면은 보스전 앞의 장면들을 거친다(운영자가 N으로 넘긴다). 사진을 찍는 쪽과 테스트는 보스전부터 시작한다.
            if (bossScene)
            {
                var played = JsonUtility.FromJson<SkirmishSettings>(JsonUtility.ToJson(settings));
                played.intro = true;
                server.Configure(played);
            }
            else server.Configure(settings);
            server.BindSound(Sound(viewRoot, bossScene));
            server.BindEffects(Effects(viewRoot));

            view.Show(new SkirmishSession(settings), Vector3.forward, 0f);
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
        }

        const string ClipFolder = "Assets/_Anseong/Audio/Clips/";

        /// <summary>소리 파일 하나(mp3 또는 ogg).</summary>
        static AudioClip Clip(string name) =>
            AssetDatabase.LoadAssetAtPath<AudioClip>(ClipFolder + name + ".mp3") ?? AssetDatabase.LoadAssetAtPath<AudioClip>(ClipFolder + name + ".ogg");

        /// <summary>
        /// volume은 "기준 크기의 몇 배로 들리게 할까"다. 파일마다 녹음된 크기가 달라서, 파일의 크기를 재어 맞추는 배수(gains)를 같이 넣는다.
        /// </summary>
        static SkirmishSound.Cue Cue(float volume, float pitch, params string[] names)
        {
            var clips = names.Select(Clip).Where(c => c != null).ToArray();
            if (clips.Length < names.Length) Debug.LogWarning("소리 파일이 없다: " + string.Join(", ", names));
            return new SkirmishSound.Cue { clips = clips, gains = clips.Select(SkirmishSound.Level).ToArray(), volume = volume, pitch = pitch };
        }

        /// <summary>소리 재생기를 붙이고 Audio/Clips의 파일을 꽂는다. 크기는 파일마다 달라서 여기서 맞춘다.</summary>
        const string EffectFolder = "Assets/_Anseong/Art/Effects/";

        /// <summary>효과 그림 하나로 재질을 만든다(있으면 그것을 쓴다). 밝게 더하는 것(additive)과 가리는 것(alpha).</summary>
        static Material EffectMaterial(string texture, bool additive)
        {
            var image = AssetDatabase.LoadAssetAtPath<Texture2D>(EffectFolder + "Kenney/" + texture + ".png");
            if (image == null) { Debug.LogWarning("[Effects] 그림이 없다: " + texture); return null; }
            Directory.CreateDirectory(EffectFolder + "Materials");
            string path = EffectFolder + "Materials/" + texture + (additive ? "_add" : "_alpha") + ".mat";
            var shader = Shader.Find(additive ? "Legacy Shaders/Particles/Additive" : "Legacy Shaders/Particles/Alpha Blended");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, path); }
            material.shader = shader;
            material.mainTexture = image;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>불꽃, 연기, 먼지. 그림은 Art/Effects(출처.md)에서 온다.</summary>
        static SkirmishEffects Effects(GameObject viewRoot)
        {
            var effects = viewRoot.AddComponent<SkirmishEffects>();
            Material[] All(bool additive, params string[] names) => names.Select(n => EffectMaterial(n, additive)).Where(m => m != null).ToArray();
            // 늘어나는 그림(불꽃 줄기, 포구 화염)은 날아가는 방향이 그림의 가로다. 원본은 세로라서 눕힌 것(_h)을 쓴다.
            effects.spark = EffectMaterial("trace_01_h", true);
            // 섬광은 터지는 모양만 쓴다(네 갈래 별 모양은 마법처럼 보여서 뺐다).
            effects.flash = All(true, "scorch_01", "scorch_02");
            effects.glow = EffectMaterial("flare_01", true);
            effects.muzzle = EffectMaterial("muzzle_02_h", true);
            effects.fire = All(true, "fire_01", "fire_02", "flame_03");
            effects.ring = EffectMaterial("circle_03", true);
            effects.smoke = All(false, "smoke_04", "smoke_05", "smoke_07", "smoke_08");
            effects.debris = All(false, "dirt_01", "dirt_02", "dirt_03");
            EditorUtility.SetDirty(effects);
            return effects;
        }

        static SkirmishSound Sound(GameObject viewRoot, bool boss)
        {
            // 긴 파일은 통째로 올리지 않고 흘려서 튼다. 음악과 그 겹은 같은 순간에 시작해야 하므로 미리 올려 둔다(압축된 채로).
            foreach (var (path, type) in new[]
            {
                ("Music/layer_dark_drone_140.ogg", AudioClipLoadType.CompressedInMemory),
                ("Music/layer_drums_a_140.ogg", AudioClipLoadType.CompressedInMemory),
                ("Music/layer_drums_b_140.ogg", AudioClipLoadType.CompressedInMemory),
            })
            {
                var importer = AssetImporter.GetAtPath(ClipFolder + path) as AudioImporter;
                if (importer == null) continue;
                var sample = importer.defaultSampleSettings;
                if (sample.loadType == type && importer.loadInBackground == false) continue;
                sample.loadType = type;
                importer.defaultSampleSettings = sample;
                importer.loadInBackground = false;
                importer.SaveAndReimport();
            }
            var sound = viewRoot.AddComponent<SkirmishSound>();
            sound.SetMusic(boss);
            // 아래 숫자는 "기준 크기의 몇 배"다(파일의 크기는 Cue가 재어 맞춘다). 싸움의 중심(맞음, 막음, 포)이 1 안팎, 걸음과 관절은 그 절반, 신호음은 더 작게.
            // 음악: 어둡게 깔리는 곡 하나에 북이 2막과 3막에서 한 겹씩 얹힌다. 셋 다 빠르기 140에 길이가 박자에 딱 맞는다(크기는 파일에서 이미 맞췄다).
            sound.music = Cue(1f, 1f, "Music/layer_dark_drone_140");
            sound.musicLayers = new[] { Cue(1f, 1f, "Music/layer_drums_a_140"), Cue(1f, 1f, "Music/layer_drums_b_140") };
            sound.ambience = Cue(0.6f, 1f, "Ambience/factory_fans_loop");
            sound.heliRotor = Cue(0.5f, 1f, "Heli/rotor_loop_short");
            sound.cannonLoop = Cue(0.4f, 1f, "Heli/cannon_heavy_mg");
            sound.droneLoop = Cue(0.8f, 1f, "Drone/fly_loop_mini");
            sound.jamAlarm = Cue(0.5f, 1f, "Heli/jam_warning_beep");
            // 낮고 크게: 35m 몸의 발소리.
            sound.mechStep = Cue(0.6f, 0.85f, "Mech/step_1", "Mech/step_2", "Mech/step_3");
            sound.mechServo = Cue(0.3f, 1f, "Mech/servo_1", "Mech/servo_2");
            // 부딪히는 소리: 쇳소리는 음을 낮춰 틀고(낮고 길어진다), 밑에 낮은 울림을 겹친다. 깡통이 아니라 쇳덩이 소리가 나게.
            sound.block = Cue(1f, 0.72f, "Mech/shield_block_1", "Mech/shield_block_2");
            sound.swordHit = Cue(0.9f, 0.78f, "Mech/sword_hit_2", "Mech/sword_hit_1");
            sound.fistHit = Cue(0.9f, 0.7f, "Mech/hit_pipe");
            sound.bounce = Cue(0.6f, 0.75f, "Mech/shield_block_3");
            sound.clashBody = Cue(0.6f, 0.9f, "Boss/slam_deep_boom", "Boss/slam_seismic");
            sound.gearBreak = Cue(1f, 1f, "Mech/gear_break_1");
            sound.mechHit = Cue(0.8f, 1f, "Boss/slam_seismic");
            sound.metalCrash = Cue(1f, 1f, "Mech/hit_metal_crash");
            sound.thud = Cue(0.9f, 1f, "Mech/thud_heavy");
            sound.parry = Cue(0.7f, 1f, "Mech/parry_anvil_1", "Mech/parry_anvil_2");
            sound.thruster = Cue(0.7f, 1f, "Mech/thruster_blast");
            sound.reboot = Cue(0.7f, 1f, "Heli/jam_overheat_vent");
            sound.bossStep = Cue(0.8f, 1f, "Boss/step_1", "Boss/step_2", "Boss/step_3", "Boss/step_4", "Boss/step_5");
            sound.bossSwing = Cue(0.7f, 1f, "Boss/swing_big");
            sound.bossSlamSwing = Cue(0.8f, 1f, "Boss/swing_very_big", "Boss/swing_deep_heavy");
            sound.bossThrust = Cue(0.8f, 1.2f, "Boss/swing_deep_heavy");
            sound.bossStagger = Cue(0.8f, 1f, "Boss/fall_metal_door");
            sound.bossFall = Cue(1f, 1f, "Boss/fall_cinematic_impact");
            // 보스의 포: 날카로운 첫머리(곡사포)와 낮은 울림, 모아 쏜 것은 더 큰 포. 날아오는 포탄, 땅에 꽂히는 소리.
            sound.cannonFire = Cue(1f, 0.9f, "Boss/cannon_fire_crack");
            sound.cannonFireBig = Cue(1.1f, 0.85f, "Boss/cannon_fire_large");
            sound.cannonBoom = Cue(0.8f, 1f, "Boss/cannon_fire_boom");
            sound.shellIncoming = Cue(0.6f, 1f, "Boss/shell_incoming_1", "Boss/shell_incoming_2");
            sound.groundSmash = Cue(1f, 0.85f, "Boss/ground_smash");
            sound.debris = Cue(0.5f, 0.8f, "Boss/debris_bricks");
            sound.steam = Cue(0.6f, 1f, "Signal/steam_burst");
            sound.heliShot = Cue(1f, 1f, "Boss/slam_deep_boom");
            sound.explodeSmall = Cue(0.7f, 1f, "Drone/explode_small_1", "Drone/explode_small_2", "Drone/explode_small_3");
            sound.explodeLarge = Cue(0.9f, 1f, "Drone/explode_large_1");
            sound.missile = Cue(0.6f, 1f, "Mech/punch_whoosh");
            sound.telegraph = Cue(0.35f, 1f, "Signal/telegraph_charge");
            sound.telegraphSpecial = Cue(0.35f, 1f, "Signal/telegraph_machine_charge");
            sound.actChange = Cue(1f, 1f, "Signal/act_change_boom");
            sound.weakShown = Cue(0.4f, 1.5f, "Signal/radio_beep_2");
            sound.radio = Cue(0.4f, 1f, "Signal/radio_beep_1");
            EditorUtility.SetDirty(sound);
            return sound;
        }

        [MenuItem("Anseong/Sandbox/Build Scene 1 Duel")]
        static void BuildDuelFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(SkirmishSettings.Scene1(), out _, out _);
            Debug.Log($"{LogPrefix} 장면 1(첫 상대) 씬 생성 완료. {DuelScenePath}로 저장한 뒤 Play, 시작 화면에서 1(혼자) / 2(호스트 = 메카) / 3(클라이언트 = 공중포대)을 고르세요.");
        }

        /// <summary>
        /// 배치 모드 확인용: 장면 1을 만들어 저장하고, 자동 조작으로 돌리며 몇 순간을 두 자리에서 찍어 Logs/DuelCapture에 저장한다.
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureDuelForReview
        /// </summary>
        public static void CaptureDuelForReview() => CaptureDuel(false);

        /// <summary>같은 확인을 실제 맵 위에서 한다. -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureDuelOnMap</summary>
        public static void CaptureDuelOnMap() => CaptureDuel(true);

        [MenuItem("Anseong/Sandbox/Build Scene 1 Duel On Map")]
        static void BuildDuelOnMapFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(SkirmishSettings.Scene1(), true, out _, out _);
            Directory.CreateDirectory(Path.GetDirectoryName(MapDuelScenePath));
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), MapDuelScenePath);
            Debug.Log($"{LogPrefix} 장면 1(맵 위) 저장: {MapDuelScenePath}. Play를 누르면 맵 장면을 겹쳐 불러옵니다.");
        }

        public const string YardScenePath = "Assets/_Anseong/Scenes/Sandbox/Sandbox_Scene2Yard.unity";
        public const string MapYardScenePath = "Assets/_Anseong/Scenes/Sandbox/Scene2Yard_OnMap.unity";

        [MenuItem("Anseong/Sandbox/Build Scene 2 Yard")]
        static void BuildYardFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(SkirmishSettings.Scene2(), out _, out _);
            Debug.Log($"{LogPrefix} 장면 2(적치장, 돌격형 쪽) 씬 생성 완료. {YardScenePath}로 저장한 뒤 Play.");
        }

        [MenuItem("Anseong/Sandbox/Build Scene 2 Yard On Map")]
        static void BuildYardOnMapFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build(SkirmishSettings.Scene2(), true, out _, out _);
            Directory.CreateDirectory(Path.GetDirectoryName(MapYardScenePath));
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), MapYardScenePath);
            Debug.Log($"{LogPrefix} 장면 2(맵 위) 저장: {MapYardScenePath}. Play를 누르면 맵 장면을 겹쳐 불러옵니다.");
        }

        /// <summary>장면 2의 돌격형 쪽을 자동 조작으로 돌리며 찍는다. -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureYardForReview</summary>
        public static void CaptureYardForReview() => CaptureYard(false);
        public static void CaptureYardOnMap() => CaptureYard(true);

        static void CaptureYard(bool onMap)
        {
            try
            {
                var settings = SkirmishSettings.Scene2();
                Build(settings, onMap, out var view, out var camera);
                string scenePath = onMap ? MapYardScenePath : YardScenePath;
                Directory.CreateDirectory(Path.GetDirectoryName(scenePath));
                if (!EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), scenePath)) throw new System.Exception("scene save failed");
                if (onMap) OpenMapForCapture(camera);
                var session = new SkirmishSession(settings);
                session.SetReady(true, true);
                string folder = onMap ? "Logs/YardCaptureOnMap" : "Logs/YardCapture";
                Directory.CreateDirectory(folder);
                var target = new RenderTexture(1600, 1000, 24) { antiAliasing = 4 };
                var image = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
                camera.targetTexture = target;
                var localInput = Object.FindAnyObjectByType<SkirmishLocalInput>();
                var holoHud = Object.FindAnyObjectByType<MechHoloHud>();
                var aim = Vector3.forward;
                void Tick()
                {
                    var mech = SkirmishBots.Mech(session.State, settings);
                    if (SkirmishMath.Direction(ref mech.aim)) aim = mech.aim;
                    session.SetMech(mech);
                    session.SetGunner(SkirmishBots.Gunner(session.State, settings));
                    session.Tick(0.02f);
                    view.Show(session, aim, 0f);
                }
                void Until(System.Func<SkirmishState, bool> reached, string what)
                {
                    for (int i = 0; i < 6000; i++) { Tick(); if (reached(session.State)) return; }
                    throw new System.Exception("도달하지 못함: " + what + " / 상태 " + session.State.gruntStep);
                }
                Vector3 MechEye() => session.State.mech + LastMechEye;
                void Pilot(bool on)
                {
                    localInput.PlaceCockpit(MechEye(), on);
                    holoHud.Show(session.State, settings, session.Events, on, 0f);
                }
                void Shot(string name, Vector3 eye, Vector3 lookAt)
                {
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lookAt - eye));
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0);
                    image.Apply();
                    File.WriteAllBytes($"{folder}/{name}.png", image.EncodeToPNG());
                }
                var post = settings.gunnerPost;

                Until(st => st.shells.Count > 0 && Vector3.Distance(st.shells[0].position, st.mech) < 70f, "서 있는 적의 큰 탄");
                Pilot(true);
                Shot("1-p1-big-shell", MechEye(), session.State.shells[0].position);
                Pilot(false);
                Until(st => st.gruntIndex == 0 && st.gruntStep == GruntStep.Hold, "돌격형 3의 예고");
                Shot("2-p2-grunt3", post, SkirmishSession.GruntCenter(session.State, settings));
                Until(st => st.backIndex >= 0 && st.backStep == GruntStep.Waiting && st.backShell > 0f && st.gruntStep != GruntStep.Approach, "기다리는 적의 큰 탄 예고");
                Pilot(true);
                Shot("3-p1-two-grunts", MechEye(), (SkirmishSession.GruntCenter(session.State, settings) + session.State.backPosition + Vector3.up * 15f) * 0.5f);
                Pilot(false);
                Shot("3-p2-two-grunts", post, SkirmishSession.GruntCenter(session.State, settings));
                Shot("3-top-two-grunts", session.State.mech + new Vector3(0f, 150f, -40f), session.State.mech + new Vector3(0f, 0f, 25f));
                Until(st => st.phase != SkirmishPhase.Fighting, "끝");
                Shot("4-p2-end", post, session.State.mech + Vector3.up * 15f);

                RenderTexture.active = null;
                camera.targetTexture = null;
                Debug.Log($"{LogPrefix} YARD_CAPTURE_OK phase={session.State.phase} elapsed={session.State.elapsed:0.0} hull={session.State.hull:0} down={session.State.gruntsDown}");
                EditorApplication.Exit(session.State.phase == SkirmishPhase.Cleared ? 0 : 1);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// 맵 전체를 바로 위에서 찍는다(북쪽이 위, 원근 없음). 경로 그림의 바탕으로 쓴다. 맵 장면은 저장하지 않는다.
        /// 찍는 범위: 동서 -230~370, 남북 -100~800. -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureMapTopDown
        /// </summary>
        public static void CaptureMapTopDown()
        {
            try
            {
                var map = EditorSceneManager.OpenScene(MapScenePath, OpenSceneMode.Single);
                SkirmishMapLoader.Prepare(map, MapReviewRoots);
                var camera = new GameObject("Top-down capture camera").AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 450f;
                camera.aspect = 600f / 900f;
                camera.nearClipPlane = 1f; camera.farClipPlane = 2000f;
                camera.transform.SetPositionAndRotation(new Vector3(70f, 900f, 350f), Quaternion.Euler(90f, 0f, 0f));
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.18f, 0.2f, 0.22f);
                bool fog = RenderSettings.fog;
                RenderSettings.fog = false;
                var target = new RenderTexture(1600, 2400, 24) { antiAliasing = 4 };
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                var image = new Texture2D(1600, 2400, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 1600, 2400), 0, 0);
                image.Apply();
                Directory.CreateDirectory("Logs/MapTopDown");
                File.WriteAllBytes("Logs/MapTopDown/map-top.png", image.EncodeToPNG());
                RenderTexture.active = null;
                RenderSettings.fog = fog;
                Debug.Log($"{LogPrefix} MAP_TOP_OK");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>에디터에서 화면을 찍으려고 맵 장면을 겹쳐 연다. 맵 장면은 저장하지 않는다(끈 물건이 저장되면 안 된다).</summary>
        static void OpenMapForCapture(Camera camera)
        {
            var map = EditorSceneManager.OpenScene(MapScenePath, OpenSceneMode.Additive);
            // 후처리(색 보정 등)는 맵의 검토 카메라 것을 그대로 가져온다.
            var layerType = System.Type.GetType("UnityEngine.Rendering.PostProcessing.PostProcessLayer, Unity.Postprocessing.Runtime");
            if (layerType != null)
            {
                var from = map.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren(layerType, true)).FirstOrDefault();
                if (from != null && UnityEditorInternal.ComponentUtility.CopyComponent(from)) UnityEditorInternal.ComponentUtility.PasteComponentAsNew(camera.gameObject);
            }
            SkirmishMapLoader.Prepare(map, MapReviewRoots);
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(map);
        }

        static void CaptureDuel(bool onMap)
        {
            try
            {
                var settings = SkirmishSettings.Scene1();
                Build(settings, onMap, out var view, out var camera);
                string scenePath = onMap ? MapDuelScenePath : DuelScenePath;
                Directory.CreateDirectory(Path.GetDirectoryName(scenePath));
                if (!EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), scenePath)) throw new System.Exception("scene save failed");
                if (onMap) OpenMapForCapture(camera);
                var session = new SkirmishSession(settings);
                session.SetReady(true, true);
                string folder = onMap ? "Logs/DuelCaptureOnMap" : "Logs/DuelCapture";
                Directory.CreateDirectory(folder);
                var target = new RenderTexture(1600, 1000, 24) { antiAliasing = 4 };
                var image = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
                camera.targetTexture = target;
                var aim = Vector3.forward;

                void Tick()
                {
                    var mech = SkirmishBots.Mech(session.State, settings);
                    if (SkirmishMath.Direction(ref mech.aim)) aim = mech.aim;
                    session.SetMech(mech);
                    session.SetGunner(SkirmishBots.Gunner(session.State, settings));
                    session.Tick(0.02f);
                    view.Show(session, aim, 0f);
                }
                var localInput = Object.FindAnyObjectByType<SkirmishLocalInput>();
                var holoHud = Object.FindAnyObjectByType<MechHoloHud>();
                void Pilot(bool on)
                {
                    localInput.PlaceCockpit(MechEye(), on);
                    camera.transform.position = MechEye();
                    holoHud.Show(session.State, settings, session.Events, on, 0f);
                }
                void Until(System.Func<SkirmishState, bool> reached, string what)
                {
                    for (int i = 0; i < 3000; i++) { Tick(); if (reached(session.State)) return; }
                    throw new System.Exception("도달하지 못함: " + what + " / 상태 " + session.State.gruntStep);
                }
                void Shot(string name, Vector3 eye, Vector3 lookAt)
                {
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lookAt - eye));
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0);
                    image.Apply();
                    File.WriteAllBytes($"{folder}/{name}.png", image.EncodeToPNG());
                }
                Vector3 MechEye() => session.State.mech + LastMechEye;
                Vector3 Center() => SkirmishSession.GruntCenter(session.State, settings);
                var post = settings.gunnerPost;

                Until(st => st.gruntIndex == 0 && st.gruntStep == GruntStep.Hold, "첫 적의 예고");
                Pilot(true);
                Shot("1-p1-telegraph-slam", MechEye(), Center() + Vector3.up * 6f);
                Shot("1-p1-level", MechEye(), MechEye() + Vector3.forward);
                Shot("1-p1-look-down", MechEye(), MechEye() + new Vector3(0f, -1f, 0.75f));
                Shot("1-p1-look-left", MechEye(), MechEye() + new Vector3(-1f, -0.25f, 0.6f));
                Pilot(false);
                Shot("1-p2-telegraph-slam", post, Center());
                Shot("1-side-telegraph-slam", session.State.mech + new Vector3(-55f, 22f, 10f), session.State.mech + new Vector3(0f, 20f, 12f));
                Shot("1-front-robot", session.State.mech + new Vector3(8f, 24f, 42f), session.State.mech + Vector3.up * 19f);
                Until(st => st.gruntStep == GruntStep.Stagger, "튕겨남");
                Pilot(true);
                Shot("2-p1-stagger", MechEye(), Center());
                Pilot(false);
                Until(st => st.gruntIndex == 1 && st.gruntStep == GruntStep.Guard, "둘째 적의 가드");
                Pilot(true);
                Shot("3-p1-guard", MechEye(), Center());
                Pilot(false);
                Shot("3-p2-guard", post, Center());
                // 조절 메뉴를 연 모습(값 항목과 확인 항목).
                var tuningMenu = Object.FindAnyObjectByType<Anseong.UI.TuningMenu>(FindObjectsInactive.Include);
                Pilot(false);   // 메뉴가 열리면 조종석과 계기는 숨는다.
                tuningMenu.PreviewForCapture(true, 2);
                Shot("6-p1-menu-values", MechEye(), MechEye() + Vector3.forward);
                tuningMenu.PreviewForCapture(true, 6);
                Shot("6-p1-menu-checks", MechEye(), MechEye() + Vector3.forward);
                Debug.Log($"{LogPrefix} 조절 메뉴 항목 {tuningMenu.ItemCount}개");
                tuningMenu.PreviewForCapture(false);
                Pilot(false);
                // 차폐판 파손(장면 6의 규칙): 차폐판이 사라지고 계기에 "파손"이 뜬다.
                session.BreakShield();
                Tick();
                Pilot(true);
                Shot("5-p1-shield-broken", MechEye(), MechEye() + new Vector3(-1f, -0.25f, 0.6f));
                Pilot(false);
                Shot("5-front-shield-broken", session.State.mech + new Vector3(8f, 24f, 42f), session.State.mech + Vector3.up * 19f);
                Until(st => st.phase == SkirmishPhase.Cleared, "끝");
                Shot("4-p2-cleared", post, Center());

                RenderTexture.active = null;
                camera.targetTexture = null;
                Debug.Log($"{LogPrefix} DUEL_CAPTURE_OK elapsed={session.State.elapsed:0.0} hull={session.State.hull:0}");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// 배치 모드 확인용: 씬을 만들고 정해진 시점 몇 개를 두 자리에서 찍어 Logs/SkirmishCapture에 저장한다.
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.CaptureForReview
        /// </summary>
        public static void CaptureForReview()
        {
            try
            {
                Build(out var view, out var camera);
                var session = new SkirmishSession();
                session.SetReady(true, true);
                string folder = "Logs/SkirmishCapture";
                Directory.CreateDirectory(folder);
                var target = new RenderTexture(1600, 1000, 24) { antiAliasing = 4 };
                var image = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
                camera.targetTexture = target;

                void Advance(float until)
                {
                    while (session.State.elapsed < until) { session.Tick(0.02f); view.Show(session, MechAim(), 0f); }
                }
                Vector3 MechAim() => (session.EnemyCenter(SkirmishSession.G3) - session.MechGun).normalized;
                void Shot(string name, Vector3 eye, Vector3 lookAt)
                {
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(lookAt - eye));
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0);
                    image.Apply();
                    File.WriteAllBytes($"{folder}/{name}.png", image.EncodeToPNG());
                }

                var post = session.Settings.gunnerPost;
                Vector3 MechEye() => session.State.mech + Vector3.up * 30f;

                Advance(7f);    // G3의 첫 큰 탄이 날아오는 중, G4는 걸어가는 중
                Shot("t07-gunner-forward", post, post + Quaternion.Euler(25f, 0f, 0f) * Vector3.forward * 100f);
                Shot("t07-gunner-at-g3", post, session.EnemyCenter(SkirmishSession.G3));
                Shot("t07-mech-at-g3", MechEye(), session.EnemyCenter(SkirmishSession.G3));
                Shot("t07-gunner-at-mech", post, session.MechChest);
                Advance(16.5f); // G4가 자리를 잡고 고로 포격을 충전하는 중
                Shot("t16-gunner-at-g4", post, session.EnemyCenter(SkirmishSession.G4));
                Shot("t16-gunner-forward", post, post + Quaternion.Euler(25f, 0f, 0f) * Vector3.forward * 100f);
                Shot("t16-mech-at-g4", MechEye(), session.EnemyCenter(SkirmishSession.G4));

                RenderTexture.active = null;
                camera.targetTexture = null;
                Debug.Log($"{LogPrefix} SKIRMISH_CAPTURE_OK");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// 배치 모드 확인용: 맵 위 장면 1을 실행 파일로 만든다(맵을 실행 중에 겹쳐 불러오는지, 두 창이 이어지는지, 한 장 그리는 시간).
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.BuildDuelOnMapPlayer
        /// 실행: AnseongScene1.exe -mode solo|host|client -skirmishAuto 결과.json
        /// </summary>
        public static void BuildDuelOnMapPlayer()
        {
            try
            {
                Build(SkirmishSettings.Scene1(), true, out _, out _);
                Directory.CreateDirectory(Path.GetDirectoryName(MapDuelScenePath));
                if (!EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), MapDuelScenePath)) throw new System.Exception("scene save failed");
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    // 맵 장면도 넣어야 실행 중에 겹쳐 불러올 수 있다. 프로젝트의 빌드 설정은 바꾸지 않는다.
                    scenes = new[] { MapDuelScenePath, MapScenePath },
                    locationPathName = "Builds/Scene1OnMap/AnseongScene1.exe",
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.Development,
                });
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new System.Exception("build failed: " + report.summary.result);
                Debug.Log($"{LogPrefix} DUEL_ONMAP_BUILD_OK {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalTime.TotalSeconds:0} s");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// 배치 모드 확인용: 씬을 만들어 저장하고 개발 빌드를 만든다(한 PC에서 두 개를 띄워 접속을 확인).
        /// -executeMethod Anseong.EditorTools.SkirmishSandboxMenu.BuildPlayerForNetworkTest
        /// </summary>
        public static void BuildPlayerForNetworkTest()
        {
            try
            {
                Build(out _, out _);
                var scene = EditorSceneManager.GetActiveScene();
                if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new System.Exception("scene save failed");
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = "Builds/Z2Skirmish/AnseongZ2Skirmish.exe",
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.Development,
                });
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new System.Exception("build failed: " + report.summary.result);
                Debug.Log($"{LogPrefix} SKIRMISH_BUILD_OK");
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
