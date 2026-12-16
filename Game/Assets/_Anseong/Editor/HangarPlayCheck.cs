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
            Build(folder, BuildOptions.Development, Array.Empty<string>());
            File.WriteAllText(folder + "/solo.bat", "@echo off\r\nstart \"\" \"%~dp0Anseong.exe\" -mode solo\r\n");
        }

        // 기존 전시판과 분리해 현재 저장된 장면으로 R7 연결 및 장치 없는 자동 조작을 검사한다.
        public static void BuildR7()
        {
            const string folder = "Builds/VRPilot-R7";
            Build(folder, BuildOptions.Development, Array.Empty<string>());
            File.WriteAllText(folder + "/solo.bat", "@echo off\r\nstart \"\" \"%~dp0Anseong.exe\" -mode solo\r\n");
            File.WriteAllText(folder + "/R7.bat", "@echo off\r\nstart \"\" \"%~dp0Anseong.exe\" -mode solo -exoR7 -exoLog \"%~dp0R7-%RANDOM%.csv\"\r\n");
            File.Copy("../Hardware/exo-stepper/r7/R7-Left.bat", folder + "/R7-Left.bat", true);
        }

        // Tools/Build-IntroReview.ps1이 영상의 마지막 구간과 별도 실행 파일을 한 폴더에 준비한다.
        public static void BuildIntroReview()
        {
            string folder = Environment.GetEnvironmentVariable("ANSEONG_REVIEW_OUT");
            if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathRooted(folder))
                throw new ArgumentException("ANSEONG_REVIEW_OUT is required");
            Build(folder, BuildOptions.None, new[] { "ANSEONG_INTRO_REVIEW" });
        }

        static void Build(string folder, BuildOptions options, string[] defines)
        {
            Directory.CreateDirectory(folder);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { SkirmishSandboxMenu.MapBossAct1ScenePath, SkirmishSandboxMenu.MapScenePath },
                target = BuildTarget.StandaloneWindows64,
                options = options,
                extraScriptingDefines = defines,
                locationPathName = folder + "/Anseong.exe"
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception("Build failed: " + report.summary.result);
        }
    }
}
