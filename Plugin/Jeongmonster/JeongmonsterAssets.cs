using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Audio;

namespace Jeongmonster
{
    /// <summary>
    /// 모델/텍스처/소리/아이콘(전부 DLL 에 내장)과 머티리얼, 오디오 믹서를 관리한다.
    /// 머티리얼/믹서/바닐라 효과음은 게임 씬이 로드된 뒤(괴물이나 아이템이 처음 나타날 때) 준비한다.
    /// 모드 폴더에 scream.ogg / scream.wav / scream.mp3 를 두면 내장 괴성 대신 그 파일을 쓴다.
    /// </summary>
    internal static class JeongmonsterAssets
    {
        public static readonly CharacterAssets Jeong = new CharacterAssets("Jeongmonster");
        public static readonly CharacterAssets Yang = new CharacterAssets("Yangmonster");
        public static readonly CharacterAssets Pig = new CharacterAssets("Pigmonster", 0.2f);
        public static readonly CharacterAssets Chichi = new CharacterAssets("Chichimonster", 0.22f);
        public static readonly CharacterAssets Jw = new CharacterAssets("Jwmonster", 0.22f);

        /// <summary>Jeongmonster 괴성 전체</summary>
        public static AudioClip Scream;
        /// <summary>괴성 파일을 무음 구간으로 나눈 조각들 (짧은 비명/웃음용)</summary>
        public static List<AudioClip> Voices = new List<AudioClip>();
        /// <summary>조각 중 가장 큰 소리 (얼굴 앞에서 지르는 비명)</summary>
        public static AudioClip LoudestVoice;
        public static List<AudioClip> Crunches = new List<AudioClip>();
        public static AudioClip Silence;
        /// <summary>Jeongmonster 출산 소리</summary>
        public static AudioClip Birth;

        /// <summary>Yangmonster 대사 3개 (무음 부분을 잘라낸 것)</summary>
        public static List<AudioClip> YangVoices = new List<AudioClip>();

        /// <summary>Pigmonster 목소리 (사용자가 보낸 소리, 2초 간격으로 반복) / 돌진 예고 콧김 / 몸통 박치기</summary>
        public static AudioClip PigVoice, PigSnort, PigSlam;

        public static AudioClip BowTwang, BowDraw, ArrowHit, ArrowNock;
        public static Sprite BowIcon, ArrowIcon;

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

