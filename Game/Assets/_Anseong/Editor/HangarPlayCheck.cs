using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace Anseong.EditorTools
{
    public static class HangarPlayCheck
    {
        // 현재 저장된 전시 씬과 맵을 그대로 사용한다. 씬 생성 메뉴를 실행하거나 장면을 저장하지 않는다.
        public static void BuildSaved()
        {
            const string folder = "Builds/Anseong";
            Directory.CreateDirectory(folder);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { SkirmishSandboxMenu.MapBossAct1ScenePath, SkirmishSandboxMenu.MapScenePath },
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
                locationPathName = folder + "/Anseong.exe"
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception("Build failed: " + report.summary.result);
            File.WriteAllText(folder + "/solo.bat", "@echo off\r\nstart \"\" \"%~dp0Anseong.exe\" -mode solo\r\n");
        }
    }
}
