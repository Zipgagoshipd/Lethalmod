using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace Jeongmonster
{
    /// <summary>
    /// Jwmonster 괴물 AI (Jeongmonster 모드의 다섯 번째 괴물). 보통 체구, 동그란 금속테 안경, 얇은 콧수염.
    ///
    /// 사용자 지정: 아래(바닥)를 기어 다니며 플레이어를 공격한다. "거미처럼 무섭게 기어오는 것" (1.4.1). 소리는 나중에.
    /// 능력은 "알아서" -> 이렇게 정함:
    ///  - 절대 일어서지 않고 거미처럼 손발 네 개로 낮게 기어 다닌다 (팔꿈치/무릎이 옆 위로 솟음, 낮아서 잘 안 보임).
    ///    멈칫 섰다가 확 튀어나오는 식으로 끊어서 움직이고(UpdateSkitter), 가까워지면 확 덮친다.
    ///  - 수줍음: 누가 쳐다보고 있으면 천천히 다가오고, 아무도 안 보면 엄청 빠르게 기어 온다 (등 뒤로 다가옴).
    ///  - 닿으면 발목을 붙잡는다: 붙잡힌 동안은 걸어서 벗어날 수 없고, 몇 번 문다. 때리면 바로 놓는다.
    ///  - 놓은 뒤에는 잠깐 멀리 기어서 도망갔다가 다시 사냥한다.
    ///  - 체력 4. 활은 다른 괴물과 같은 규칙. 매 판 1마리. Jeongmonster 는 공격하지 않는다.
    ///
    /// AI 판단은 오너(호스트). 붙잡기/놓기는 서버가 JeongmonsterNet(JwGrab/JwRelease)로 모두에게 알리고,
    /// 묶어 두기/무는 피해는 붙잡힌 플레이어 본인의 클라이언트가 같은 시간표로 적용.
    /// </summary>
    public partial class JwmonsterAI : EnemyAI
    {
        internal const int Roaming = 0, Stalking = 1, Grabbing = 2, Retreating = 3;

        private JeongmonsterConfig Cfg => Plugin.Cfg;

        // ---------------------------------------------------------------- 오너 (서버)
        private AISearchRoutine _roam;
        private float _stateTime;
        private float _lostSight;
        private float _nextGrab;
        private float _grabEnd;
        private bool _watched;
        private bool _burstOn = true;
        private float _burstSwitch;

        // ---------------------------------------------------------------- 로컬 (모든 클라이언트)
        private int _lastState = -1;
        private float _stateChangedAt;
        private PlayerControllerB _grabbed;
        private float _grabStart;
        private int _bites;
        private float _biteAt = -100f;
        private bool _rooted;
        private Vector3 _anchor;
        private ScanNodeProperties _scanNode;

        private float GrabTime => Mathf.Clamp(Cfg.JwGrabTime.Value, 0.5f, 10f);

        // ================================================================ 생명주기

        public override void Start()
        {
            FindRig();
            _fullScale = ComputeScale();
            ApplyCrawlSize(transform, _modelRoot, _fullScale);
            JeongmonsterAssets.Jw.ApplyMaterials(gameObject);
            JeongmonsterAssets.SetupAudio(this);
            _scanNode = GetComponentInChildren<ScanNodeProperties>();
            if (_scanNode != null && Plugin.JwInfoNode != null) _scanNode.creatureScanID = Plugin.JwInfoNode.creatureFileID;
            _roam = new AISearchRoutine();

            base.Start();
            if (IsServer) JeongmonsterSpawner.JwSpawnedThisRound++;
            JeongmonsterNet.EnsureRegistered();

            currentBehaviourState = enemyBehaviourStates[currentBehaviourStateIndex];
            _lastState = currentBehaviourStateIndex;
            _stateChangedAt = Time.time;
            _snapPose = true;                 // 처음부터 엎드린 자세 (서 있다가 눕지 않게)
            if (IsOwner) StartSearch(transform.position, _roam);
        }

        /// <summary>다른 괴물과 같은 크기 (서 있을 때의 눈높이가 플레이어 눈높이). 기어 다녀도 몸 크기는 보통 사람.</summary>
        private float ComputeScale()
        {
            float modelEye = _modelRoot.InverseTransformPoint(eye.position).y;
            if (modelEye < 0.1f) modelEye = 1.24f;
            float size = Mathf.Max(0.2f, Cfg.SizeRelativeToPlayer.Value);
            return Mathf.Clamp(JeongmonsterAI.PlayerEyeHeight() / modelEye * size, 0.3f, 6f);
        }

        /// <summary>엎드린 몸에 맞게: 낮고 긴 충돌 상자, 낮은 길찾기 높이, 낮은 스캔/레이더 위치 (s = 크기 배율)</summary>
        internal static void ApplyCrawlSize(Transform root, Transform modelRoot, float s)
        {
            modelRoot.localScale = Vector3.one * s;
            var nav = root.GetComponent<NavMeshAgent>();
            if (nav != null)
            {
                nav.radius = Mathf.Clamp(0.3f * s, 0.3f, 0.6f);
                nav.height = 0.55f * s;
            }
            Transform col = root.Find("Collision");
            BoxCollider box = col != null ? col.GetComponent<BoxCollider>() : null;
            if (box != null)
            {
                // 거미 자세: 손발을 옆으로 넓게 벌림, 팔꿈치/무릎이 몸통보다 높이 솟음
                box.center = new Vector3(0f, 0.25f, 0.02f) * s;
                box.size = new Vector3(0.95f, 0.5f, 1.5f) * s;
            }
            Transform scan = root.Find("ScanNode");
            if (scan != null) scan.localPosition = new Vector3(0f, 0.35f, 0.3f) * s;
            Transform dot = root.Find(MonsterPrefabBuilder.RadarDotName);
            if (dot != null) dot.localPosition = new Vector3(0f, 0.3f * s, 0f);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            JeongmonsterNet.EnsureRegistered();
        }

        public override void OnDestroy()
        {
            ReleaseLocal();
            base.OnDestroy();
        }

        // ================================================================ 오너 AI

        private bool Valid(PlayerControllerB p) =>
            p != null && !p.isPlayerDead && p.isPlayerControlled && PlayerIsTargetable(p);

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
            if (state != currentBehaviourStateIndex) SwitchToBehaviourState(state);
        }

        private void BackToRoaming()
        {
            targetPlayer = null;
            movingTowardsTargetPlayer = false;
            _lostSight = 0f;
            GoState(Roaming);
            if (_roam != null && !_roam.inProgress) StartSearch(transform.position, _roam);
        }

        private bool SeesTarget(PlayerControllerB p) =>
            p != null && p.gameplayCamera != null &&
            CheckLineOfSightForPosition(p.gameplayCamera.transform.position, 180f, Cfg.JwSightRange.Value + 10, 3f);

        /// <summary>시설 안의 누군가가 지금 이 괴물을 쳐다보고 있나 (서버에서, 동기화된 플레이어 시선으로)</summary>
        private bool AnyoneWatching()
        {
            Vector3 body = transform.position + Vector3.up * (0.3f * _fullScale);
            foreach (PlayerControllerB p in StartOfRound.Instance.allPlayerScripts)
            {
                if (p == null || !p.isPlayerControlled || p.isPlayerDead || p.isInsideFactory == isOutside) continue;
                if (p.HasLineOfSightToPosition(body, 50f, 30)) return true;
            }
            return false;
        }

        public override void DoAIInterval()
        {
            base.DoAIInterval();
            if (isEnemyDead || StartOfRound.Instance.allPlayersDead) return;
            if (stunNormalizedTimer > 0f)
            {
                agent.speed = 0f;
                if (currentBehaviourStateIndex == Grabbing) ServerRelease(false);
                return;
            }
            _stateTime += AIIntervalTime;

            switch (currentBehaviourStateIndex)
            {
                case Roaming:
                    agent.speed = Cfg.JwRoamSpeed.Value;
                    if (TrySpotPlayer()) return;
                    if (_roam != null && !_roam.inProgress) StartSearch(transform.position, _roam);
                    break;
                case Stalking:
                    Stalk();
                    break;
                case Grabbing:
                    StopMoving();
                    if (!Valid(targetPlayer) || Time.time >= _grabEnd ||
                        Vector3.Distance(targetPlayer.transform.position, transform.position) > 3.5f * Mathf.Max(1f, _fullScale))
                        ServerRelease(true);
                    break;
                case Retreating:
                    agent.speed = Cfg.JwUnwatchedSpeed.Value * 0.85f;
                    if (_stateTime >= Mathf.Max(0.5f, Cfg.JwRetreatTime.Value) || (!agent.pathPending && agent.remainingDistance < 0.6f))
                    {
                        if (!TrySpotPlayer()) BackToRoaming();
                    }
                    break;
            }
        }

        private bool TrySpotPlayer()
        {
            PlayerControllerB seen = CheckLineOfSightForClosestPlayer(120f, Cfg.JwSightRange.Value, 3);
            if (!Valid(seen)) return false;
            StopSearch(_roam);
            targetPlayer = seen;
            _lostSight = 0f;
            GoState(Stalking);
            return true;
        }

        private void Stalk()
        {
            if (!Valid(targetPlayer))
            {
                PlayerControllerB other = CheckLineOfSightForClosestPlayer(120f, Cfg.JwSightRange.Value, 3);
                if (Valid(other)) targetPlayer = other;
                else
                {
                    BackToRoaming();
                    return;
                }
            }
            bool sees = SeesTarget(targetPlayer);
            _lostSight = sees ? 0f : _lostSight + AIIntervalTime;
            if (_lostSight > Cfg.JwLoseInterestTime.Value)
            {
                BackToRoaming();
                return;
            }

            Vector3 me = transform.position, tp = targetPlayer.transform.position;
            Vector3 d = tp - me;
            d.y = 0f;
            float reach = Cfg.JwGrabRange.Value * Mathf.Max(1f, _fullScale * 0.8f);
            if (d.magnitude < reach && Mathf.Abs(tp.y - me.y) < 1.5f && Time.time >= _nextGrab &&
                !targetPlayer.inSpecialInteractAnimation && targetPlayer.inAnimationWithEnemy == null)
            {
                ServerGrab(targetPlayer);
                return;
            }
            _watched = AnyoneWatching();      // 속도는 UpdateSkitter 가 매 프레임 정함
            moveTowardsDestination = true;
            SetMovingTowardsTargetPlayer(targetPlayer);
        }

        private void ServerGrab(PlayerControllerB p)
        {
            StopMoving();
            _grabEnd = Time.time + GrabTime;
            _nextGrab = _grabEnd + Mathf.Max(1f, Cfg.JwGrabCooldown.Value);
            Vector3 d = p.transform.position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
            targetPlayer = p;
            GoState(Grabbing);
            JeongmonsterNet.Broadcast(JeongmonsterNet.Op.JwGrab, this, PlayerIndex(p));
        }

        /// <summary>놓기 (서버). retreat = 멀리 기어서 도망</summary>
        private void ServerRelease(bool retreat)
        {
            Vector3 from = targetPlayer != null ? targetPlayer.transform.position : transform.position;
            JeongmonsterNet.Broadcast(JeongmonsterNet.Op.JwRelease, this, -1);
            if (!retreat || isEnemyDead)
            {
                BackToRoaming();
                return;
            }
            GoState(Retreating);
            Transform far = ChooseFarthestNodeFromPosition(from, false, Random.Range(0, 4));
            Vector3 dest = far != null ? far.position : transform.position - transform.forward * 8f;
            movingTowardsTargetPlayer = false;
            agent.speed = Cfg.JwUnwatchedSpeed.Value * 0.85f;
            SetDestinationToPosition(dest);
        }

        private static int PlayerIndex(PlayerControllerB p)
        {
            PlayerControllerB[] all = StartOfRound.Instance.allPlayerScripts;
            for (int i = 0; i < all.Length; i++)
                if (all[i] == p) return i;
            return -1;
        }

        // ================================================================ 발목 잡기 (모든 클라이언트)

        private static bool IsLocal(PlayerControllerB p) =>
            p != null && GameNetworkManager.Instance != null && p == GameNetworkManager.Instance.localPlayerController;

        internal void GrabLocal(PlayerControllerB p)
        {
            ReleaseLocal();
            if (p == null || p.isPlayerDead || isEnemyDead) return;
            _grabbed = p;
            _grabStart = Time.time;
            _bites = 0;
            if (!IsLocal(p)) return;
            // 붙잡힌 본인: 걸을 수 없음 (주위를 둘러보는 건 됨)
            _rooted = true;
            _anchor = p.transform.position;
            p.disableMoveInput = true;
            HUDManager.Instance.ShakeCamera(ScreenShakeType.Big);
            p.JumpToFearLevel(1f);
        }

        internal void ReleaseLocal()
        {
            if (_rooted && _grabbed != null) _grabbed.disableMoveInput = false;
            _rooted = false;
            _grabbed = null;
        }

        private void UpdateGrabLocal(float now)
        {
            PlayerControllerB p = _grabbed;
            if (p == null) return;
            float t = now - _grabStart;
            if (p.isPlayerDead || isEnemyDead || stunNormalizedTimer > 0f || t > GrabTime + 2f)
            {
                ReleaseLocal();
                return;
            }
            int bites = Mathf.Clamp(Cfg.JwBites.Value, 0, 10);
            float gap = Mathf.Max(0.35f, (GrabTime - 0.6f) / Mathf.Max(1, bites));
            if (_bites < bites && t >= 0.45f + _bites * gap)
            {
                _bites++;
                _biteAt = now;
                if (_rooted && !p.isPlayerDead)
                {
                    p.DamagePlayer(Mathf.Max(0, Cfg.JwBiteDamage.Value), true, true, CauseOfDeath.Mauling, 0, false, Vector3.zero);
                    HUDManager.Instance.ShakeCamera(ScreenShakeType.Small);
                }
            }
            if (_rooted && p.thisController != null && p.thisController.enabled)
            {
                // 이동 입력을 막는 것에 더해, 혹시 밀려나도 잡힌 자리로 끌어당김
                Vector3 off = p.transform.position - _anchor;
                off.y = 0f;
                if (off.magnitude > 0.25f) p.thisController.Move(-off * Mathf.Min(1f, 10f * Time.deltaTime));
            }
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
                _stateChangedAt = now;
                if (old == Grabbing && _lastState != Grabbing && now - _grabStart > 0.3f) ReleaseLocal();
            }
            if (IsOwner && !isEnemyDead && stunNormalizedTimer <= 0f && currentBehaviourStateIndex == Stalking) UpdateSkitter(now);
            // 오너: 잡고 있는 동안 플레이어 쪽을 봄
            if (IsOwner && !isEnemyDead && currentBehaviourStateIndex == Grabbing && Valid(targetPlayer))
            {
                Vector3 d = targetPlayer.transform.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 240f * Time.deltaTime);
            }
            UpdateGrabLocal(now);
        }

        /// <summary>
        /// 오너: 거미처럼 끊어서 움직임 - 0.45~1.1초 확 튀어나왔다가 0.12~0.38초 멈칫. 쳐다보면 느리게, 안 보면 빠르게.
        /// 3m 안으로 들어오면 멈칫 없이 확 덮침 (LungeSpeed).
        /// </summary>
        private void UpdateSkitter(float now)
        {
            if (now >= _burstSwitch)
            {
                _burstOn = !_burstOn;
                _burstSwitch = now + (_burstOn ? Random.Range(0.45f, 1.1f) : Random.Range(0.12f, 0.38f));
            }
            float speed = _watched ? Cfg.JwWatchedSpeed.Value : Cfg.JwUnwatchedSpeed.Value;
            bool lunge = Valid(targetPlayer) &&
                         Vector3.Distance(targetPlayer.transform.position, transform.position) < 3f * Mathf.Max(1f, _fullScale * 0.6f);
            if (lunge) agent.speed = Mathf.Max(speed, Cfg.JwLungeSpeed.Value);
            else agent.speed = _burstOn ? speed * 1.2f : speed * 0.05f;
        }

        // ================================================================ 피격 / 사망

        public override void HitEnemy(int force = 1, PlayerControllerB playerWhoHit = null, bool playHitSFX = false, int hitID = -1)
        {
            base.HitEnemy(force, playerWhoHit, playHitSFX, hitID);
            if (isEnemyDead) return;
            enemyHP -= force;
            _flinch = 0.35f;
            if (!IsOwner) return;
            if (enemyHP <= 0)
            {
                KillEnemyOnOwnerClient();
                return;
            }
            if (currentBehaviourStateIndex == Grabbing)
            {
                ServerRelease(true);                 // 맞으면 바로 놓고 도망
                return;
            }
            if (Valid(playerWhoHit) && currentBehaviourStateIndex != Retreating)
            {
                StopSearch(_roam);
                targetPlayer = playerWhoHit;
                _lostSight = 0f;
                GoState(Stalking);
            }
        }

        public override void KillEnemy(bool destroy = false)
        {
            ReleaseLocal();
            base.KillEnemy(destroy);
            _deathTime = 0f;
        }
    }
}
