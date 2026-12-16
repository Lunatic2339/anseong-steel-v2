using System;
using System.IO;
using Anseong.Haptics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Anseong.EditorTools
{
    public static class GuardBenchBuild
    {
        // A temporary scene keeps the exhibition, map, XR settings and build scene list untouched.
        public static void Build()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Use unity-turn.sh in batch mode");
            const string folder = "Builds/R7-Guard";
            Directory.CreateDirectory(folder);
            if (Environment.GetEnvironmentVariable("R7_GUARD_CAPTURE") == "1")
            {
                // The disposable project has no XR assets. Its package requires a config before the build callbacks.
                Type.GetType("UnityEditor.XR.OpenXR.OpenXRPackageSettings, Unity.XR.OpenXR.Editor", true)
                    .GetMethod("GetOrCreateInstance").Invoke(null, null);
                PlayerSettings.productName = "R7 L298N Check v7.1";
            }
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            string temp=AssetDatabase.GenerateUniqueAssetPath("Assets/GuardBenchTemp.unity");
            try
            {
                var camera=new GameObject("Display").AddComponent<Camera>();
                camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=Color.black;
                camera.cullingMask=0;
                new GameObject("Guard signals").AddComponent<GuardBench>();
                if (!EditorSceneManager.SaveScene(scene,temp)) throw new IOException(temp);
                var r=BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { temp },
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None,
                    extraScriptingDefines = Environment.GetEnvironmentVariable("R7_GUARD_CAPTURE") == "1"
                        ? new[] { "R7_GUARD_BENCH", "R7_GUARD_CAPTURE" } : new[] { "R7_GUARD_BENCH" },
                    locationPathName=folder+"/R7-Guard.exe"
                });
                if (r.summary.result!=BuildResult.Succeeded) throw new Exception("Build failed: "+r.summary.result);
                // A bench PC may have an XR runtime installed. Don't start its display provider here.
                var boot=folder + "/R7-Guard_Data/boot.config";
                File.WriteAllLines(boot,Array.FindAll(File.ReadAllLines(boot), s=>!s.StartsWith("xrsdk-pre-init-library=")));
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                AssetDatabase.DeleteAsset(temp);
            }
        }
    }
}
