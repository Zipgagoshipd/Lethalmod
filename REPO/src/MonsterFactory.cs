using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using REPOLib.Modules;
using UnityEngine;
using Object = UnityEngine.Object;

namespace JeongmonsterREPO
{
    /// <summary>
    /// 괴물 프리팹 만들기 (Unity 에디터/에셋번들 없이 코드로).
    ///
    /// R.E.P.O. 의 적은 여러 부품이 맞물려 움직인다: EnemyParent(소환/사라짐 주기), Enemy(상태), EnemyNavMeshAgent(길찾기),
    /// EnemyRigidbody(물리 몸통 - 플레이어가 집어 던질 수 있음), EnemyHealth, EnemyVision, EnemyOnScreen ...
    /// 이것들을 처음부터 새로 짜 맞추는 대신, 게임에 있는 바닐라 적 하나(설정 TemplateEnemies, 기본 Robe)를 틀로 복제해서
    ///  1) 그 적만의 AI/애니메이션 스크립트와 모습(렌더러, 파티클, 조명)과 공격 판정(HurtCollider)을 떼어내고
    ///  2) 물리 몸통의 충돌체를 이 괴물 크기에 맞게 늘이고 줄이고
    ///  3) 그 자리에 이 모드의 모델(뼈 + 스킨 메쉬)과 AI 컴포넌트를 붙인 뒤
    ///  4) REPOLib 네트워크 프리팹("Enemies/Jeongmonster" 등)과 EnemySetup 으로 등록한다.
    /// 모든 클라이언트가 게임을 켤 때 똑같이 만들기 때문에 호스트가 소환하면 모두에게 같은 괴물이 생긴다.
    /// </summary>
    internal static class MonsterFactory
    {
        public static bool Built;
        public static readonly Dictionary<MonsterKind, EnemySetup> Setups = new Dictionary<MonsterKind, EnemySetup>();
        public static PrefabRef BowRef;
        public static string TemplateName = "?";

        private static GameObject _holder;
        private static float _nextTry;
        private static bool _bowTried;
        private static readonly HashSet<string> _logged = new HashSet<string>();

        /// <summary>틀에서 그대로 쓰는 바닐라 적 부품 (이름이 Enemy 로 시작하지만 그 적만의 것이 아닌 것)</summary>
        private static readonly HashSet<string> GenericEnemyParts = new HashSet<string>
        {
            "EnemyParent", "Enemy", "EnemyNavMeshAgent", "EnemyRigidbody", "EnemyVision", "EnemyHealth", "EnemyOnScreen",
            "EnemyPlayerDistance", "EnemyPlayerRoom", "EnemyStateSpawn", "EnemyStateDespawn", "EnemyStateStunned",
            "EnemyStateInvestigate", "EnemyStateChaseBegin", "EnemyStateChase", "EnemyStateChaseSlow", "EnemyStateChaseEnd",
            "EnemyStateLookUnder", "EnemyStateRoaming", "EnemyStateSneak", "EnemyGrounded", "EnemyJump", "EnemyJumpSurface",
            "EnemyAttackStuckPhysObject", "EnemyPitCheck",
        };

        public static void LogOnce(string key, string msg)
        {
            if (_logged.Add(key)) Plugin.Log.LogWarning(msg);
        }

        private static float Now => Time.realtimeSinceStartup;

        public static void TryBuild()
        {
            if (Built || Now < _nextTry) return;
            _nextTry = Now + 3f;
            EnemyDirector director = EnemyDirector.instance;
            if (director == null) return;

            if (!FindTemplate(director, out EnemySetup templateSetup, out GameObject template)) return;
            TemplateName = template.name;

            if (_holder == null)
            {
                _holder = new GameObject("JeongmonsterPrefabs");
                _holder.SetActive(false);   // 이 아래에 만든 복제본은 Awake 가 안 불림 (프리팹처럼)
                Object.DontDestroyOnLoad(_holder);
                _holder.hideFlags = HideFlags.HideAndDontSave;
            }
            if (MonsterAssets.Shader == null || MonsterAssets.Shader.name != "Standard")
            {
                Shader std = Shader.Find("Standard");
                MonsterAssets.Shader = std != null ? std : TemplateShader(template);
            }

            foreach (MonsterKind kind in Enum.GetValues(typeof(MonsterKind)))
            {
                try
                {
                    Setups[kind] = BuildMonster(kind, template, templateSetup);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"Building {kind} failed: {e}");
                }
            }
            Built = Setups.Count > 0;
            Plugin.Log.LogInfo($"Built {Setups.Count} monsters on top of the vanilla enemy \"{TemplateName}\".");
            TryBuildBow();
        }