        private static Texture2D LoadTexture(string name, bool mips = true)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, mips) { name = "Jeongmonster_" + name };
            tex.LoadImage(Resource(name), true);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            return tex;
        }

        private static Sprite LoadSprite(string name)
        {
            Texture2D tex = LoadTexture(name, false);
            tex.filterMode = FilterMode.Bilinear;
            return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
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
            Yang.ShoesTex = Jeong.ShoesTex; // 같은 운동화

            Pig.Model = LoadModel("pigmonster_model.bin");
            Pig.SkinTex = LoadTexture("pig_skin.jpg");
            Pig.ClothesTex = LoadTexture("pig_clothes.jpg");
            Pig.ShoesTex = Jeong.ShoesTex;

            // Chichimonster / Jwmonster: 소리는 사용자가 나중에 보내 주기로 해서 아직 없음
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
            Scream = AudioLoader.LoadFirst(pluginDir, "scream");
            if (Scream != null)
                Plugin.Log.LogInfo($"Using custom scream sound '{Scream.name}' from the mod folder.");
            else
                Scream = AudioLoader.LoadWav(Resource("scream.wav"), "JeongmonsterScream");

            // 음량 (기본 2배). Yangmonster 대사와 출산 소리도 같은 크기로 맞춰 둔 파일이라 같은 배율을 쓴다.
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

            // Pigmonster: 목소리는 다른 괴물과 같은 크기로 맞춰 둔 파일이라 같은 배율
            PigVoice = AudioLoader.LoadWav(Resource("pig_voice.wav"), "PigmonsterVoice");
            AudioLoader.Amplify(PigVoice, gain);
            PigSnort = AudioLoader.LoadWav(Resource("pig_snort.wav"), "PigmonsterSnort");
            PigSlam = AudioLoader.LoadWav(Resource("pig_slam.wav"), "PigmonsterSlam");

            BowTwang = AudioLoader.LoadWav(Resource("bow_twang.wav"), "JeongmonsterBowTwang");
            BowDraw = AudioLoader.LoadWav(Resource("bow_draw.wav"), "JeongmonsterBowDraw");
            ArrowHit = AudioLoader.LoadWav(Resource("arrow_hit.wav"), "JeongmonsterArrowHit");
            ArrowNock = AudioLoader.LoadWav(Resource("arrow_nock.wav"), "JeongmonsterArrowNock");
            BowIcon = LoadSprite("bow_icon.png");
            ArrowIcon = LoadSprite("arrow_icon.png");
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

        internal static Material NewLit(string name, Texture2D tex, float smoothness)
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

        /// <summary>단색 머티리얼 (활/화살 등)</summary>
        public static Material ColorMaterial(string name, Color color, float smoothness, float metallic = 0f)
        {
            string key = "color:" + name;
            if (_materials.TryGetValue(key, out Material m) && m != null) return m;
            m = NewLit(name, Texture2D.whiteTexture, smoothness);
            SetIfHas(m, "_BaseColor", color);
            SetIfHas(m, "_Color", color);
            SetIfHas(m, "_Metallic", metallic);
            _materials[key] = m;
            return m;
        }

        public static Material RadarMaterial
        {
            get
            {
                if (_radar != null) return _radar;
                Shader unlit = Shader.Find("HDRP/Unlit");
                _radar = unlit != null ? new Material(unlit) : new Material(Jeong.GetMaterial("Skin"));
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

        // ------------------------------------------------------------------ vanilla audio

        /// <summary>
        /// 바닐라 적에게서 오디오 믹서 그룹(게임 볼륨 설정 적용)과 물어뜯는 소리를 빌려온다 (한 번만).
        /// </summary>
        private static void SearchVanilla()
        {
            if (_searchedVanilla || StartOfRound.Instance == null) return;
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
                        if (e == null || e.enemyType == null || e.enemyType.enemyPrefab == null) continue;
                        if (Plugin.IsModEnemy(e.enemyType)) continue;
                        var vanilla = e.enemyType.enemyPrefab.GetComponent<EnemyAI>();
                        if (vanilla == null) continue;
                        if (_mixer == null && vanilla.creatureVoice != null)
                            _mixer = vanilla.creatureVoice.outputAudioMixerGroup;
                        if (e.enemyType.hitBodySFX != null)
                        {
                            if (Plugin.EnemyType != null && Plugin.EnemyType.hitBodySFX == null) Plugin.EnemyType.hitBodySFX = e.enemyType.hitBodySFX;
                            if (Plugin.YangEnemyType != null && Plugin.YangEnemyType.hitBodySFX == null) Plugin.YangEnemyType.hitBodySFX = e.enemyType.hitBodySFX;
                            if (Plugin.PigEnemyType != null && Plugin.PigEnemyType.hitBodySFX == null) Plugin.PigEnemyType.hitBodySFX = e.enemyType.hitBodySFX;
                            if (Plugin.ChichiEnemyType != null && Plugin.ChichiEnemyType.hitBodySFX == null) Plugin.ChichiEnemyType.hitBodySFX = e.enemyType.hitBodySFX;
                            if (Plugin.JwEnemyType != null && Plugin.JwEnemyType.hitBodySFX == null) Plugin.JwEnemyType.hitBodySFX = e.enemyType.hitBodySFX;
                        }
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

        /// <summary>게임의 오디오 믹서(볼륨 설정)를 이 오브젝트의 모든 AudioSource 에 연결한다.</summary>
        public static void ApplyMixer(GameObject go)
        {
            SearchVanilla();
            if (_mixer == null || go == null) return;
            foreach (AudioSource src in go.GetComponentsInChildren<AudioSource>(true))
                src.outputAudioMixerGroup = _mixer;
        }

        public static void SetupAudio(EnemyAI ai) => ApplyMixer(ai.gameObject);
    }
}
