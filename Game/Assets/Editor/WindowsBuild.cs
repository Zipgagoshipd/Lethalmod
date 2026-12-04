using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
#if UNITY_2021_2_OR_NEWER
using UnityEditor.Build;
#endif
using Debug = UnityEngine.Debug;

namespace JeongHouse.EditorTools
{
    /// <summary>
    /// One click to a game that runs on its own, without Unity or Unity Hub: menu Jeongmonster → Build Windows (exe).
    /// Writes Builds/Windows/JeongmonsterHouse.exe (with the JeongmonsterHouse_Data folder and the Unity player files
    /// next to it - the exe needs them, so the folder is the game) and packs that folder into
    /// Builds/JeongmonsterHouse-Windows.zip to hand to someone else.
    /// Nothing to install: Windows Build Support (Mono) comes with every Windows editor.
    ///
    /// From the command line:
    ///   Unity -batchmode -quit -projectPath &lt;Game folder&gt; -buildTarget Win64
    ///         -executeMethod JeongHouse.EditorTools.WindowsBuild.Build -logFile build.log
    /// </summary>
    internal static class WindowsBuild
    {
        private const string Scene = "Assets/Scenes/Game.unity";
        private const string Name = "JeongmonsterHouse";

        private static string BuildsDir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds");
        private static string OutDir => Path.Combine(BuildsDir, "Windows");
        private static string ExePath => Path.Combine(OutDir, Name + ".exe");
        private static string ZipPath => Path.Combine(BuildsDir, Name + "-Windows.zip");

        [MenuItem("Jeongmonster/Build Windows (exe)")]
        private static void BuildFromMenu() => Build();

        public static void Build()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
            {
                Fail("Windows Build Support 모듈이 없습니다.\n\n" +
                     "Unity Hub → 설치(Installs) → 이 Unity 버전의 톱니바퀴 → 모듈 추가(Add modules) → " +
                     "Windows Build Support (Mono) 를 설치하고 Unity 를 다시 연 뒤 다시 눌러 주세요.");
                return;
            }
            ProjectSetup.Run();
            Configure();
            // a clean folder: nothing left over from an older build (only ever our own build folder)
            if (Directory.Exists(OutDir) && (File.Exists(ExePath) || Directory.Exists(Path.Combine(OutDir, Name + "_Data"))))
                Directory.Delete(OutDir, true);
            Directory.CreateDirectory(OutDir);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = ExePath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                Fail($"exe 빌드가 실패했습니다 ({report.summary.result}, 오류 {report.summary.totalErrors}개). Console 의 빨간 오류를 확인해 주세요.");
                return;
            }
            // debug folders Unity may write next to a build: not part of the game
            foreach (string d in Directory.GetDirectories(OutDir))
                if (d.EndsWith("_DoNotShip", StringComparison.Ordinal) || d.EndsWith("_ButDontShipItWithYourGame", StringComparison.Ordinal))
                    Directory.Delete(d, true);
            bool zipped = Zip(OutDir, ZipPath);
            long mb = FolderSize(OutDir) / (1024 * 1024);
            Debug.Log($"[Jeongmonster] Windows: {ExePath} ({mb} MB)" + (zipped ? $", {ZipPath}" : ""));
            if (Application.isBatchMode) return;
            EditorUtility.RevealInFinder(ExePath);
            EditorUtility.DisplayDialog("Jeongmonster",
                $"exe 를 만들었습니다 ({mb} MB).\n\n{OutDir}\n\n" +
                $"그 폴더의 {Name}.exe 를 실행하면 Unity 없이 게임이 켜집니다. exe 혼자서는 안 돌아가니 폴더째 두세요.\n" +
                (zipped
                    ? $"다른 사람에게 줄 때는 {Path.GetFileName(ZipPath)} 하나만 주면 됩니다 (압축을 풀고 exe 실행)."
                    : "다른 사람에게 줄 때는 Windows 폴더를 통째로 압축해서 주세요."),
                "확인");
        }

        /// <summary>Player settings for the PC build (they do not change the phone build).</summary>
        public static void Configure()
        {
#if UNITY_2021_2_OR_NEWER
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
#else
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
#endif
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;
            PlayerSettings.forceSingleInstance = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, true);
            if (string.IsNullOrEmpty(PlayerSettings.bundleVersion) || PlayerSettings.bundleVersion == "0.1") PlayerSettings.bundleVersion = "1.0";
        }

        /// <summary>Packs the build folder into one zip (PowerShell on Windows, zip elsewhere). False if that did not work.</summary>
        private static bool Zip(string folder, string zip)
        {
            try
            {
                if (File.Exists(zip)) File.Delete(zip);
                ProcessStartInfo psi;
                if (Application.platform == RuntimePlatform.WindowsEditor)
                {
                    string q(string s) => "'" + s.Replace("'", "''") + "'";
                    psi = new ProcessStartInfo("powershell.exe",
                        "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"Compress-Archive -Path " +
                        q(Path.Combine(folder, "*")) + " -DestinationPath " + q(zip) + " -Force\"");
                }
                else
                {
                    psi = new ProcessStartInfo("zip", "-qr \"" + zip + "\" .") { WorkingDirectory = folder };
                }
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    EditorUtility.DisplayProgressBar("Jeongmonster", "zip 으로 묶는 중...", 0.9f);
                    if (!p.WaitForExit(300000))
                    {
                        p.Kill();
                        return false;
                    }
                }
                return File.Exists(zip) && new FileInfo(zip).Length > 0;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Jeongmonster] zip skipped: " + e.Message);
                return false;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static long FolderSize(string folder)
        {
            long n = 0;
            foreach (string f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)) n += new FileInfo(f).Length;
            return n;
        }

        private static void Fail(string message)
        {
            Debug.LogError("[Jeongmonster] " + message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            else EditorUtility.DisplayDialog("Jeongmonster", message, "확인");
        }
    }
}
