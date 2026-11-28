using LethalLib.Modules;
using UnityEngine;
using UnityEngine.AI;

namespace Jeongmonster
{
    /// <summary>
    /// 적 프리팹과 EnemyType 을 코드로 조립한다 (Unity 에디터/에셋번들 불필요).
    ///
    /// JeongmonsterEnemy (NetworkObject, NavMeshAgent, Animator, JeongmonsterAI, AudioSource=SFX)
    ///  ├ ModelRoot (크기 조절 / 죽을 때 넘어짐)
    ///  │  ├ Body (SkinnedMeshRenderer)
    ///  │  ├ Hips ─ Spine ─ Chest ─ Neck ─ Head ─ Jaw ... (뼈 20개, 기본 회전 0)
    ///  │  │                            └ Head ─ Eye, Voice(반복 괴성), VoiceFx(순간 비명)
    ///  │  │                Chest ─ Clavicle ─ UpperArm ─ LowerArm ─ Hand ─ (Hand.R) ItemHold
    ///  │  └ CarryPoint (안아 든 플레이어의 눈 위치)
    ///  ├ Collision (트리거 + EnemyAICollisionDetect, 레이어 Enemies)
    ///  ├ ScanNode
    ///  └ RadarDot
    /// </summary>
    internal static class JeongmonsterPrefab
    {
        public const string RadarDotName = "RadarDot";
        public const string VoiceFxName = "VoiceFx";
        /// <summary>내보낸 모델의 키 (모델 단위). 게임 안에서는 플레이어 키에 맞게 늘어난다.</summary>
        public const float ModelHeight = 1.35f;

