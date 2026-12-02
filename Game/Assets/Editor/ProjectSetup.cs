using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace JeongHouse.EditorTools
{
    /// <summary>
    /// One-time project setup when the project is opened: linear colour space, the shaders the game creates
    /// materials from at runtime are always included in builds, and an (empty) game scene in the build list.
    /// The game itself builds everything from code, so the scene stays empty.
    /// </summary>
    [InitializeOnLoad]
    internal static class ProjectSetup
    {
        private const string ScenePath = "Assets/Scenes/Game.unity";

        static ProjectSetup()
        {
            EditorApplication.delayCall += Run;
        }

        [MenuItem("Jeongmonster/Run project setup again")]
        private static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (PlayerSettings.colorSpace != ColorSpace.Linear) PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.productName = "Jeongmonster";
            PlayerSettings.companyName = "Jeongmonster";
            AlwaysInclude("Standard");
            AlwaysInclude("Legacy Shaders/Particles/Alpha Blended");
            AlwaysInclude("Hidden/JeongHouse/Post");
            EnsureScene();
        }

        private static void AlwaysInclude(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) return;
            Object gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
            if (gs == null) return;
            var so = new SerializedObject(gs);
            SerializedProperty list = so.FindProperty("m_AlwaysIncludedShaders");
            if (list == null) return;
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) return;
            int n = list.arraySize;
            list.InsertArrayElementAtIndex(n);
            list.GetArrayElementAtIndex(n).objectReferenceValue = shader;
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
        }

        private static void EnsureScene()
        {
            if (!File.Exists(ScenePath))
            {
                Directory.CreateDirectory("Assets/Scenes");
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
                AssetDatabase.Refresh();
            }
            bool listed = false;
            foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
                if (s.path == ScenePath) listed = true;
            if (!listed) EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            var active = EditorSceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(active.path) && !active.isDirty) EditorSceneManager.OpenScene(ScenePath);
        }
    }
}
