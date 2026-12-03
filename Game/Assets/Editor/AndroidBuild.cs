using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_2021_2_OR_NEWER
using UnityEditor.Build;
#endif

namespace JeongHouse.EditorTools
{
    /// <summary>
    /// One click to a phone build: menu Jeongmonster → Build Android APK. It sets what an Android build of this game
    /// needs (landscape, IL2CPP + ARM64, Vulkan / OpenGL ES 3, the debug signing key) and writes
    /// Builds/JeongmonsterHouse.apk next to the Assets folder.
    /// Needs Unity's "Android Build Support" module (Unity Hub → Installs → this version → Add modules).
    ///
    /// From the command line:
    ///   Unity -batchmode -quit -projectPath &lt;Game folder&gt; -buildTarget Android
    ///         -executeMethod JeongHouse.EditorTools.AndroidBuild.Build -logFile build.log
    /// </summary>
    internal static class AndroidBuild
    {
        private const string Scene = "Assets/Scenes/Game.unity";
        private const string PackageName = "com.jeongmonster.house";

        private static string ApkPath => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", "JeongmonsterHouse.apk");

        [MenuItem("Jeongmonster/Build Android APK")]
        private static void BuildFromMenu() => Build();

        public static void Build()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            {
                Fail("Android Build Support 모듈이 없습니다.\n\n" +
                     "Unity Hub → 설치(Installs) → 이 Unity 버전의 톱니바퀴 → 모듈 추가(Add modules) → " +
                     "Android Build Support (OpenJDK, Android SDK & NDK Tools 포함)를 설치하고 Unity 를 다시 연 뒤 다시 눌러 주세요.");
                return;
            }
            ProjectSetup.Run();
            Configure();
            if (!Application.isBatchMode && EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));
            var options = new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = ApkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                Fail($"APK 빌드가 실패했습니다 ({report.summary.result}, 오류 {report.summary.totalErrors}개). Console 의 빨간 오류를 확인해 주세요.");
                return;
            }
            long mb = File.Exists(ApkPath) ? new FileInfo(ApkPath).Length / (1024 * 1024) : 0;
            Debug.Log($"[Jeongmonster] APK: {ApkPath} ({mb} MB)");
            if (Application.isBatchMode) return;
            EditorUtility.RevealInFinder(ApkPath);
            EditorUtility.DisplayDialog("Jeongmonster", $"APK 를 만들었습니다 ({mb} MB).\n\n{ApkPath}\n\n휴대폰으로 옮겨서 설치하면 됩니다.", "확인");
        }

        /// <summary>Player settings for the phone build (they do not change the PC build).</summary>
        public static void Configure()
        {
#if UNITY_2021_2_OR_NEWER
            NamedBuildTarget android = NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(android, PackageName);
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Minimal);
#else
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, PackageName);
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Low);
#endif
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.useCustomKeystore = false;   // signed with Unity's debug key: fine for installing by hand
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            if (string.IsNullOrEmpty(PlayerSettings.bundleVersion) || PlayerSettings.bundleVersion == "0.1") PlayerSettings.bundleVersion = "1.0";
            EditorUserBuildSettings.buildAppBundle = false;   // an .apk to install, not a Play Store bundle
        }

        private static void Fail(string message)
        {
            Debug.LogError("[Jeongmonster] " + message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            else EditorUtility.DisplayDialog("Jeongmonster", message, "확인");
        }
    }
}
