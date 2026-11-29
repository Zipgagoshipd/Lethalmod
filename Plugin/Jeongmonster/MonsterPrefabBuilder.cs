using LethalLib.Modules;
using UnityEngine;
using UnityEngine.AI;

namespace Jeongmonster
{
    /// <summary>
    /// 사람 모양 괴물(Jeongmonster, Yangmonster, Pigmonster) 공통 프리팹 조립 (Unity 에디터/에셋번들 불필요).
    ///
    /// [Prefab] (NetworkObject, NavMeshAgent, Animator, AI, AudioSource=SFX)
    ///  ├ ModelRoot (크기 조절 / 죽을 때 넘어짐)
    ///  │  ├ Body (SkinnedMeshRenderer)
    ///  │  └ Hips ─ Spine ─ Chest ─ Neck ─ Head ─ Jaw ... (뼈 20개, 기본 회전 0)
    ///  │                                └ Head ─ Eye, Voice(반복 소리), VoiceFx(순간 비명)
    ///  ├ Collision (트리거 + EnemyAICollisionDetect, 레이어 Enemies)
    ///  ├ ScanNode
    ///  └ RadarDot
    /// </summary>
    internal static class MonsterPrefabBuilder
    {
        public const string RadarDotName = "RadarDot";
        public const string VoiceFxName = "VoiceFx";
        /// <summary>내보낸 모델의 키 (모델 단위). 게임 안에서는 플레이어 키에 맞게 늘어난다.</summary>
        public const float ModelHeight = 1.35f;

        internal class Parts
        {
            public GameObject Root;
            public Transform ModelRoot;
            public Transform[] Bones;
            public Transform Eye;
            public AudioSource Sfx, Voice, VoiceFx;
            public Animator Animator;
            public BoxCollider Collision;
            public EnemyAICollisionDetect Detect;
            public ScanNodeProperties Scan;

            public Transform Bone(JeongmonsterModelData model, string name) => Bones[model.BoneIndex(name)];
        }

        public static int Layer(string name, int fallback)
        {
            int l = LayerMask.NameToLayer(name);
            return l >= 0 ? l : fallback;
        }

        public static EnemyType NewEnemyType(string assetName, string enemyName, float powerLevel, AudioClip[] clips)
        {
            var type = ScriptableObject.CreateInstance<EnemyType>();
            type.name = assetName;
            type.enemyName = enemyName;
            type.probabilityCurve = AnimationCurve.Constant(0f, 1f, 1f);
            type.numberSpawnedFalloff = AnimationCurve.Constant(0f, 10f, 1f);
            type.useNumberSpawnedFalloff = false;
            type.spawnInGroupsOf = 1;
            type.PowerLevel = powerLevel;
            type.MaxCount = 1; // 자연 스폰은 없음 (게임 스폰 목록에 안 넣음)
            type.isOutsideEnemy = false;
            type.isDaytimeEnemy = false;
            type.increasedChanceInterior = -1;
            type.normalizedTimeInDayToLeave = 1f;
            type.stunTimeMultiplier = 1f;
            type.doorSpeedMultiplier = 1f;
            type.stunGameDifficultyMultiplier = 0f;
            type.canBeStunned = true;
            type.canDie = true;
            type.canBeDestroyed = true;
            type.destroyOnDeath = false;
            type.canSeeThroughFog = false;
            type.pushPlayerForce = 0f;
            type.pushPlayerDistance = 0f;
            type.SizeLimit = NavSizeLimit.NoLimit;
            type.EnemySize = EnemySize.Medium;
            type.WaterType = EnemyWaterType.LandOnly;
            type.timeToPlayAudio = 0.5f;
            type.loudnessMultiplier = 1f;
            type.hitEnemyVoiceSFX = JeongmonsterAssets.Silence;
            type.stunSFX = JeongmonsterAssets.Silence;
            type.deathSFX = JeongmonsterAssets.Silence;
            type.miscAnimations = new MiscAnimation[0];
            type.audioClips = clips;
            return type;
        }