        public static EnemyType Build()
        {
            JeongmonsterConfig cfg = Plugin.Cfg;
            const float scale = 1f; // 실제 크기는 JeongmonsterAI.Start 에서 플레이어 키에 맞춰 적용

            int enemiesLayer = Layer("Enemies", 19);
            int scanLayer = Layer("ScanNode", 22);
            int radarLayer = Layer("MapRadar", 14);

            // -------------------------------------------------- EnemyType
            var type = ScriptableObject.CreateInstance<EnemyType>();
            type.name = "JeongmonsterEnemyType";
            type.enemyName = cfg.MonsterName.Value;
            type.probabilityCurve = AnimationCurve.Constant(0f, 1f, 1f);
            type.numberSpawnedFalloff = AnimationCurve.Constant(0f, 10f, 1f);
            type.useNumberSpawnedFalloff = false;
            type.spawnInGroupsOf = 1;
            type.PowerLevel = cfg.PowerLevel.Value;
            type.MaxCount = Mathf.Max(1, cfg.MaxCount.Value);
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
            type.audioClips = new[] { JeongmonsterAssets.Scream };

            // -------------------------------------------------- root
            GameObject prefab = NetworkPrefabs.CreateNetworkPrefab("JeongmonsterEnemy");
            prefab.layer = enemiesLayer;
            type.enemyPrefab = prefab;

            NavMeshAgent agent = prefab.AddComponent<NavMeshAgent>();
            agent.speed = cfg.RoamSpeed.Value;
            agent.angularSpeed = 400f;
            agent.acceleration = 24f;
            agent.stoppingDistance = 0f;
            agent.autoBraking = true;
            agent.radius = 0.3f * scale;
            agent.height = ModelHeight * scale;
            agent.baseOffset = 0f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
            agent.areaMask = NavMesh.AllAreas;

            // 일부 게임 코드가 creatureAnimator 를 전제로 하므로 컨트롤러 없는 Animator 를 둔다 (애니메이션은 코드로 처리)
            Animator animator = prefab.AddComponent<Animator>();
            animator.applyRootMotion = false;

            AudioSource sfx = prefab.AddComponent<AudioSource>();
            Setup3DAudio(sfx, 1f, 30f);

            // -------------------------------------------------- model (skinned)
            var modelRoot = new GameObject("ModelRoot");
            modelRoot.layer = enemiesLayer;
            modelRoot.transform.SetParent(prefab.transform, false);
            modelRoot.transform.localScale = Vector3.one * scale;

            JeongmonsterModelData model = JeongmonsterAssets.Model;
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
            Transform handR = bones[model.BoneIndex("Hand.R")];

            var eye = new GameObject("Eye").transform;
            eye.SetParent(head, false);
            eye.localPosition = new Vector3(0f, 0.033f, 0.08f);

            var itemHold = new GameObject("ItemHold").transform;
            itemHold.SetParent(handR, false);
            itemHold.localPosition = new Vector3(-0.02f, -0.08f, 0.05f);

            // 안긴 플레이어의 눈(카메라)이 놓일 자리: 괴물 가슴 앞 왼쪽 아래 -> 괴물이 위에서 내려다보게 됨
            var carry = new GameObject("CarryPoint").transform;
            carry.SetParent(modelRoot.transform, false);
            carry.localPosition = JeongmonsterAI.CarryHeadStare;

            var voiceObj = new GameObject("Voice");
            voiceObj.transform.SetParent(head, false);
            voiceObj.transform.localPosition = new Vector3(0f, -0.03f, 0.08f);
            AudioSource voice = voiceObj.AddComponent<AudioSource>();       // 계속 반복되는 괴성
            Setup3DAudio(voice, 1f, cfg.ScreamDistance.Value);
            var fxObj = new GameObject(VoiceFxName);
            fxObj.transform.SetParent(head, false);
            fxObj.transform.localPosition = new Vector3(0f, -0.03f, 0.08f);
            AudioSource voiceFx = fxObj.AddComponent<AudioSource>();       // 순간 비명 (발견/얼굴 앞/맞음/죽음)
            Setup3DAudio(voiceFx, 1f, cfg.ScreamDistance.Value);

            // -------------------------------------------------- AI
            JeongmonsterAI ai = prefab.AddComponent<JeongmonsterAI>();
            ai.enemyType = type;
            ai.eye = eye;
            ai.creatureVoice = voice;
            ai.creatureSFX = sfx;
            ai.creatureAnimator = animator;
            ai.dieSFX = JeongmonsterAssets.Silence;
            ai.enemyHP = Mathf.Max(1, cfg.Health.Value);
            ai.AIIntervalTime = 0.2f;
            ai.enemyBehaviourStates = new[]
            {
                State("Roaming"), State("Staring"), State("Stalking"), State("Rushing"), State("EatingScrap"), State("Carrying"), State("Fed"),
                State("Newborn"), State("GivingBirth"), State("Hunting"), State("EatingMonster"),
            };

            // -------------------------------------------------- collision (플레이어 접촉 / 삽 타격 판정)
            var col = new GameObject("Collision");
            col.layer = enemiesLayer;
            col.tag = "Enemy";
            col.transform.SetParent(prefab.transform, false);
            var box = col.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = new Vector3(0f, 0.68f, 0.05f) * scale;
            box.size = new Vector3(0.62f, 1.36f, 0.62f) * scale;
            var rb = col.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var detect = col.AddComponent<EnemyAICollisionDetect>();
            detect.mainScript = ai;
            detect.canCollideWithEnemies = false;

            // -------------------------------------------------- scan node
            var scan = new GameObject("ScanNode");
            scan.layer = scanLayer;
            scan.transform.SetParent(prefab.transform, false);
            scan.transform.localPosition = new Vector3(0f, 0.95f, 0f) * scale;
            var scanBox = scan.AddComponent<BoxCollider>();
            scanBox.isTrigger = true;
            scanBox.size = Vector3.one * 0.6f;
            var node = scan.AddComponent<ScanNodeProperties>();
            node.headerText = cfg.MonsterName.Value;
            node.subText = "Hide your scrap... or don't";
            node.maxRange = 14;
            node.minRange = 1;
            node.requiresLineOfSight = true;
            node.nodeType = 1;
            node.creatureScanID = -1;
            node.scrapValue = 0;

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

            return type;
        }

        private static int Layer(string name, int fallback)
        {
            int l = LayerMask.NameToLayer(name);
            return l >= 0 ? l : fallback;
        }

        private static EnemyBehaviourState State(string name) => new EnemyBehaviourState
        {
            name = name,
            parameterString = "jeongmonster" + name,
            IsAnimTrigger = false,
            boolValue = false,
            playOneShotVoice = false,
            playOneShotSFX = false,
        };

        private static void Setup3DAudio(AudioSource src, float volume, float maxDistance)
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
    }
}
