using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace JeongHouse
{
    /// <summary>Model + textures of one monster (the same files as the Jeongmonster mods).</summary>
    internal class CharacterAssets
    {
        public MonsterKind Kind;
        public JeongmonsterModelData Model;
        public Texture2D Skin, Clothes, Shoes;
        public float SkinSmooth = 0.3f;
        private readonly Dictionary<string, Material> _mats = new Dictionary<string, Material>();

        public Material Get(string sub)
        {
            if (_mats.TryGetValue(sub, out Material m)) return m;
            switch (sub)
            {
                case "Skin": m = Make(Kind + "_Skin", Skin, Color.white, SkinSmooth, 0f); break;
                case "Clothes": m = Make(Kind + "_Clothes", Clothes, Color.white, 0.12f, 0f); break;
                case "Shoes": m = Make(Kind + "_Shoes", Shoes, Color.white, 0.25f, 0f); break;
                case "Glasses": m = Make(Kind + "_Glasses", null, new Color(0.035f, 0.032f, 0.032f), 0.55f, 0f); break;
                case "GlassesGold": m = Make(Kind + "_GlassesGold", null, new Color(0.78f, 0.6f, 0.32f), 0.7f, 0.85f); break;
                default: m = Make(Kind + "_" + sub, null, Color.gray, 0.2f, 0f); break;
            }
            _mats[sub] = m;
            return m;
        }

        private static Material Make(string name, Texture2D tex, Color c, float smooth, float metal)
        {
            Material m = Mats.Plain(name, c, smooth, metal);
            if (tex != null) m.SetTexture("_MainTex", tex);
            return m;
        }

        public Material[] Materials() => Model.Materials.Select(Get).ToArray();
    }

    internal static class MonsterModel
    {
        public const float ModelHeight = 1.35f;
        private static readonly Dictionary<MonsterKind, CharacterAssets> _assets = new Dictionary<MonsterKind, CharacterAssets>();

        public static CharacterAssets Assets(MonsterKind k)
        {
            if (_assets.TryGetValue(k, out CharacterAssets a)) return a;
            string file, prefix;
            float smooth = 0.3f;
            switch (k)
            {
                case MonsterKind.Jeong: file = "jeongmonster"; prefix = "jeong"; break;
                case MonsterKind.Yang: file = "yangmonster"; prefix = "yang"; break;
                case MonsterKind.Pig: file = "pigmonster"; prefix = "pig"; smooth = 0.2f; break;
                case MonsterKind.Chichi: file = "chichimonster"; prefix = "chichi"; smooth = 0.22f; break;
                default: file = "jwmonster"; prefix = "jw"; smooth = 0.22f; break;
            }
            a = new CharacterAssets { Kind = k, SkinSmooth = smooth };
            using (var ms = new MemoryStream(Res.Bytes("Models/" + file)))
                a.Model = ModelLoader.Load(ms);
            a.Skin = Res.Tex("Models/" + prefix + "_skin", false, true);
            a.Clothes = Res.Tex("Models/" + prefix + "_clothes", false, true);
            a.Shoes = Res.Tex("Models/shoes", false, true);
            _assets[k] = a;
            return a;
        }

        internal class Parts
        {
            public Transform ModelRoot;
            public Transform[] Bones;
            public AudioSource Voice, VoiceFx, Sfx;
            public SkinnedMeshRenderer Renderer;
        }

        public static Parts Build(CharacterAssets ch, Transform parent, Vector3 localPos, float scale, int layer)
        {
            JeongmonsterModelData model = ch.Model;
            var parts = new Parts();
            var root = new GameObject("ModelRoot") { layer = layer };
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            root.transform.localScale = Vector3.one * scale;
            parts.ModelRoot = root.transform;
            var bones = new Transform[model.BoneNames.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                var b = new GameObject(model.BoneNames[i]) { layer = layer };
                int p = model.BoneParents[i];
                b.transform.SetParent(p < 0 ? root.transform : bones[p], false);
                b.transform.localPosition = model.BonePositions[i] - (p < 0 ? Vector3.zero : model.BonePositions[p]);
                bones[i] = b.transform;
            }
            parts.Bones = bones;
            var body = new GameObject("Body") { layer = layer };
            body.transform.SetParent(root.transform, false);
            var smr = body.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = model.Mesh;
            smr.bones = bones;
            smr.rootBone = bones[model.BoneIndex("Hips")];
            smr.quality = SkinQuality.Bone4;
            smr.updateWhenOffscreen = true;
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            smr.sharedMaterials = ch.Materials();
            parts.Renderer = smr;
            Transform head = bones[model.BoneIndex("Head")];
            var eye = new GameObject("Eye").transform;
            eye.SetParent(head, false);
            eye.localPosition = new Vector3(0f, 0.033f, 0.08f);
            parts.Voice = AddAudio(head, "Voice", 30f);
            parts.VoiceFx = AddAudio(head, "VoiceFx", 34f);
            parts.Sfx = AddAudio(root.transform, "Sfx", 20f);
            return parts;
        }

        private static AudioSource AddAudio(Transform parent, string name, float maxDistance)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, -0.03f, 0.08f);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.dopplerLevel = 0f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = 2.5f;
            src.maxDistance = maxDistance;
            return src;
        }

        public static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                Transform r = FindDeep(c, name);
                if (r != null) return r;
            }
            return null;
        }
    }
}
