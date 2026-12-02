using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongmonsterREPO
{
    internal enum MonsterKind
    {
        Jeong,
        Yang,
        Pig,
        Chichi,
        Jw,
    }

    /// <summary>
    /// 괴물 한 종류의 모델/텍스처/머티리얼 (리썰 컴퍼니 판과 같은 파일).
    /// 모두 같은 형식(JMON)의 모델과 같은 뼈 구조를 쓰고 텍스처만 다르다 (안경 쓴 괴물은 Glasses/GlassesGold 메쉬가 더 있음).
    /// </summary>
    internal class CharacterAssets
    {
        public readonly MonsterKind Kind;
        public readonly string Name;
        public readonly float SkinSmoothness;
        public JeongmonsterModelData Model;
        public Texture2D SkinTex, ClothesTex, ShoesTex;
        private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();

        public CharacterAssets(MonsterKind kind, string name, float skinSmoothness = 0.3f)
        {
            Kind = kind;
            Name = name;
            SkinSmoothness = skinSmoothness;
        }

        public Material GetMaterial(string sub)
        {
            if (_materials.TryGetValue(sub, out Material m) && m != null) return m;
            switch (sub)
            {
                case "Skin": m = MonsterAssets.NewMaterial(Name + "_Skin", SkinTex, Color.white, SkinSmoothness); break;
                case "Clothes": m = MonsterAssets.NewMaterial(Name + "_Clothes", ClothesTex, Color.white, 0.1f); break;
                case "Shoes": m = MonsterAssets.NewMaterial(Name + "_Shoes", ShoesTex, Color.white, 0.25f); break;
                case "Glasses": m = MonsterAssets.NewMaterial(Name + "_Glasses", null, new Color(0.035f, 0.032f, 0.032f), 0.55f); break;
                case "GlassesGold": m = MonsterAssets.NewMaterial(Name + "_GlassesGold", null, new Color(0.78f, 0.6f, 0.32f), 0.7f, 0.85f); break;
                default: m = MonsterAssets.NewMaterial(Name + "_" + sub, null, Color.gray, 0.2f); break;
            }
            _materials[sub] = m;
            return m;
        }

        public Material[] Materials() => Model.Materials.Select(GetMaterial).ToArray();
    }

    internal static class MonsterAssets
    {
        public static readonly CharacterAssets Jeong = new CharacterAssets(MonsterKind.Jeong, "Jeongmonster");
        public static readonly CharacterAssets Yang = new CharacterAssets(MonsterKind.Yang, "Yangmonster");
        public static readonly CharacterAssets Pig = new CharacterAssets(MonsterKind.Pig, "Pigmonster", 0.2f);
        public static readonly CharacterAssets Chichi = new CharacterAssets(MonsterKind.Chichi, "Chichimonster", 0.22f);
        public static readonly CharacterAssets Jw = new CharacterAssets(MonsterKind.Jw, "Jwmonster", 0.22f);

        public static CharacterAssets For(MonsterKind k)
        {
            switch (k)
            {
                case MonsterKind.Jeong: return Jeong;
                case MonsterKind.Yang: return Yang;
                case MonsterKind.Pig: return Pig;
                case MonsterKind.Chichi: return Chichi;
                default: return Jw;
            }
        }

        // 소리 (리썰 판과 같음)
        public static AudioClip Scream, LoudestVoice, Birth, Silence;
        public static List<AudioClip> Voices = new List<AudioClip>();
        public static List<AudioClip> Crunches = new List<AudioClip>();
        public static List<AudioClip> YangVoices = new List<AudioClip>();
        public static AudioClip PigVoice, PigSnort, PigSlam;
        public static AudioClip BowTwang, BowDraw, ArrowHit, ArrowNock;

        /// <summary>머티리얼에 쓸 게임 셰이더 (Standard 가 없으면 틀로 쓴 바닐라 적의 셰이더)</summary>
        public static Shader Shader;

        private static byte[] Resource(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("JeongmonsterREPO." + name))
            {
                if (s == null) throw new FileNotFoundException("embedded resource missing: " + name);
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        private static Texture2D LoadTexture(string name)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = "Jeongmonster_" + name };
            tex.LoadImage(Resource(name), true);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            return tex;
        }

        private static JeongmonsterModelData LoadModel(string name)
        {
            using (var ms = new MemoryStream(Resource(name)))
                return ModelLoader.Load(ms);
        }

        public static void Load(string pluginDir)
        {
            Jeong.Model = LoadModel("jeongmonster_model.bin");
            Jeong.SkinTex = LoadTexture("skin.jpg");
            Jeong.ClothesTex = LoadTexture("clothes.jpg");
            Jeong.ShoesTex = LoadTexture("shoes.jpg");

            Yang.Model = LoadModel("yangmonster_model.bin");
            Yang.SkinTex = LoadTexture("yang_skin.jpg");
            Yang.ClothesTex = LoadTexture("yang_clothes.jpg");
            Yang.ShoesTex = Jeong.ShoesTex;

            Pig.Model = LoadModel("pigmonster_model.bin");
            Pig.SkinTex = LoadTexture("pig_skin.jpg");
            Pig.ClothesTex = LoadTexture("pig_clothes.jpg");
            Pig.ShoesTex = Jeong.ShoesTex;

            Chichi.Model = LoadModel("chichimonster_model.bin");
            Chichi.SkinTex = LoadTexture("chichi_skin.jpg");
            Chichi.ClothesTex = LoadTexture("chichi_clothes.jpg");
            Chichi.ShoesTex = Jeong.ShoesTex;

            Jw.Model = LoadModel("jwmonster_model.bin");
            Jw.SkinTex = LoadTexture("jw_skin.jpg");
            Jw.ClothesTex = LoadTexture("jw_clothes.jpg");
            Jw.ShoesTex = Jeong.ShoesTex;

            float gain = Mathf.Clamp(Plugin.Cfg.VoiceVolume.Value, 0f, 4f);
            Silence = AudioLoader.CreateSilence();
            // 모드 폴더에 scream.wav/.ogg/.mp3 를 넣으면 그 소리를 쓴다 (리썰 판과 같음)
            Scream = AudioLoader.LoadFirst(pluginDir, "scream") ?? AudioLoader.LoadWav(Resource("scream.wav"), "JeongmonsterScream");
            AudioLoader.Amplify(Scream, gain);
            Voices = AudioLoader.SplitBySilence(Scream);
            if (Voices.Count == 0) Voices.Add(Scream);
            LoudestVoice = Voices.OrderByDescending(Loudness).First();
            for (int i = 0; i < 3; i++) Crunches.Add(AudioLoader.CreateCrunch(11 + i * 7));
            Birth = AudioLoader.LoadWav(Resource("birth.wav"), "JeongmonsterBirth");
            AudioLoader.Amplify(Birth, gain);

            for (int i = 1; i <= 3; i++)
            {
                AudioClip v = AudioLoader.LoadWav(Resource($"yang_voice_{i}.wav"), $"YangmonsterVoice{i}");
                AudioLoader.Amplify(v, gain);
                YangVoices.Add(v);
            }

            PigVoice = AudioLoader.LoadWav(Resource("pig_voice.wav"), "PigmonsterVoice");
            AudioLoader.Amplify(PigVoice, gain);
            PigSnort = AudioLoader.LoadWav(Resource("pig_snort.wav"), "PigmonsterSnort");
            PigSlam = AudioLoader.LoadWav(Resource("pig_slam.wav"), "PigmonsterSlam");

            BowTwang = AudioLoader.LoadWav(Resource("bow_twang.wav"), "JeongmonsterBowTwang");
            BowDraw = AudioLoader.LoadWav(Resource("bow_draw.wav"), "JeongmonsterBowDraw");
            ArrowHit = AudioLoader.LoadWav(Resource("arrow_hit.wav"), "JeongmonsterArrowHit");
            ArrowNock = AudioLoader.LoadWav(Resource("arrow_nock.wav"), "JeongmonsterArrowNock");
        }

        private static float Loudness(AudioClip c)
        {
            var d = new float[c.samples * c.channels];
            c.GetData(d, 0);
            double acc = 0;
            foreach (float s in d) acc += s * s;
            return (float)(acc / Mathf.Max(1, d.Length)) * Mathf.Min(c.length, 2f);
        }

        public static AudioClip RandomVoice() => Voices[Random.Range(0, Voices.Count)];
        public static AudioClip RandomCrunch() => Crunches[Random.Range(0, Crunches.Count)];

        private static UnityEngine.Audio.AudioMixerGroup _sfx;

        /// <summary>게임의 효과음 믹서 그룹 (음량 설정이 적용되게). 없으면 null</summary>
        public static UnityEngine.Audio.AudioMixerGroup SfxGroup()
        {
            if (_sfx != null) return _sfx;
            AudioManager am = AudioManager.instance;
            if (am == null || am.SoundMasterGroup == null) return null;
            try
            {
                UnityEngine.Audio.AudioMixerGroup[] g = am.SoundMasterGroup.audioMixer.FindMatchingGroups("Sound Effects");
                _sfx = g != null && g.Length > 0 ? g[0] : am.SoundMasterGroup;
            }
            catch
            {
                _sfx = am.SoundMasterGroup;
            }
            return _sfx;
        }

        /// <summary>게임의 Standard(빌트인) 셰이더 머티리얼</summary>
        public static Material NewMaterial(string name, Texture2D tex, Color color, float smoothness, float metallic = 0f)
        {
            Shader sh = Shader != null ? Shader : UnityEngine.Shader.Find("Standard");
            var m = new Material(sh) { name = name, color = color };
            if (tex != null) m.mainTexture = tex;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_BaseMap") && tex != null) m.SetTexture("_BaseMap", tex);
            return m;
        }
    }
}