        public static Parts Build(string prefabName, EnemyType type, JeongmonsterModelData model, float agentSpeed,
                                  float voiceDistance, string scanHeader, string scanSub)
        {
            int enemiesLayer = Layer("Enemies", 19);
            int scanLayer = Layer("ScanNode", 22);
            int radarLayer = Layer("MapRadar", 14);
            var parts = new Parts();

            // -------------------------------------------------- root
            GameObject prefab = NetworkPrefabs.CreateNetworkPrefab(prefabName);
            prefab.layer = enemiesLayer;
            type.enemyPrefab = prefab;
            parts.Root = prefab;

            NavMeshAgent agent = prefab.AddComponent<NavMeshAgent>();
            agent.speed = agentSpeed;
            agent.angularSpeed = 400f;
            agent.acceleration = 24f;
            agent.stoppingDistance = 0f;
            agent.autoBraking = true;
            agent.radius = 0.3f;
            agent.height = ModelHeight;
            agent.baseOffset = 0f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
            agent.areaMask = NavMesh.AllAreas;

            // 일부 게임 코드가 creatureAnimator 를 전제로 하므로 컨트롤러 없는 Animator 를 둔다 (애니메이션은 코드로 처리)
            parts.Animator = prefab.AddComponent<Animator>();
            parts.Animator.applyRootMotion = false;

            parts.Sfx = prefab.AddComponent<AudioSource>();
            Setup3DAudio(parts.Sfx, 1f, 30f);

            // -------------------------------------------------- model (skinned)
            var modelRoot = new GameObject("ModelRoot");
            modelRoot.layer = enemiesLayer;
            modelRoot.transform.SetParent(prefab.transform, false);
            parts.ModelRoot = modelRoot.transform;

            var bones = new Transform[model.BoneNames.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                var b = new GameObject(model.BoneNames[i]);
                b.layer = enemiesLayer;
                int p = model.BoneParents[i];
                b.transform.SetParent(p < 0 ? modelRoot.transform : bones[p], false);
                b.transform.localPosition = model.BonePositions[i] - (p < 0 ? Vector3.zero : model.BonePositions[p]);
                bones[i] = b.transform;
            }
            parts.Bones = bones;

            var bodyObj = new GameObject("Body");
            bodyObj.layer = enemiesLayer;
            bodyObj.transform.SetParent(modelRoot.transform, false);
            var smr = bodyObj.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = model.Mesh;
            smr.bones = bones;
            smr.rootBone = bones[model.BoneIndex("Hips")];
            smr.quality = SkinQuality.Bone4;
            smr.updateWhenOffscreen = false;
            smr.localBounds = new Bounds(Vector3.zero, new Vector3(3f, 3f, 3f));
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

            Transform head = bones[model.BoneIndex("Head")];
            var eye = new GameObject("Eye").transform;
            eye.SetParent(head, false);
            eye.localPosition = new Vector3(0f, 0.033f, 0.08f);
            parts.Eye = eye;

            var voiceObj = new GameObject("Voice");
            voiceObj.transform.SetParent(head, false);
            voiceObj.transform.localPosition = new Vector3(0f, -0.03f, 0.08f);
            parts.Voice = voiceObj.AddComponent<AudioSource>();       // 계속 반복되는 소리 / 대사
            Setup3DAudio(parts.Voice, 1f, voiceDistance);
            var fxObj = new GameObject(VoiceFxName);
            fxObj.transform.SetParent(head, false);
            fxObj.transform.localPosition = new Vector3(0f, -0.03f, 0.08f);
            parts.VoiceFx = fxObj.AddComponent<AudioSource>();       // 순간 비명
            Setup3DAudio(parts.VoiceFx, 1f, voiceDistance);

            // -------------------------------------------------- collision (플레이어 접촉 / 삽 타격 / 화살 판정)
            var col = new GameObject("Collision");
            col.layer = enemiesLayer;
            col.tag = "Enemy";
            col.transform.SetParent(prefab.transform, false);
            var box = col.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = new Vector3(0f, 0.68f, 0.05f);
            box.size = new Vector3(0.62f, 1.36f, 0.62f);
            var rb = col.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            parts.Collision = box;
            parts.Detect = col.AddComponent<EnemyAICollisionDetect>();
            parts.Detect.canCollideWithEnemies = false;

            // -------------------------------------------------- scan node
            var scan = new GameObject("ScanNode");
            scan.layer = scanLayer;
            scan.transform.SetParent(prefab.transform, false);
            scan.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            var scanBox = scan.AddComponent<BoxCollider>();
            scanBox.isTrigger = true;
            scanBox.size = Vector3.one * 0.6f;
            var node = scan.AddComponent<ScanNodeProperties>();
            node.headerText = scanHeader;
            node.subText = scanSub;
            node.maxRange = 14;
            node.minRange = 1;
            node.requiresLineOfSight = true;
            node.nodeType = 1;
            node.creatureScanID = -1;
            node.scrapValue = 0;
            parts.Scan = node;

            // -------------------------------------------------- radar dot
            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(dot.GetComponent<Collider>());
            dot.name = RadarDotName;
            dot.layer = radarLayer;
            dot.transform.SetParent(prefab.transform, false);
            dot.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            dot.transform.localScale = Vector3.one * 1.6f;
            var dotRenderer = dot.GetComponent<MeshRenderer>();
            dotRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dotRenderer.receiveShadows = false;

            return parts;
        }

