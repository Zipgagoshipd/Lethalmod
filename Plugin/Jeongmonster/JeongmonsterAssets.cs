using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Audio;

namespace Jeongmonster
{
    /// <summary>
    /// 모델/텍스처/소리(전부 DLL 에 내장)와 머티리얼, 오디오 믹서를 관리한다.
    /// 머티리얼/믹서/바닐라 효과음은 게임 씬이 로드된 뒤(괴물이 처음 나타날 때) 준비한다.
    /// 모드 폴더에 scream.ogg / scream.wav / scream.mp3 를 두면 내장 괴성 대신 그 파일을 쓴다.
    /// </summary>
    internal static class JeongmonsterAssets
    {
        public static JeongmonsterModelData Model;
        public static Texture2D SkinTex, ClothesTex, ShoesTex;

        /// <summary>괴성 전체</summary>
        public static AudioClip Scream;
        /// <summary>괴성 파일을 무음 구간으로 나눈 조각들 (짧은 비명/웃음용)</summary>
        public static List<AudioClip> Voices = new List<AudioClip>();
        /// <summary>조각 중 가장 큰 소리 (얼굴 앞에서 지르는 비명)</summary>
        public static AudioClip LoudestVoice;
        public static List<AudioClip> Crunches = new List<AudioClip>();
        public static AudioClip Silence;

        private static readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();
        private static Material _radar;
        private static AudioMixerGroup _mixer;
        private static bool _searchedVanilla;