        // ================================================================ 틀 고르기

        private static bool FindTemplate(EnemyDirector director, out EnemySetup setup, out GameObject prefab)
        {
            setup = null;
            prefab = null;
            var all = new List<EnemySetup>();
            foreach (List<EnemySetup> list in new[] { director.enemiesDifficulty1, director.enemiesDifficulty2, director.enemiesDifficulty3 })
                if (list != null) all.AddRange(list.Where(s => s != null && s.spawnObjects != null && s.spawnObjects.Count == 1));
            if (all.Count == 0) return false;

            string[] wanted = Plugin.Cfg.TemplateEnemies.Value.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim().ToLowerInvariant()).Where(s => s.Length > 0).ToArray();
            IEnumerable<EnemySetup> ordered = all.OrderBy(s =>
            {
                string n = s.name.ToLowerInvariant();
                int i = Array.FindIndex(wanted, w => n.Contains(w));
                return i < 0 ? 999 : i;
            });
            foreach (EnemySetup s in ordered)
            {
                GameObject p;
                try
                {
                    p = s.spawnObjects[0].Prefab;
                }
                catch (Exception e)
                {
                    LogOnce("tpl" + s.name, $"Could not load {s.name}: {e.Message}");
                    continue;
                }
                if (p == null || p.GetComponent<EnemyParent>() == null) continue;
                if (p.GetComponentInChildren<Enemy>(true) == null || p.GetComponentInChildren<EnemyNavMeshAgent>(true) == null ||
                    p.GetComponentInChildren<EnemyRigidbody>(true) == null || p.GetComponentInChildren<EnemyHealth>(true) == null) continue;
                setup = s;
                prefab = p;
                return true;
            }
            LogOnce("notpl", "No usable vanilla enemy found as a template yet (will retry).");
            return false;
        }

        private static Shader TemplateShader(GameObject template)
        {
            foreach (Renderer r in template.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r.sharedMaterial == null) continue;
                return r.sharedMaterial.shader;
            }
            return Shader.Find("Diffuse");
        }

        // ================================================================ 괴물 하나 만들기

        private struct Shape
        {
            public float Height, Width, Depth, Height2;   // Height = 모델 키, Height2 = 충돌체 높이
            public EnemyType Type;
            public EnemyParent.Difficulty Difficulty;
        }

        private static Shape ShapeOf(MonsterKind k, float size)
        {
            float h = MonsterModel.HumanHeight * size;
            switch (k)
            {
                case MonsterKind.Pig:
                    return new Shape { Height = h, Width = 1.0f * size, Depth = 0.9f * size, Height2 = h, Type = EnemyType.Heavy, Difficulty = EnemyParent.Difficulty.Difficulty2 };
                case MonsterKind.Jw:
                    // 거미처럼 엎드려 기어 다님: 낮고 앞뒤로 김
                    return new Shape { Height = h, Width = 0.9f * size, Depth = 1.5f * size, Height2 = 0.75f * size, Type = EnemyType.Light, Difficulty = EnemyParent.Difficulty.Difficulty2 };
                case MonsterKind.Yang:
                    return new Shape { Height = h, Width = 0.55f * size, Depth = 0.45f * size, Height2 = h, Type = EnemyType.Light, Difficulty = EnemyParent.Difficulty.Difficulty2 };
                default:
                    return new Shape { Height = h, Width = 0.6f * size, Depth = 0.5f * size, Height2 = h, Type = EnemyType.Medium, Difficulty = EnemyParent.Difficulty.Difficulty2 };
            }
        }

        private static EnemySetup BuildMonster(MonsterKind kind, GameObject template, EnemySetup templateSetup)
        {
            CharacterAssets ch = MonsterAssets.For(kind);
            MonsterCfg cfg = Plugin.Cfg.For(kind);
            GameObject go = Object.Instantiate(template, _holder.transform);
            go.name = ch.Name;

            var parent = go.GetComponent<EnemyParent>();
            Enemy enemy = go.GetComponentInChildren<Enemy>(true);
            EnemyRigidbody erb = go.GetComponentInChildren<EnemyRigidbody>(true);
            EnemyHealth health = go.GetComponentInChildren<EnemyHealth>(true);

            List<Type> removed = StripTemplate(go);

            Shape shape = ShapeOf(kind, Mathf.Clamp(cfg.Size.Value, 0.3f, 3f));
            Transform body = erb.transform;
            float ground = FitColliders(body, new Vector3(shape.Width, shape.Height2, shape.Depth), ch.Name);
            float ls = Mathf.Max(0.01f, body.lossyScale.y);   // 보통 1 (틀의 몸통 크기 배율)

            // 모델: 물리 몸통에 붙여서 같이 움직이고 같이 던져짐. 발은 몸통 충돌체 바닥에.
            float scale = shape.Height / MonsterModel.ModelHeight / ls;
            int layer = body.gameObject.layer;
            MonsterModel.Parts parts = MonsterModel.Build(ch, body, new Vector3(0f, ground, 0f), scale, layer);

            // 시선/중심/화면 판정 위치를 모델에 맞춤 (Jw 는 엎드린 자세 기준). 몸통 기준 좌표 (m / ls)
            bool crawler = kind == MonsterKind.Jw;
            float eyeY = ground + (crawler ? 0.55f : shape.Height * 0.93f) / ls;
            float eyeZ = (crawler ? shape.Depth * 0.45f : 0.12f) / ls;
            Vector3 W(float y, float z = 0f) => body.TransformPoint(new Vector3(0f, y, z));
            if (enemy.CenterTransform != null) enemy.CenterTransform.position = W(ground + shape.Height2 * 0.55f / ls);
            if (enemy.KillLookAtTransform != null) enemy.KillLookAtTransform.position = W(eyeY, eyeZ);
            EnemyVision vision = go.GetComponentInChildren<EnemyVision>(true);
            if (vision != null && vision.VisionTransform != null) vision.VisionTransform.position = W(eyeY, eyeZ);
            EnemyOnScreen onScreen = go.GetComponentInChildren<EnemyOnScreen>(true);
            if (onScreen != null && onScreen.points != null)
            {
                for (int i = 0; i < onScreen.points.Length; i++)
                {
                    if (onScreen.points[i] == null) continue;
                    float k = onScreen.points.Length == 1 ? 0.6f : i / (float)(onScreen.points.Length - 1);
                    onScreen.points[i].position = W(ground + (0.1f + (shape.Height2 - 0.15f) * (1f - k)) / ls);
                }
            }
            EnemyPlayerDistance dist = go.GetComponentInChildren<EnemyPlayerDistance>(true);
            if (dist != null && dist.CheckTransform != null) dist.CheckTransform.position = W(eyeY, eyeZ);

            // 이름/세기/체력
            parent.enemyName = ch.Name;
            if (EnemyNamePatch.Applied)
            try
            {
                var label = ScriptableObject.CreateInstance<LocalizedAsset>();
                label.name = "LocalizedAsset - " + ch.Name;
                Object.DontDestroyOnLoad(label);
                EnemyNamePatch.Names[label] = ch.Name;
                parent.enemyNameLocalized = label;
            }
            catch (Exception e)
            {
                LogOnce("label", "Could not set the enemy display name: " + e.Message);
            }
            parent.difficulty = shape.Difficulty;
            enemy.Type = shape.Type;
            health.health = Mathf.Max(1, cfg.Health.Value);
            health.healthCurrent = health.health;
            health.renderers = new List<MeshRenderer>();
            health.sharedMaterials = new List<Material>();
            health.instancedMaterials = new List<Material>();
            health.meshParent = parts.ModelRoot;

            // AI
            Type aiType = AiType(kind);
            var ai = (MonsterAI)enemy.gameObject.AddComponent(aiType);
            ai.Kind = kind;
            ai.ModelRoot = parts.ModelRoot;
            ai.Voice = parts.Voice;
            ai.VoiceFx = parts.VoiceFx;
            ai.Sfx = parts.Sfx;
            ai.FullScale = scale;
            ai.GroundY = ground;
            ai.BodyHeight = shape.Height2;
            ai.BodyDepth = shape.Depth;
            ai.OnPrefabBuilt();

            // 등록
            string id = "Enemies/" + go.name;
            PrefabRef prefabRef = NetworkPrefabs.RegisterNetworkPrefab(id, go);
            if (prefabRef == null) throw new Exception("network prefab registration failed for " + id);
            var group = MonsterAssets.SfxGroup();
            if (group != null)
                foreach (AudioSource src in parts.ModelRoot.GetComponentsInChildren<AudioSource>(true)) src.outputAudioMixerGroup = group;

            var setup = ScriptableObject.CreateInstance<EnemySetup>();
            setup.name = "Enemy - " + go.name;
            setup.spawnObjects = new List<PrefabRef> { prefabRef };
            setup.rarityPreset = templateSetup.rarityPreset;
            setup.levelsCompletedCondition = false;
            Object.DontDestroyOnLoad(setup);
            Plugin.Log.LogInfo($"{ch.Name}: removed template parts [{string.Join(", ", removed.Select(t => t.Name).Distinct())}], " +
                               $"height {shape.Height:F2} m, ground offset {ground:F2}");
            return setup;
        }

        private static Type AiType(MonsterKind k)
        {
            switch (k)
            {
                case MonsterKind.Jeong: return typeof(JeongmonsterAI);
                case MonsterKind.Yang: return typeof(YangmonsterAI);
                case MonsterKind.Pig: return typeof(PigmonsterAI);
                case MonsterKind.Chichi: return typeof(ChichimonsterAI);
                default: return typeof(JwmonsterAI);
            }
        }

        // ================================================================ 틀에서 떼어내기

        private static bool IsGameType(Type t) => t.Assembly == typeof(EnemyParent).Assembly;

        /// <summary>바닐라 적의 AI/애니메이션/모습/공격 판정을 떼어낸다. 반환: 지운 컴포넌트 종류</summary>
        private static List<Type> StripTemplate(GameObject go)
        {
            var removedTypes = new List<Type>();

            // 1) 그 적만의 스크립트 (Enemy 로 시작하지만 공통 부품이 아닌 것: EnemyRobe, EnemyRobeAnim ...)
            foreach (MonoBehaviour mb in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                Type t = mb.GetType();
                if (!IsGameType(t) || !t.Name.StartsWith("Enemy") || GenericEnemyParts.Contains(t.Name)) continue;
                removedTypes.Add(t);
                Object.DestroyImmediate(mb);
            }

            // 2) 지운 스크립트를 가리키던 다른 스크립트도 (남으면 null 참조로 계속 오류)
            RemoveDependents(go, removedTypes);

            // 3) 공격 판정: 이 모드의 AI 가 직접 판정하므로 끈다
            foreach (HurtCollider hc in go.GetComponentsInChildren<HurtCollider>(true))
            {
                if (hc == null) continue;
                GameObject o = hc.gameObject;
                bool dedicated = o.GetComponent<Rigidbody>() == null && o.GetComponent<EnemyRigidbody>() == null &&
                                 o.GetComponent<PhysGrabObject>() == null && o.GetComponent<Enemy>() == null &&
                                 o.GetComponent<EnemyParent>() == null;
                if (dedicated) o.SetActive(false);
                else hc.enabled = false;
            }

            // 4) 모습: 렌더러, 파티클, 조명, 애니메이터 (트랜스폼은 남김: 다른 부품이 위치로 쓸 수 있음)
            foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>(true)) Object.DestroyImmediate(ps);
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true)) Object.DestroyImmediate(r);
            foreach (Light l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
            foreach (Animator a in go.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(a);
            foreach (AudioSource s in go.GetComponentsInChildren<AudioSource>(true))
            {
                s.playOnAwake = false;
                s.loop = false;
            }
            CleanObserved(go);
            return removedTypes;
        }

        /// <summary>포톤 동기화 목록에서 지운 컴포넌트를 뺌 (남아 있으면 동기화 때 오류)</summary>
        private static void CleanObserved(GameObject go)
        {
            foreach (Photon.Pun.PhotonView pv in go.GetComponentsInChildren<Photon.Pun.PhotonView>(true))
                pv.ObservedComponents?.RemoveAll(c => c == null);
        }

        /// <summary>지운 종류를 가리키는 게임 스크립트도 지움 (공통 부품/물리/포톤 제외)</summary>
        private static void RemoveDependents(GameObject go, List<Type> removedTypes)
        {
            for (int pass = 0; pass < 4; pass++)
            {
                bool any = false;
                foreach (MonoBehaviour mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;
                    Type t = mb.GetType();
                    if (!IsGameType(t) || GenericEnemyParts.Contains(t.Name) || t.Name.StartsWith("PhysGrab") || t.Name.StartsWith("Photon") ||
                        t.Name.StartsWith("Item") && !removedTypes.Contains(t) && (t.Name == "ItemAttributes" || t.Name == "ItemToggle" || t.Name == "ItemEquippable" || t.Name == "ItemBattery"))
                        continue;
                    if (!References(t, removedTypes)) continue;
                    removedTypes.Add(t);
                    Object.DestroyImmediate(mb);
                    any = true;
                }
                if (!any) break;
            }
        }

        private static bool References(Type t, List<Type> removed)
        {
            for (Type c = t; c != null && c != typeof(MonoBehaviour); c = c.BaseType)
            {
                foreach (FieldInfo f in c.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    Type ft = f.FieldType;
                    if (ft.IsArray) ft = ft.GetElementType();
                    else if (ft.IsGenericType) ft = ft.GetGenericArguments()[0];
                    if (ft != null && removed.Contains(ft)) return true;
                }
            }
            return false;
        }

        // ================================================================ 충돌체 크기 맞추기

        /// <summary>
        /// 물리 몸통의 충돌체들을 (폭, 높이, 깊이) 상자에 맞게 늘이고 줄인다. 바닥 높이는 그대로.
        /// 반환: 몸통 기준 바닥 높이 (모델의 발 위치)
        /// </summary>
        private static float FitColliders(Transform body, Vector3 size, string name)
        {
            var cols = body.GetComponentsInChildren<Collider>(true)
                .Where(c => c != null && !c.isTrigger && c.GetComponent<HurtCollider>() == null && c.gameObject.activeSelf).ToList();
            if (cols.Count == 0)
            {
                LogOnce("nocol" + name, name + ": template body has no colliders?");
                return -size.y * 0.5f;
            }
            Bounds u = default;
            bool first = true;
            foreach (Collider c in cols)
            {
                foreach (Vector3 p in Corners(c))
                {
                    Vector3 q = body.InverseTransformPoint(c.transform.TransformPoint(p));
                    if (first)
                    {
                        u = new Bounds(q, Vector3.zero);
                        first = false;
                    }
                    else u.Encapsulate(q);
                }
            }
            Vector3 lossy = body.lossyScale;
            Vector3 target = new Vector3(size.x / Mathf.Max(1e-3f, lossy.x), size.y / Mathf.Max(1e-3f, lossy.y), size.z / Mathf.Max(1e-3f, lossy.z));
            Vector3 s = new Vector3(target.x / Mathf.Max(0.05f, u.size.x), target.y / Mathf.Max(0.05f, u.size.y), target.z / Mathf.Max(0.05f, u.size.z));
            Vector3 fromBase = new Vector3(u.center.x, u.min.y, u.center.z);
            Vector3 toBase = new Vector3(0f, u.min.y, 0f);
            Vector3 Map(Vector3 p) => toBase + Vector3.Scale(p - fromBase, s);

            foreach (Collider c in cols)
            {
                if (c.transform == body)
                {
                    // 몸통 자체에 붙은 충돌체: 모양 값을 직접 바꿈
                    switch (c)
                    {
                        case BoxCollider b:
                            b.center = Map(b.center);
                            b.size = Vector3.Scale(b.size, s);
                            break;
                        case SphereCollider sp:
                            sp.center = Map(sp.center);
                            sp.radius *= Mathf.Min(s.x, s.z);
                            break;
                        case CapsuleCollider cap:
                            cap.center = Map(cap.center);
                            float along = cap.direction == 0 ? s.x : cap.direction == 1 ? s.y : s.z;
                            float across = cap.direction == 1 ? Mathf.Min(s.x, s.z) : cap.direction == 0 ? Mathf.Min(s.y, s.z) : Mathf.Min(s.x, s.y);
                            cap.radius *= across;
                            cap.height *= along;
                            break;
                        default:
                            LogOnce("col" + name + c.GetType().Name, $"{name}: cannot reshape {c.GetType().Name} on the body");
                            break;
                    }
                }
                else
                {
                    // 자식에 붙은 충돌체: 그 트랜스폼을 옮기고 늘림 (몸통 축과 나란하다고 보고)
                    Transform t = c.transform;
                    Vector3 local = body.InverseTransformPoint(t.position);
                    t.position = body.TransformPoint(Map(local));
                    Quaternion rel = Quaternion.Inverse(body.rotation) * t.rotation;
                    bool aligned = Quaternion.Angle(rel, Quaternion.identity) < 5f;
                    if (aligned) t.localScale = Vector3.Scale(t.localScale, s);
                    else t.localScale *= Mathf.Pow(s.x * s.y * s.z, 1f / 3f);   // 기울어진 충돌체는 고르게
                }
            }
            return u.min.y;
        }

        private static IEnumerable<Vector3> Corners(Collider c)
        {
            Vector3 center, ext;
            switch (c)
            {
                case BoxCollider b:
                    center = b.center;
                    ext = b.size * 0.5f;
                    break;
                case SphereCollider s:
                    center = s.center;
                    ext = Vector3.one * s.radius;
                    break;
                case CapsuleCollider cap:
                    center = cap.center;
                    ext = Vector3.one * cap.radius;
                    if (cap.direction == 0) ext.x = cap.height * 0.5f;
                    else if (cap.direction == 1) ext.y = cap.height * 0.5f;
                    else ext.z = cap.height * 0.5f;
                    break;
                case MeshCollider m when m.sharedMesh != null:
                    center = m.sharedMesh.bounds.center;
                    ext = m.sharedMesh.bounds.extents;
                    break;
                default:
                    center = Vector3.zero;
                    ext = Vector3.one * 0.25f;
                    break;
            }
            for (int i = 0; i < 8; i++)
                yield return center + new Vector3((i & 1) == 0 ? -ext.x : ext.x, (i & 2) == 0 ? -ext.y : ext.y, (i & 4) == 0 ? -ext.z : ext.z);
        }

        // ================================================================ 플레이어용 활 (Yangmonster 가 죽으면 떨굼)

        /// <summary>권총 아이템을 틀로 활 아이템을 만든다 (줍기/들기/인벤토리/사용 키는 게임 그대로, 쏘는 것만 화살)</summary>
        public static bool BowPending => Built && !_bowTried;

        public static void TryBuildBow()
        {
            if (_bowTried || _holder == null) return;
            IReadOnlyList<Item> items;
            try
            {
                items = Items.AllItems;
            }
            catch (Exception e)
            {
                LogOnce("items", "Item list not ready: " + e.Message);
                return;
            }
            if (items == null || items.Count == 0) return;
            _bowTried = true;
            try
            {
                Item gun = items.FirstOrDefault(i => i != null && (i.name.IndexOf("Handgun", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                                    (i.itemName ?? "").IndexOf("Handgun", StringComparison.OrdinalIgnoreCase) >= 0))
                           ?? items.FirstOrDefault(i => i != null && i.name.IndexOf("Gun", StringComparison.OrdinalIgnoreCase) >= 0);
                GameObject tpl = gun?.prefab?.Prefab;
                if (tpl == null || tpl.GetComponent<ItemToggle>() == null || tpl.GetComponent<PhysGrabObject>() == null)
                {
                    Plugin.Log.LogWarning("No handgun item found to build the bow on: dead Yangmonsters will not drop a bow.");
                    return;
                }
                GameObject go = Object.Instantiate(tpl, _holder.transform);
                go.name = "Item Jeongmonster Bow";
                var removed = new List<Type>();
                foreach (MonoBehaviour mb in go.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;
                    Type t = mb.GetType();
                    if (!t.Name.StartsWith("ItemGun")) continue;
                    removed.Add(t);
                    Object.DestroyImmediate(mb);
                }
                RemoveDependents(go, removed);
                CleanObserved(go);
                foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>(true)) Object.DestroyImmediate(ps);
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true)) Object.DestroyImmediate(r);
                foreach (Light l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
                foreach (Animator a in go.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(a);
                foreach (HurtCollider hc in go.GetComponentsInChildren<HurtCollider>(true)) hc.gameObject.SetActive(false);

                var bow = go.AddComponent<BowItem>();
                bow.BuildVisual();
                BowRef = NetworkPrefabs.RegisterNetworkPrefab("Items/" + go.name, go);
                Plugin.Log.LogInfo($"Built the player bow on top of \"{gun.name}\".");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Building the bow failed: " + e);
            }
        }
    }
}
