using System.IO;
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

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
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
                // 앞뒤·좌우 이동은 자세에 넣지 않는다. 보스의 Animator는 루트 이동을 쓰지 않으므로 제자리에서 움직인다.
                clips[i].lockRootPositionXZ = false;
            }
            importer.clipAnimations = clips;
        }
    }
}
