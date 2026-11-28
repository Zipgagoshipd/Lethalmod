using System;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace Jeongmonster
{
    /// <summary>
    /// Jeongmonster 괴물 AI.
    ///
    /// 행동 규칙
    ///  - 폐품(scrap)을 든 플레이어: 미친 듯이 "뛰어와서" 20 피해 + 밀쳐내고, 들고 있던 폐품을 빼앗아
    ///    그 플레이어 앞에서 우적우적 먹어치운다. (먹은 뒤 잠깐은 배불러서 플레이어를 무시)
    ///  - 폐품이 없는 플레이어: 천천히 "걸어와서" 공주님 안기로 안아 올리고, 위에서 내려다보며 노려보다가
    ///    얼굴 앞에서 비명을 지르고 잡아먹는다 (즉사, 시체 없음). 안긴 플레이어의 시선은 괴물 얼굴에 고정.
    ///    안겨 있는 동안 다른 플레이어가 괴물을 기절시키거나 죽이면 풀려난다.
    ///  - 다른 괴물: 플레이어가 안 보이면 시설 안의 다른 괴물을 사냥해서 잡아먹고, 똥 싸는 자세로 새끼를 낳는다.
    ///    새끼는 작게 태어나 3초 동안 기본 크기까지 자란 뒤 일반 Jeongmonster 처럼 행동한다. (JeongmonsterAI.Monsters.cs)
    ///
    /// AI 판단은 호스트(오너)가 하고, 상태 번호(currentBehaviourStateIndex)는 바닐라 RPC 로,
    /// 안기/폐품 먹기 같은 이벤트는 JeongmonsterNet(Named Message)으로 모두에게 동기화한다.
    /// 플레이어에게 닿았는지는 그 플레이어 본인의 클라이언트가 판단한다 (바닐라 적과 같은 방식).
    /// </summary>
    public partial class JeongmonsterAI : EnemyAI
    {
        internal const int Roaming = 0, Staring = 1, Stalking = 2, Rushing = 3, EatingScrap = 4, Carrying = 5, Fed = 6;

        // 안아서 잡아먹는 연출 타이밍 (초)
        internal const float CarryGrab = 0.45f, CarryGiggle = 1.1f, CarryScream = 3.0f, CarryBite1 = 4.35f,
                             CarryBiteGap = 0.45f, CarryKill = 5.7f, CarryEnd = 7.2f;

        // 안긴 플레이어의 눈 위치 (모델 기준). 노려볼 때 / 물어뜯을 때
        internal static readonly Vector3 CarryHeadStare = new Vector3(-0.30f, 0.98f, 0.34f);
        internal static readonly Vector3 CarryHeadBite = new Vector3(-0.13f, 1.07f, 0.27f);

        private JeongmonsterConfig Cfg => Plugin.Cfg;

        // ---------------------------------------------------------------- AI (오너 전용)
        private AISearchRoutine _roam;
        private float _stateTime;
        private float _lostSight;
        private float _satisfiedUntil;
        private float _serverEatEnd;
        private float _serverCarryStart;
        private PlayerControllerB _carryTargetServer;
        private GrabbableObject _serverEatItem;

        // ---------------------------------------------------------------- 로컬 (모든 클라이언트)
        private int _lastState = -1;
        private float _nextContact;
        private float _nextAmbientVoice;
        private float _nextRushScream;
        private float _voiceBusyUntil;
        private AudioSource _fxVoice;
        private bool _voiceLoop;

        // 안기
        internal PlayerControllerB carriedPlayer;
        private bool _carryActive;
        private float _carryStart;
        private bool _carryKilled, _carryScreamed, _carryGiggled;
        private int _carryBites;
        private float _victimEye = 2f;
        private Vector3 _victimStartPos;
        private Quaternion _victimStartRot;
        private Quaternion _camStartRot;
        private bool _camHooked;

        // 폐품 먹기
        private GrabbableObject _eatItem;
        private PlayerControllerB _eatVictim;
        private float _eatStart;
        private Vector3 _eatItemScale;
        private float _nextCrunch;

        private ScanNodeProperties _scanNode;

        // ================================================================ 생명주기

        public override void Start()
        {
            FindRig();
            _fullScale = ComputeScale();
            ApplySize(_fullScale);
            All.Add(this);
            JeongmonsterAssets.ApplyMaterials(gameObject);
            JeongmonsterAssets.SetupAudio(this);
            _scanNode = GetComponentInChildren<ScanNodeProperties>();
            if (_scanNode != null && Plugin.InfoNode != null) _scanNode.creatureScanID = Plugin.InfoNode.creatureFileID;
            _roam = new AISearchRoutine();

            base.Start();
            if (IsServer) JeongmonsterSpawner.SpawnedThisRound++;

            currentBehaviourState = enemyBehaviourStates[currentBehaviourStateIndex];
            _lastState = currentBehaviourStateIndex;
            if (currentBehaviourStateIndex == Newborn)
            {
                if (_growStart < 0f) _growStart = Time.time;
                ApplySize(_fullScale * 0.12f);
            }
            _nextAmbientVoice = Time.time + Random.Range(6f, 15f);
            Transform fx = FindDeep(transform, JeongmonsterPrefab.VoiceFxName);
            _fxVoice = fx != null ? fx.GetComponent<AudioSource>() : null;
            if (Cfg.ContinuousVoice.Value) StartVoiceLoop();
            if (IsOwner && currentBehaviourStateIndex != Newborn) StartSearch(transform.position, _roam);
        }

        // ================================================================ 크기 (플레이어와 같은 키)

        /// <summary>플레이어 눈높이를 못 잴 때 쓰는 값 (게임 단위)</summary>
        private const float DefaultPlayerEyeHeight = 2.05f;
        private static float _playerEyeHeight = -1f;

        /// <summary>서 있는 플레이어의 눈(카메라) 높이를 잰다. 한 번 재면 기억.</summary>
        private static float PlayerEyeHeight()
        {
            if (_playerEyeHeight > 0f) return _playerEyeHeight;
            StartOfRound sor = StartOfRound.Instance;
            if (sor != null && sor.allPlayerScripts != null)
            {
                foreach (PlayerControllerB p in sor.allPlayerScripts)
                {
                    if (p == null || !p.isPlayerControlled || p.isPlayerDead || p.isCrouching ||
                        p.inSpecialInteractAnimation || p.gameplayCamera == null) continue;
                    float h = Vector3.Dot(p.gameplayCamera.transform.position - p.transform.position, p.transform.up);
                    if (h > 1f && h < 4f)
                    {
                        _playerEyeHeight = h;
                        Plugin.Log.LogInfo($"Player eye height: {h:F2}");
                        return h;
                    }
                }
            }
            return DefaultPlayerEyeHeight;
        }

        /// <summary>괴물 눈높이가 플레이어 눈높이 x SizeRelativeToPlayer 가 되는 배율</summary>
        private float ComputeScale()
        {
            float modelEye = _modelRoot.InverseTransformPoint(eye.position).y; // 모델 단위 (약 1.235)
            if (modelEye < 0.1f) modelEye = 1.235f;
            float size = Mathf.Max(0.2f, Cfg.SizeRelativeToPlayer.Value);
            return Mathf.Clamp(PlayerEyeHeight() / modelEye * size, 0.3f, 6f);
        }

        /// <summary>모델, 길찾기 크기, 충돌 상자, 스캔 위치를 배율에 맞춘다.</summary>
        private void ApplySize(float s)
        {
            _modelRoot.localScale = Vector3.one * s;
            var nav = GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (nav != null)
            {
                nav.radius = Mathf.Clamp(0.3f * s, 0.3f, 0.55f);
                nav.height = JeongmonsterPrefab.ModelHeight * s;
            }
            Transform col = transform.Find("Collision");
            BoxCollider box = col != null ? col.GetComponent<BoxCollider>() : null;
            if (box != null)
            {
                box.center = new Vector3(0f, 0.68f, 0.05f) * s;
                box.size = new Vector3(0.55f, 1.36f, 0.55f) * s;
            }
            Transform scan = transform.Find("ScanNode");
            if (scan != null) scan.localPosition = new Vector3(0f, 0.95f, 0f) * s;
            Transform dot = transform.Find(JeongmonsterPrefab.RadarDotName);
            if (dot != null) dot.localPosition = new Vector3(0f, 0.6f * s, 0f);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            JeongmonsterNet.EnsureRegistered();
        }

        public override void OnDestroy()
        {
            try
            {
                ReleaseCarriedPlayer(true);
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug("Release on destroy: " + e.Message);
            }
            UnhookCamera();
            All.Remove(this);
            if (IsServer) ReleasePrey();
            base.OnDestroy();
        }

        // ================================================================ 오너 AI

        internal bool HasScrap(PlayerControllerB p)
        {
            if (p == null || p.currentlyHeldObjectServer == null) return false;
            GrabbableObject item = p.currentlyHeldObjectServer;
            return Cfg.AnyItemCounts.Value || (item.itemProperties != null && item.itemProperties.isScrap);
        }

        private bool ValidTarget(PlayerControllerB p) =>
            p != null && !p.isPlayerDead && p.isPlayerControlled && p.inAnimationWithEnemy == null && PlayerIsTargetable(p);

        private void StopMoving()
        {
            movingTowardsTargetPlayer = false;
            moveTowardsDestination = false;
            agent.speed = 0f;
            if (agent.enabled && agent.isOnNavMesh) agent.ResetPath();
        }

        private void GoState(int state)
        {
            _stateTime = 0f;
            _lostSight = 0f;
            if (state != currentBehaviourStateIndex) SwitchToBehaviourState(state);
        }

        /// <summary>배회로 돌아감. fed=true 면 배가 불러서 SatisfiedTime 동안 플레이어를 무시하며 돌아다님.</summary>
        private void BackToRoaming(bool fed = false)
        {
            targetPlayer = null;
            movingTowardsTargetPlayer = false;
            moveTowardsDestination = true;
            if (fed) _satisfiedUntil = Time.time + Cfg.SatisfiedTime.Value;
            GoState(fed && Cfg.SatisfiedTime.Value > 0f ? Fed : Roaming);
            if (_roam != null && !_roam.inProgress) StartSearch(transform.position, _roam);
        }

        public override void DoAIInterval()
        {
            base.DoAIInterval();
            if (isEnemyDead || StartOfRound.Instance.allPlayersDead) return;
            if (stunNormalizedTimer > 0f)
            {
                agent.speed = 0f;
                return;
            }

            _stateTime += AIIntervalTime;
            switch (currentBehaviourStateIndex)
            {
                case Roaming:
                {
                    agent.speed = Cfg.RoamSpeed.Value;
                    if (_roam != null && !_roam.inProgress) StartSearch(transform.position, _roam);
                    PlayerControllerB seen = CheckLineOfSightForClosestPlayer(70f, Cfg.SightRange.Value, 3);
                    if (ValidTarget(seen))
                    {
                        StopSearch(_roam);
                        targetPlayer = seen;
                        StopMoving();
                        GoState(Staring);
                    }
                    else
                    {
                        TryStartHunting(); // 플레이어가 없으면 다른 괴물 사냥
                    }
                    break;
                }
                case Hunting:
                    UpdateHunting();
                    break;
                case Fed:
                {
                    agent.speed = Cfg.RoamSpeed.Value;
                    if (_roam != null && !_roam.inProgress) StartSearch(transform.position, _roam);
                    if (Time.time >= _satisfiedUntil) GoState(Roaming);
                    break;
                }
                case Staring:
                {
                    StopMoving();
                    if (!ValidTarget(targetPlayer)) { BackToRoaming(); break; }
                    if (_stateTime >= Cfg.StareTime.Value) ChaseTarget(targetPlayer);
                    break;
                }
                case Stalking:
                case Rushing:
                {
                    if (!ValidTarget(targetPlayer))
                    {
                        PlayerControllerB other = CheckLineOfSightForClosestPlayer(70f, Cfg.SightRange.Value, 3);
                        if (ValidTarget(other)) ChaseTarget(other);
                        else BackToRoaming();
                        break;
                    }
                    bool sees = CheckLineOfSightForPosition(targetPlayer.gameplayCamera.transform.position, 140f, Cfg.SightRange.Value + 10, 4f);
                    _lostSight = sees ? 0f : _lostSight + AIIntervalTime;
                    if (_lostSight > Cfg.LoseInterestTime.Value) { BackToRoaming(); break; }
                    ChaseTarget(targetPlayer); // 폐품을 들었는지에 따라 걷기 <-> 뛰기 전환
                    break;
                }
                case EatingScrap:
                case Carrying:
                case EatingMonster:
                case GivingBirth:
                case Newborn:
                    StopMoving();
                    break;
            }
        }

        private void ChaseTarget(PlayerControllerB p)
        {
            bool scrap = HasScrap(p);
            int want = scrap ? Rushing : Stalking;
            moveTowardsDestination = true;
            SetMovingTowardsTargetPlayer(p);
            agent.speed = scrap ? Cfg.RunSpeed.Value : Cfg.WalkSpeed.Value;
            if (currentBehaviourStateIndex != want) GoState(want);
        }

        // ================================================================ 프레임마다

        public override void Update()
        {
            base.Update();
            float now = Time.time;

            if (currentBehaviourStateIndex != _lastState)
            {
                int old = _lastState;
                _lastState = currentBehaviourStateIndex;
                OnStateChanged(old, _lastState);
            }

            if (IsOwner && !isEnemyDead)
            {
                // 가만히 있는 상태에서는 대상 쪽으로 몸을 돌림
                PlayerControllerB face = null;
                if (currentBehaviourStateIndex == Staring) face = targetPlayer;
                else if (currentBehaviourStateIndex == EatingScrap) face = _eatVictim;
                if (face != null && stunNormalizedTimer <= 0f)
                {
                    Vector3 d = face.transform.position - transform.position;
                    d.y = 0f;
                    if (d.sqrMagnitude > 0.01f)
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 360f * Time.deltaTime);
                }
                ServerUpdateBusyStates(now);
                ServerUpdateMonsterStates(now);
            }

            UpdateCarryLocal(now);
            UpdateEatLocal(now);
            UpdateEatMonsterLocal(now);
            UpdateBirthLocal(now);
            UpdateAmbientVoice(now);
            UpdateVoiceLoop();
        }

        // ================================================================ 괴성 반복

        /// <summary>괴성을 끝나면 바로 다시 나오게 계속 반복 재생 (시작 지점은 개체마다 다르게)</summary>
        private void StartVoiceLoop()
        {
            AudioClip clip = JeongmonsterAssets.Scream;
            if (creatureVoice == null || clip == null) return;
            creatureVoice.clip = clip;
            creatureVoice.loop = true;
            creatureVoice.pitch = 1f;
            creatureVoice.volume = 1f;
            creatureVoice.Play();
            creatureVoice.time = Random.Range(0f, clip.length * 0.9f);
            _voiceLoop = true;
        }

        private void StopVoiceLoop()
        {
            if (!_voiceLoop || creatureVoice == null) return;
            _voiceLoop = false;
            creatureVoice.loop = false;
            creatureVoice.Stop();
        }

        private void UpdateVoiceLoop()
        {
            if (!_voiceLoop || creatureVoice == null) return;
            if (!creatureVoice.isPlaying) creatureVoice.Play(); // 혹시 다른 코드가 멈췄으면 다시
            // 순간 비명이 나오는 동안은 반복 소리를 살짝 줄여서 비명이 잘 들리게
            float target = Time.time < _voiceBusyUntil ? 0.3f : 1f;
            creatureVoice.volume = Mathf.MoveTowards(creatureVoice.volume, target, 3f * Time.deltaTime);
            if (stunNormalizedTimer > 0f) creatureVoice.pitch = 0.8f;
            else if (currentBehaviourStateIndex == Newborn) creatureVoice.pitch = Mathf.Lerp(1.9f, 1f, GrowK); // 새끼 목소리 -> 점점 굵어짐
            else creatureVoice.pitch = 1f;
        }

        public void LateUpdate()
        {
            UpdateGrowth();
            Animate(Time.deltaTime);
            PosePrey();
            if (carriedPlayer != null && !carriedPlayer.isPlayerDead)
            {
                PoseCarriedPlayer();
                if (IsLocal(carriedPlayer)) LockCamera(carriedPlayer.gameplayCamera);
            }
        }

        private void OnStateChanged(int oldState, int newState)
        {
            if (oldState == Carrying) ReleaseCarriedPlayer(false);
            if (oldState == EatingScrap) EndEatLocal(false);
            if (oldState == EatingMonster) EndEatMonsterLocal(false);
            if (isEnemyDead) return;
            switch (newState)
            {
                case Newborn:
                    _growStart = Time.time;
                    break;
                case GivingBirth:
                    _birthStart = Time.time;
                    _birthPopped = false;
                    PlayVoice(JeongmonsterAssets.RandomVoice(), 0.8f, 0.7f, true); // 끙...
                    break;
                case Hunting:
                case Rushing:
                    // 걷기<->뛰기를 빠르게 오가도 비명이 겹치지 않게
                    PlayVoice(JeongmonsterAssets.RandomVoice(), 1f, Random.Range(0.95f, 1.08f), Time.time >= _voiceBusyUntil - 0.4f);
                    _nextRushScream = Time.time + Random.Range(2.5f, 4.5f);
                    break;
                case Stalking:
                    if (!_voiceLoop) PlayVoice(JeongmonsterAssets.RandomVoice(), 0.45f, 0.82f, false);
                    break;
                case Staring:
                    _flinch = 0f;
                    break;
            }
        }

        private void UpdateAmbientVoice(float now)
        {
            if (isEnemyDead || stunNormalizedTimer > 0f || _voiceLoop) return; // 반복 재생 중이면 따로 안 냄
            int s = currentBehaviourStateIndex;
            if (s == Rushing && now >= _nextRushScream)
            {
                PlayVoice(JeongmonsterAssets.RandomVoice(), 1f, Random.Range(0.95f, 1.1f), false);
                _nextRushScream = now + Random.Range(2.5f, 5f);
            }
            else if ((s == Roaming || s == Stalking || s == Fed) && now >= _nextAmbientVoice)
            {
                // 멀리서 들리는 낮은 웃음/중얼거림
                PlayVoice(JeongmonsterAssets.RandomVoice(), s == Roaming ? 0.3f : 0.5f, Random.Range(0.78f, 0.92f), false);
                _nextAmbientVoice = now + Random.Range(10f, 22f);
            }
        }

        /// <summary>순간 비명 (반복 괴성과 별개의 소리 채널)</summary>
        internal void PlayVoice(AudioClip clip, float volume, float pitch, bool interrupt)
        {
            AudioSource src = _fxVoice != null ? _fxVoice : creatureVoice;
            if (clip == null || src == null) return;
            if (!interrupt && Time.time < _voiceBusyUntil) return;
            if (interrupt && src != creatureVoice) src.Stop();
            src.pitch = pitch;
            src.PlayOneShot(clip, volume);
            WalkieTalkie.TransmitOneShotAudio(src, clip, volume);
            _voiceBusyUntil = Time.time + clip.length / Mathf.Max(0.1f, pitch);
        }

        private void PlaySfx(AudioClip clip, float volume = 1f, float pitch = 0f)
        {
            if (clip == null || creatureSFX == null) return;
            creatureSFX.pitch = pitch > 0f ? pitch : Random.Range(0.9f, 1.1f);
            creatureSFX.PlayOneShot(clip, volume);
            WalkieTalkie.TransmitOneShotAudio(creatureSFX, clip, volume);
        }

        // ================================================================ 플레이어와 닿음 (피해자 본인의 클라이언트에서 실행)

        public override void OnCollideWithPlayer(Collider other)
        {
            base.OnCollideWithPlayer(other);
            if (isEnemyDead || stunNormalizedTimer > 0f || Time.time < _nextContact) return;
            int s = currentBehaviourStateIndex;
            if (IsBusy(s) || s == Fed || _carryActive) return;
            PlayerControllerB player = MeetsStandardPlayerCollisionConditions(other);
            if (player == null || player.inAnimationWithEnemy != null) return;
            _nextContact = Time.time + 0.75f;

            if (HasScrap(player))
                StealScrapFrom(player);
            else
                JeongmonsterNet.SendToServer(JeongmonsterNet.Op.RequestCarry, this, PlayerIndex(player));
        }

        internal static int PlayerIndex(PlayerControllerB p) =>
            StartOfRound.Instance != null ? Array.IndexOf(StartOfRound.Instance.allPlayerScripts, p) : -1;

        internal static bool IsLocal(PlayerControllerB p) =>
            p != null && GameNetworkManager.Instance != null && p == GameNetworkManager.Instance.localPlayerController;

        // ================================================================ 피격 / 사망 / 기절

        public override void HitEnemy(int force = 1, PlayerControllerB playerWhoHit = null, bool playHitSFX = false, int hitID = -1)
        {
            base.HitEnemy(force, playerWhoHit, playHitSFX, hitID);
            if (isEnemyDead) return;
            enemyHP -= force;
            _flinch = 0.35f;
            PlayVoice(JeongmonsterAssets.RandomVoice(), 0.9f, Random.Range(1.15f, 1.3f), true);
            if (!IsOwner) return;
            if (enemyHP <= 0)
            {
                KillEnemyOnOwnerClient();
                return;
            }
            // 맞으면 때린 사람을 쫓아간다 (안고 있거나 먹는 중이면 무시)
            int s = currentBehaviourStateIndex;
            if (playerWhoHit != null && !IsBusy(s) && !_carryActive && ValidTarget(playerWhoHit))
            {
                ReleasePrey();
                StopSearch(_roam);
                _satisfiedUntil = 0f;
                ChaseTarget(playerWhoHit);
            }
        }

        public override void KillEnemy(bool destroy = false)
        {
            ReleaseCarriedPlayer(true);
            EndEatLocal(true);
            EndEatMonsterLocal(true);
            if (IsServer) ReleasePrey();
            StopVoiceLoop();
            base.KillEnemy(destroy);
            if (destroy) return;
            _deathTime = 0f;
            PlayVoice(JeongmonsterAssets.LoudestVoice, 1f, 0.62f, true);
        }

        public override void CancelSpecialAnimationWithPlayer()
        {
            ReleaseCarriedPlayer(true);
            base.CancelSpecialAnimationWithPlayer();
        }

        // ================================================================ 시점 고정

        private void HookCamera()
        {
            if (_camHooked) return;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            _camHooked = true;
        }

        private void UnhookCamera()
        {
            if (!_camHooked) return;
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            _camHooked = false;
        }

        private void OnBeginCameraRendering(ScriptableRenderContext ctx, Camera cam)
        {
            // 다른 스크립트가 카메라를 돌려놔도 렌더링 직전에 한 번 더 괴물 얼굴로 고정
            if (this == null || carriedPlayer == null || carriedPlayer.isPlayerDead || !IsLocal(carriedPlayer)) return;
            if (cam == carriedPlayer.gameplayCamera) LockCamera(cam);
        }

        private void LockCamera(Camera cam)
        {
            if (cam == null || _head == null) return;
            Transform t = cam.transform;
            Vector3 dir = FacePoint() - t.position;
            if (dir.sqrMagnitude < 1e-4f) return;
            Vector3 up = Mathf.Abs(Vector3.Dot(dir.normalized, Vector3.up)) > 0.95f ? transform.forward : Vector3.up;
            Quaternion look = Quaternion.LookRotation(dir, up);
            float k = Mathf.Clamp01((Time.time - _carryStart) / CarryGrab);
            t.rotation = Quaternion.Slerp(_camStartRot, look, k * k * (3f - 2f * k));
        }

        /// <summary>괴물 얼굴 정면 (월드 좌표)</summary>
        internal Vector3 FacePoint() => _head.TransformPoint(new Vector3(0f, 0.012f, 0.1f));
    }
}
