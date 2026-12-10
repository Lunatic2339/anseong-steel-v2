using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Anseong.EditorTools
{
    /// <summary>
    /// Art/BossMecha/Motions에 넣은 동작 파일(Mixamo의 "FBX for Unity", 캐릭터 없이 동작만)을 사람형으로 들여온다.
    /// 동작 이름을 파일 이름으로 바꾸고(Mixamo 것은 전부 "mixamo.com"이다), 서 있기·걷기처럼 도는 동작은 반복으로 둔다.
    /// 제자리에서 움직이게 한다: 위치는 규칙(SkirmishSession)이 정하므로 동작의 앞뒤 이동은 쓰지 않는다. 몸을 트는 것과 주저앉는 것은 자세에 남긴다.
    /// 이 폴더는 git에 없다(받은 사람이 같은 자리에 풀면 이 설정으로 똑같이 들어온다).
    /// </summary>
    public class BossMotionImport : AssetPostprocessor
    {
        public const string Folder = "Assets/_Anseong/Art/BossMecha/Motions/";
        static readonly string[] Looping = { "idle", "walk", "run", "strafe" };
        /// <summary>
        /// 앞뒤·좌우 이동을 자세에 넣는 동작(2026-12-11). 발차기는 골반을 앞으로 밀어 넣어야 22m 앞 로봇에 닿는데, 자세에 넣지 않으면 그 이동이 루트 이동으로 빠져
        /// (보스는 루트 이동을 쓰지 않는다) 게임에서 지워진다. 디딤발은 발 고정이 제자리에 붙들고 다리를 굽혀 맞춘다. 이 파일들은 동작 전체로 보면 제자리다(root speed z 0).
        /// </summary>
        static readonly string[] BakeTravel = { "AN_kick", "ST_2" };

        /// <summary>
        /// 이 폴더의 동작 파일을 이 설정으로 다시 들여온다. 환경 변수 BOSS_MOTION_FILTER(쉼표로 여러 개)로 고른 것만.
        /// 들여오는 설정을 바꾼 뒤에 쓴다(Unity는 설정 코드가 바뀐 것만으로는 다시 들여오지 않는다).
        /// -executeMethod Anseong.EditorTools.BossMotionImport.Reimport
        /// </summary>
        public static void Reimport()
        {
            try
            {
                var words = (System.Environment.GetEnvironmentVariable("BOSS_MOTION_FILTER") ?? "").Split(',');
                int count = 0;
                foreach (var file in Directory.GetFiles(Folder, "*.fbx"))
                {
                    var path = file.Replace('\\', '/');
                    string name = Path.GetFileNameWithoutExtension(path);
                    if (words.Length == 0 || !System.Array.Exists(words, w => w.Length > 0 && name.Contains(w))) continue;
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    count++;
                }
                Debug.Log($"BOSS_MOTION_REIMPORT {count}개");
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        const string BossModel = "Assets/_Anseong/Art/BossMecha/BossMecha.fbx";

        /// <summary>
        /// 보스 모델 자체의 뼈대(thigh_stretch_l_057 같은 이름, 145개)로 내보낸 동작인가. 팀원 B의 결과(2026-12-10)가 그렇다.
        /// 이 뼈대는 Unity가 사람형 뼈를 스스로 찾지 못해(LeftUpperLeg 없음) 보스 모델의 연결을 그대로 빌려 와야 한다.
        /// Mixamo·Meshy 뼈대로 내보낸 것은 지금처럼 스스로 찾는다.
        /// </summary>
        static bool UsesBossRig(string path)
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                return Contains(bytes, "thigh_stretch_l_057") && !Contains(bytes, "mixamorig");
            }
            catch (IOException) { return false; }
        }

        static readonly System.Reflection.FieldInfo ParentName = typeof(SkeletonBone).GetField("parentName", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

        static SkeletonBone Bone(string name, string parent, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            object bone = new SkeletonBone { name = name, position = position, rotation = rotation, scale = scale };
            ParentName?.SetValue(bone, parent);
            return (SkeletonBone)bone;
        }

        /// <summary>
        /// 보스 모델의 사람형 연결을 이 파일에 맞춘 것. 뼈 이름과 사람형 연결, _rootJoint 아래 뼈의 기준 자세는 보스 모델 것 그대로 쓰고,
        /// 그 위(보스 모델에서는 BossMecha → … → Object_4 → _rootJoint)는 이 파일처럼 맨 위(파일 이름) → _rootJoint로 바꾼다.
        /// _rootJoint의 자리와 방향은 보스 모델의 맨 위에서 본 값이다(같은 뼈대라 몸이 서 있는 방향이 같다).
        /// </summary>
        static bool BossHuman(string fileRoot, out HumanDescription human)
        {
            human = default;
            var avatar = AssetDatabase.LoadAllAssetsAtPath(BossModel).OfType<Avatar>().FirstOrDefault();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(BossModel);
            if (avatar == null || !avatar.isHuman || model == null) return false;
            var rootJoint = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "_rootJoint");
            if (rootJoint == null) return false;
            var below = new System.Collections.Generic.HashSet<string>(rootJoint.GetComponentsInChildren<Transform>(true).Where(t => t != rootJoint).Select(t => t.name));
            human = avatar.humanDescription;
            // 뼈의 기준 자세(skeleton)를 비워 두면 Unity가 연결을 버리고 스스로 찾다가 실패하고(LeftUpperLeg 없음),
            // _rootJoint 위를 빼면 "_rootJoint가 없다"고 거절한다(2026-12-10). 그래서 맨 위 둘을 이 파일 구조로 새로 적는다.
            var top = model.transform;
            var skeleton = new System.Collections.Generic.List<SkeletonBone>
            {
                Bone(fileRoot, "", Vector3.zero, Quaternion.identity, Vector3.one),
                Bone(rootJoint.name, fileRoot, top.InverseTransformPoint(rootJoint.position), Quaternion.Inverse(top.rotation) * rootJoint.rotation,
                    new Vector3(rootJoint.lossyScale.x / top.lossyScale.x, rootJoint.lossyScale.y / top.lossyScale.y, rootJoint.lossyScale.z / top.lossyScale.z)),
            };
            skeleton.AddRange(human.skeleton.Where(b => below.Contains(b.name)));
            human.skeleton = skeleton.ToArray();
            return human.human != null && human.human.Length > 0;
        }

        static bool Contains(byte[] bytes, string text)
        {
            var key = System.Text.Encoding.ASCII.GetBytes(text);
            for (int i = 0; i + key.Length <= bytes.Length; i++)
            {
                int k = 0;
                while (k < key.Length && bytes[i + k] == key[k]) k++;
                if (k == key.Length) return true;
            }
            return false;
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            if (UsesBossRig(assetPath))
            {
                // 보스 모델의 사람형 연결을 그대로 빌린다. "다른 아바타 복사"는 맨 위 마디가 달라서(보스 모델은 _rootJoint 위에 Object_4가 있고,
                // 동작 파일은 _rootJoint가 맨 위 바로 밑이다) 맞지 않는다고 거절한다. 그래서 _rootJoint 아래의 뼈만 골라 이 파일의 연결로 쓴다.
                if (BossHuman(Path.GetFileNameWithoutExtension(assetPath), out var human)) importer.humanDescription = human;
                else Debug.LogWarning($"BOSS_MOTION {assetPath}: 보스 모델 뼈대로 내보낸 동작인데 보스 모델의 사람형 연결({BossModel})을 찾지 못했다.");
            }
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = true;
        }

        void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var importer = (ModelImporter)assetImporter;
            var clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            string name = Path.GetFileNameWithoutExtension(assetPath);
            bool loop = false;
            foreach (var word in Looping) loop |= name.ToLowerInvariant().Contains(word);
            for (int i = 0; i < clips.Length; i++)
            {
                clips[i].name = clips.Length == 1 ? name : name + "_" + i;
                clips[i].loopTime = loop;
                // 몸의 방향과 높이는 자세에 넣는다(루트를 움직이지 않는다).
                // 제자리 돌기(GS_turn_*)만은 도는 것을 자세에 넣지 않는다: 보스를 로봇 쪽으로 돌리는 것은 화면 쪽이 하고, 이 동작은 발을 옮겨 디디는 것만 보탠다.
                // 넣으면 몸이 동작대로 90도 더 돌았다가 되풀이할 때마다 처음 방향으로 튄다.
                clips[i].lockRootRotation = !name.Contains("_turn_");
                clips[i].keepOriginalOrientation = true;
                clips[i].lockRootHeightY = true;
                clips[i].keepOriginalPositionY = true;
                // 앞뒤·좌우 이동은 자세에 넣지 않는다. 보스의 Animator는 루트 이동을 쓰지 않으므로 제자리에서 움직인다. 발차기가 든 파일만 넣는다(BakeTravel).
                clips[i].lockRootPositionXZ = System.Array.IndexOf(BakeTravel, name) >= 0;
            }
            importer.clipAnimations = clips;
        }
    }
}
