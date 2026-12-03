using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace JeongHouse.EditorTools
{
    /// <summary>
    /// One-time project setup when the project is opened: linear colour space, the shaders the game creates materials
    /// from at runtime kept in builds, and an (empty) game scene in the build list. The game itself builds everything
    /// from code, so the scene stays empty.
    /// </summary>
    [InitializeOnLoad]
    internal static class ProjectSetup
    {
        private const string ScenePath = "Assets/Scenes/Game.unity";
        private const string KeepDir = "Assets/Resources/ShaderKeep";

        static ProjectSetup()
        {
            EditorApplication.delayCall += Run;
        }

        [MenuItem("Jeongmonster/Run project setup again")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (PlayerSettings.colorSpace != ColorSpace.Linear) PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.productName = "Jeongmonster";
            PlayerSettings.companyName = "Jeongmonster";
            // The game makes its Standard materials at runtime with a handful of keyword sets. Keeping exactly those
            // (one material each) instead of always including the whole Standard shader saves tens of thousands of
            // shader variants: much faster builds, a much smaller phone build.
            KeepStandardVariants();
            AlwaysInclude("Standard", false);
            AlwaysInclude("JeongHouse/Particle", true);
            AlwaysInclude("Hidden/JeongHouse/Post", true);
            StripUnusedVariants();
            EnsureScene();
        }

        /// <summary>
        /// One material per keyword set that Mats (Res.cs) can make: normal map, metallic-gloss map, emission, and
        /// opaque / cutout / fade. They are never shown; they only keep those Standard variants in the build.
        /// </summary>
        public static void KeepStandardVariants()
        {
            Shader std = Shader.Find("Standard");
            if (std == null) return;
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(KeepDir)) AssetDatabase.CreateFolder("Assets/Resources", "ShaderKeep");
            string[] all = { "_NORMALMAP", "_METALLICGLOSSMAP", "_EMISSION", "_ALPHATEST_ON", "_ALPHABLEND_ON", "_ALPHAPREMULTIPLY_ON" };
            for (int i = 0; i < 24; i++)
            {
                bool normal = (i & 1) != 0, metal = (i & 2) != 0, emission = (i & 4) != 0;
                int mode = i / 8;   // 0 opaque, 1 cutout, 2 fade
                string path = $"{KeepDir}/std_{i:00}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                bool created = m == null;
                if (created) m = new Material(std);
                foreach (string k in all) m.DisableKeyword(k);
                if (normal) m.EnableKeyword("_NORMALMAP");
                if (metal) m.EnableKeyword("_METALLICGLOSSMAP");
                if (emission)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", Color.white);
                }
                m.SetFloat("_Mode", mode);
                if (mode == 1) m.EnableKeyword("_ALPHATEST_ON");
                if (mode == 2) m.EnableKeyword("_ALPHABLEND_ON");
                if (created) AssetDatabase.CreateAsset(m, path);
                else EditorUtility.SetDirty(m);
            }
            AssetDatabase.SaveAssets();
        }

        private static void AlwaysInclude(string shaderName, bool include)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) return;
            Object gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
            if (gs == null) return;
            var so = new SerializedObject(gs);
            SerializedProperty list = so.FindProperty("m_AlwaysIncludedShaders");
            if (list == null) return;
            int at = -1;
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) at = i;
            if (include == at >= 0) return;
            if (include)
            {
                int n = list.arraySize;
                list.InsertArrayElementAtIndex(n);
                list.GetArrayElementAtIndex(n).objectReferenceValue = shader;
            }
            else
            {
                list.GetArrayElementAtIndex(at).objectReferenceValue = null;
                list.DeleteArrayElementAtIndex(at);
            }
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
        }

        /// <summary>No lightmaps, only exp² fog and no GPU instancing in this game: leave those variants out.</summary>
        private static void StripUnusedVariants()
        {
            Object gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
            if (gs == null) return;
            var so = new SerializedObject(gs);
            SetInt(so, "m_LightmapStripping", 1);
            foreach (string k in new[] { "m_LightmapKeepPlain", "m_LightmapKeepDirCombined", "m_LightmapKeepDynamicPlain",
                         "m_LightmapKeepDynamicDirCombined", "m_LightmapKeepShadowMask", "m_LightmapKeepSubtractive" })
                SetInt(so, k, 0);
            SetInt(so, "m_FogStripping", 1);
            SetInt(so, "m_FogKeepLinear", 0);
            SetInt(so, "m_FogKeepExp", 0);
            SetInt(so, "m_FogKeepExp2", 1);
            SetInt(so, "m_InstancingStripping", 1);
            if (so.ApplyModifiedProperties()) AssetDatabase.SaveAssets();
        }

        private static void SetInt(SerializedObject so, string name, int v)
        {
            SerializedProperty p = so.FindProperty(name);
            if (p == null) return;
            if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = v != 0;
            else if (p.propertyType == SerializedPropertyType.Integer || p.propertyType == SerializedPropertyType.Enum) p.intValue = v;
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