        /// <summary>AI 컴포넌트에 프리팹 부품을 연결한다.</summary>
        public static void Wire(EnemyAI ai, Parts parts, EnemyType type, int hp, EnemyBehaviourState[] states)
        {
            ai.enemyType = type;
            ai.eye = parts.Eye;
            ai.creatureVoice = parts.Voice;
            ai.creatureSFX = parts.Sfx;
            ai.creatureAnimator = parts.Animator;
            ai.dieSFX = JeongmonsterAssets.Silence;
            ai.enemyHP = Mathf.Max(1, hp);
            ai.AIIntervalTime = 0.2f;
            ai.enemyBehaviourStates = states;
            parts.Detect.mainScript = ai;
        }

        public static EnemyBehaviourState State(string prefix, string name) => new EnemyBehaviourState
        {
            name = name,
            parameterString = prefix + name,
            IsAnimTrigger = false,
            boolValue = false,
            playOneShotVoice = false,
            playOneShotSFX = false,
        };

        public static void Setup3DAudio(AudioSource src, float volume, float maxDistance)
        {
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 1f;
            src.dopplerLevel = 0f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 3f;
            src.maxDistance = Mathf.Max(5f, maxDistance);
            src.volume = Mathf.Clamp01(volume);
        }

        /// <summary>
        /// 크기 배율에 맞춰 모델, 길찾기 크기, 충돌 상자, 스캔/레이더 위치를 맞춘다 (모든 사람형 괴물 공통).
        /// </summary>
        /// <param name="width">충돌 상자 폭/깊이 (모델 단위, 뚱뚱한 Pigmonster 는 더 넓게)</param>
        /// <param name="navRadius">길찾기 반지름 (모델 단위)</param>
        public static void ApplySize(Transform root, Transform modelRoot, float s, float width = 0.55f, float navRadius = 0.3f)
        {
            modelRoot.localScale = Vector3.one * s;
            var nav = root.GetComponent<NavMeshAgent>();
            if (nav != null)
            {
                nav.radius = Mathf.Clamp(navRadius * s, 0.3f, navRadius * 1.85f);
                nav.height = ModelHeight * s;
            }
            Transform col = root.Find("Collision");
            BoxCollider box = col != null ? col.GetComponent<BoxCollider>() : null;
            if (box != null)
            {
                box.center = new Vector3(0f, 0.68f, 0.05f) * s;
                box.size = new Vector3(width, 1.36f, width) * s;
            }
            Transform scan = root.Find("ScanNode");
            if (scan != null) scan.localPosition = new Vector3(0f, 0.95f, 0f) * s;
            Transform dot = root.Find(RadarDotName);
            if (dot != null) dot.localPosition = new Vector3(0f, 0.6f * s, 0f);
        }
    }
}