        private static byte[] Resource(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Jeongmonster." + name))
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

        public static void Load(string pluginDir)
        {
            using (var ms = new MemoryStream(Resource("jeongmonster_model.bin")))
                Model = ModelLoader.Load(ms);
            SkinTex = LoadTexture("skin.jpg");
            ClothesTex = LoadTexture("clothes.jpg");
            ShoesTex = LoadTexture("shoes.jpg");

            Silence = AudioLoader.CreateSilence();
            Scream = AudioLoader.LoadFirst(pluginDir, "scream");
            if (Scream != null)
                Plugin.Log.LogInfo($"Using custom scream sound '{Scream.name}' from the mod folder.");
            else
                Scream = AudioLoader.LoadWav(Resource("scream.wav"), "JeongmonsterScream");

            // 음량 (기본 2배)
            AudioLoader.Amplify(Scream, Mathf.Clamp(Plugin.Cfg.VoiceVolume.Value, 0f, 4f));

            Voices = AudioLoader.SplitBySilence(Scream);
            if (Voices.Count == 0) Voices.Add(Scream);
            LoudestVoice = Voices.OrderByDescending(Loudness).First();
            for (int i = 0; i < 3; i++) Crunches.Add(AudioLoader.CreateCrunch(11 + i * 7));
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

        // ------------------------------------------------------------------ materials

        private static Material NewLit(string name, Texture2D tex, float smoothness)
        {
            Material m;
            Shader lit = Shader.Find("HDRP/Lit");
            if (lit != null)
            {
                m = new Material(lit);
            }
            else
            {
                Plugin.Log.LogWarning("HDRP/Lit shader not found, copying a player material instead.");
                var player = StartOfRound.Instance != null && StartOfRound.Instance.allPlayerScripts.Length > 0
                    ? StartOfRound.Instance.allPlayerScripts[0].thisPlayerModel
                    : null;
                m = player != null ? new Material(player.sharedMaterial) : new Material(Shader.Find("Standard"));
                if (m.HasProperty("_NormalMap")) m.SetTexture("_NormalMap", null);
                m.DisableKeyword("_NORMALMAP");
            }
            m.name = "Jeongmonster_" + name;
            SetIfHas(m, "_BaseColorMap", tex);
            SetIfHas(m, "_MainTex", tex);
            SetIfHas(m, "_BaseColor", Color.white);
            SetIfHas(m, "_Color", Color.white);
            SetIfHas(m, "_Smoothness", smoothness);
            SetIfHas(m, "_Metallic", 0f);
            return m;
        }

        public static Material GetMaterial(string name)
        {
            if (_materials.TryGetValue(name, out Material m) && m != null) return m;
            switch (name)
            {
                case "Skin": m = NewLit(name, SkinTex, 0.32f); break;
                case "Clothes": m = NewLit(name, ClothesTex, 0.12f); break;
                case "Shoes": m = NewLit(name, ShoesTex, 0.25f); break;
                default: m = NewLit(name, Texture2D.grayTexture, 0.2f); break;
            }
            _materials[name] = m;
            return m;
        }

        public static Material RadarMaterial
        {
            get
            {
                if (_radar != null) return _radar;
                Shader unlit = Shader.Find("HDRP/Unlit");
                _radar = unlit != null ? new Material(unlit) : new Material(GetMaterial("Skin"));
                _radar.name = "JeongmonsterRadarDot";
                SetIfHas(_radar, "_UnlitColor", Color.red);
                SetIfHas(_radar, "_BaseColorMap", Texture2D.whiteTexture);
                SetIfHas(_radar, "_BaseColor", Color.red);
                SetIfHas(_radar, "_Color", Color.red);
                return _radar;
            }
        }

        private static void SetIfHas(Material m, string prop, Texture t) { if (m.HasProperty(prop)) m.SetTexture(prop, t); }
        private static void SetIfHas(Material m, string prop, Color c) { if (m.HasProperty(prop)) m.SetColor(prop, c); }
        private static void SetIfHas(Material m, string prop, float f) { if (m.HasProperty(prop)) m.SetFloat(prop, f); }

        public static void ApplyMaterials(GameObject root)
        {
            foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.sharedMaterials = Model.Materials.Select(GetMaterial).ToArray();
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
                if (r.gameObject.name == JeongmonsterPrefab.RadarDotName)
                    r.sharedMaterial = RadarMaterial;
        }

        // ------------------------------------------------------------------ vanilla audio

        /// <summary>
        /// 바닐라 적에게서 오디오 믹서 그룹(게임 볼륨 설정 적용)과 물어뜯는 소리를 빌려온다.
        /// </summary>
        public static void SetupAudio(JeongmonsterAI ai)
        {
            if (!_searchedVanilla && StartOfRound.Instance != null)
            {
                _searchedVanilla = true;
                var vanillaCrunch = new List<AudioClip>();
                foreach (SelectableLevel level in StartOfRound.Instance.levels)
                {
                    if (level == null) continue;
                    foreach (var list in new[] { level.Enemies, level.OutsideEnemies, level.DaytimeEnemies })
                    {
                        if (list == null) continue;
                        foreach (SpawnableEnemyWithRarity e in list)
                        {
                            if (e == null || e.enemyType == null || e.enemyType == Plugin.EnemyType || e.enemyType.enemyPrefab == null) continue;
                            var vanilla = e.enemyType.enemyPrefab.GetComponent<EnemyAI>();
                            if (vanilla == null) continue;
                            if (_mixer == null && vanilla.creatureVoice != null)
                                _mixer = vanilla.creatureVoice.outputAudioMixerGroup;
                            if (Plugin.EnemyType.hitBodySFX == null && e.enemyType.hitBodySFX != null)
                                Plugin.EnemyType.hitBodySFX = e.enemyType.hitBodySFX;
                            if (vanilla is MouthDogAI dog && dog.killPlayerSFX != null) vanillaCrunch.Add(dog.killPlayerSFX);
                            if (vanilla is CaveDwellerAI cave && cave.biteSFX != null) vanillaCrunch.Add(cave.biteSFX);
                        }
                    }
                }
                vanillaCrunch = vanillaCrunch.Distinct().ToList();
                if (vanillaCrunch.Count > 0)
                {
                    Crunches = vanillaCrunch.Concat(Crunches.Take(1)).ToList();
                    Plugin.Log.LogInfo($"Borrowed {vanillaCrunch.Count} vanilla bite sounds.");
                }
            }

            if (_mixer != null)
            {
                foreach (AudioSource src in ai.GetComponentsInChildren<AudioSource>(true))
                    src.outputAudioMixerGroup = _mixer;
            }
        }
    }
}
