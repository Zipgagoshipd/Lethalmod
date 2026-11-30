using System.Collections;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace Jeongmonster
{
    /// <summary>
    /// Chichimonster 괴물 AI (Jeongmonster 모드의 네 번째 괴물). 보통 체구, 동그란 금속테 안경.
    ///
    /// 사용자 지정: 두 손은 항복하듯이 뒷머리에 손바닥을 올리고, 게다리춤을 추면서 쫓아온다. 소리는 나중에 (지금은 없음).
    /// 능력은 "알아서" -> 이렇게 정함:
    ///  - 플레이어를 보면 게다리춤(무릎을 벌렸다 오므리며 옆으로 종종걸음)으로 박자에 맞춰 좌우로 지그재그하며 다가온다
    ///    (늘 플레이어 쪽을 보며 옆걸음). 똑바로 오지 않아서 맞히기 어렵다.
    ///  - 닿으면 "춤 전염": 작은 피해 + 손을 들고(항복) 들고 있던 물건을 떨어뜨림 + 몇 초 동안 어지럽고(화면이 흔들림) 느려짐.
    ///    그 옆에서 잠깐 승리의 춤을 춘 뒤 다시 쫓아온다 (붙잡기 사이 쿨다운).
    ///  - 체력 5. 활은 다른 괴물과 같은 규칙. 매 판 1마리. Jeongmonster 는 공격하지 않는다.
    ///
    /// AI 판단은 오너(호스트). 붙잡기는 서버가 거리로 판정하고 JeongmonsterNet(ChichiCatch)로 모두에게 알린다.
    /// 피해/어지럼증은 붙잡힌 플레이어 본인의 클라이언트가 적용 (ChichiDanceFever).
    /// </summary>
    public partial class ChichimonsterAI : EnemyAI
    {
        internal const int Roaming = 0, Chasing = 1, Dancing = 2;

        /// <summary>춤 박자 (초당 박). 지그재그 방향은 두 박마다 바뀐다.</summary>
        internal const float Bps = 2.2f;

        private JeongmonsterConfig Cfg => Plugin.Cfg;

        // ---------------------------------------------------------------- 오너 (서버)
        private AISearchRoutine _roam;
        private float _stateTime;
        private float _lostSight;
        private float _nextCatch;
        private float _nextZig;
        private int _zigSide = 1;

        // ---------------------------------------------------------------- 로컬 (모든 클라이언트)
        private int _lastState = -1;
        private float _stateChangedAt;
        private PlayerControllerB _danceWith;
        private float _danceStart = -100f;
        private ScanNodeProperties _scanNode;

        // ================================================================ 생명주기

        public override void Start()
        {
            FindRig();
            _fullScale = ComputeScale();
            MonsterPrefabBuilder.ApplySize(transform, _modelRoot, _fullScale);
            JeongmonsterAssets.Chichi.ApplyMaterials(gameObject);
            JeongmonsterAssets.SetupAudio(this);
            _scanNode = GetComponentInChildren<ScanNodeProperties>();
            if (_scanNode != null && Plugin.ChichiInfoNode != null) _scanNode.creatureScanID = Plugin.ChichiInfoNode.creatureFileID;
            _roam = new AISearchRoutine();

            base.Start();
            if (IsServer) JeongmonsterSpawner.ChichiSpawnedThisRound++;
            JeongmonsterNet.EnsureRegistered();

            currentBehaviourState = enemyBehaviourStates[currentBehaviourStateIndex];
            _lastState = currentBehaviourStateIndex;
            _stateChangedAt = Time.time;
            _beat0 = Random.Range(0f, 10f);
            if (IsOwner) StartSearch(transform.position, _roam);
        }

        /// <summary>다른 괴물과 같은 방식: 눈높이가 플레이어 눈높이 x SizeRelativeToPlayer</summary>
        private float ComputeScale()
        {
            float modelEye = _modelRoot.InverseTransformPoint(eye.position).y;
            if (modelEye < 0.1f) modelEye = 1.24f;
            float size = Mathf.Max(0.2f, Cfg.SizeRelativeToPlayer.Value);
            return Mathf.Clamp(JeongmonsterAI.PlayerEyeHeight() / modelEye * size, 0.3f, 6f);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            JeongmonsterNet.EnsureRegistered();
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
            CheckLineOfSightForPosition(p.gameplayCamera.transform.position, 180f, Cfg.ChichiSightRange.Value + 10, 3f);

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
                    agent.speed = Cfg.ChichiRoamSpeed.Value;
                    if (TrySpotPlayer()) return;
                    if (_roam != null && !_roam.inProgress) StartSearch(transform.position, _roam);
                    break;
                case Chasing:
                    Chase();
                    break;
                case Dancing:
                    StopMoving();
                    if (_stateTime >= Mathf.Max(0.3f, Cfg.ChichiVictoryDanceTime.Value))
                    {
                        if (Valid(targetPlayer) && SeesTarget(targetPlayer))
                        {
                            _lostSight = 0f;
                            GoState(Chasing);
                        }
                        else
                        {
                            BackToRoaming();
                        }
                    }
                    break;
            }
        }

        private bool TrySpotPlayer()
        {
            PlayerControllerB seen = CheckLineOfSightForClosestPlayer(110f, Cfg.ChichiSightRange.Value, 2);
            if (!Valid(seen)) return false;
            StopSearch(_roam);
            targetPlayer = seen;
            _lostSight = 0f;
            GoState(Chasing);
            return true;
        }

        private void Chase()
        {
            if (!Valid(targetPlayer))
            {
                PlayerControllerB other = CheckLineOfSightForClosestPlayer(110f, Cfg.ChichiSightRange.Value, 2);
                if (Valid(other)) targetPlayer = other;
                else
                {
                    BackToRoaming();
                    return;
                }
            }
            bool sees = SeesTarget(targetPlayer);
            _lostSight = sees ? 0f : _lostSight + AIIntervalTime;
            if (_lostSight > Cfg.ChichiLoseInterestTime.Value)
            {
                BackToRoaming();
                return;
            }

            Vector3 me = transform.position, tp = targetPlayer.transform.position;
            Vector3 d = tp - me;
            d.y = 0f;
            float dist = d.magnitude;
            float reach = 1.0f * Mathf.Max(1f, _fullScale * 0.8f);
            if (dist < reach && Mathf.Abs(tp.y - me.y) < 1.6f && Time.time >= _nextCatch)
            {
                ServerCatch(targetPlayer);
                return;
            }

            agent.speed = Cfg.ChichiChaseSpeed.Value;
            // 게다리춤 지그재그: 두 박마다 좌우를 바꿔 대상 옆쪽 지점으로 (가까우면 곧장)
            if (Time.time >= _nextZig)
            {
                _nextZig = Time.time + 2f / Bps;
                _zigSide = -_zigSide;
            }
            float width = Mathf.Max(0f, Cfg.ChichiZigzagWidth.Value) * Mathf.Clamp01((dist - 2.5f) / 4f);
            Vector3 dest = tp;
            if (width > 0.05f && dist > 0.1f)
            {
                Vector3 side = Vector3.Cross(Vector3.up, d / dist) * (_zigSide * width);
                Vector3 want = me + d * Mathf.Min(1f, 3f / dist) + side;   // 앞으로 3m 쯤 + 옆으로
                if (NavMesh.SamplePosition(want, out NavMeshHit hit, 1.5f, agent.areaMask)) dest = hit.position;
            }
            movingTowardsTargetPlayer = false;
            SetDestinationToPosition(dest);
        }

        private void ServerCatch(PlayerControllerB p)
        {
            StopMoving();
            _nextCatch = Time.time + Mathf.Max(0.5f, Cfg.ChichiCooldown.Value) + Mathf.Max(0.3f, Cfg.ChichiVictoryDanceTime.Value);
            Vector3 d = p.transform.position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
            GoState(Dancing);
            JeongmonsterNet.Broadcast(JeongmonsterNet.Op.ChichiCatch, this, PlayerIndex(p));
        }

        private static int PlayerIndex(PlayerControllerB p)
        {
            PlayerControllerB[] all = StartOfRound.Instance.allPlayerScripts;
            for (int i = 0; i < all.Length; i++)
                if (all[i] == p) return i;
            return -1;
        }

        // ================================================================ 붙잡기 (모든 클라이언트)

        /// <summary>서버가 알린 "붙잡음": 모두 승리의 춤, 붙잡힌 본인은 피해 + 항복(물건 떨굼) + 어지럼증</summary>
        internal void CatchLocal(PlayerControllerB p)
        {
            if (p == null || isEnemyDead) return;
            _danceWith = p;
            _danceStart = Time.time;
            GameNetworkManager gnm = GameNetworkManager.Instance;
            if (gnm == null || p != gnm.localPlayerController || p.isPlayerDead) return;

            Vector3 push = p.transform.position - transform.position;
            push.y = 0f;
            push = push.sqrMagnitude > 0.001f ? push.normalized : transform.forward;
            p.DamagePlayer(Mathf.Max(0, Cfg.ChichiDanceDamage.Value), true, true, CauseOfDeath.Unknown, 0, false, push * 3f);
            if (p.isPlayerDead) return;
            HUDManager.Instance.ShakeCamera(ScreenShakeType.Small);
            p.JumpToFearLevel(0.6f);
            if (Cfg.ChichiDropHeldItem.Value && p.currentlyHeldObjectServer != null && !p.isGrabbingObjectAnimation)
            {
                try { p.DiscardHeldObject(); }
                catch (System.Exception e) { Plugin.Log.LogDebug("Chichi drop: " + e.Message); }
            }
            ChichiDanceFever.Apply(p, Cfg.ChichiDizzyTime.Value, Cfg.ChichiDizzyStrength.Value, Cfg.ChichiSlowdown.Value);
        }

        // ================================================================ 프레임마다

        public override void Update()
        {
            base.Update();
            if (currentBehaviourStateIndex != _lastState)
            {
                _lastState = currentBehaviourStateIndex;
                _stateChangedAt = Time.time;
            }
            // 오너: 춤추는 동안 붙잡은 플레이어 쪽을 봄
            if (IsOwner && !isEnemyDead && stunNormalizedTimer <= 0f && currentBehaviourStateIndex == Dancing && Valid(targetPlayer))
            {
                Vector3 d = targetPlayer.transform.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 200f * Time.deltaTime);
            }
        }

        // ================================================================ 피격 / 사망

        public override void HitEnemy(int force = 1, PlayerControllerB playerWhoHit = null, bool playHitSFX = false, int hitID = -1)
        {
            base.HitEnemy(force, playerWhoHit, playHitSFX, hitID);
            if (isEnemyDead) return;
            enemyHP -= force;
            _flinch = 0.3f;
            if (!IsOwner) return;
            if (enemyHP <= 0)
            {
                KillEnemyOnOwnerClient();
                return;
            }
            // 때린 사람에게 춤추며 다가감
            if (Valid(playerWhoHit) && currentBehaviourStateIndex != Dancing)
            {
                StopSearch(_roam);
                targetPlayer = playerWhoHit;
                _lostSight = 0f;
                GoState(Chasing);
            }
        }

        public override void KillEnemy(bool destroy = false)
        {
            base.KillEnemy(destroy);
            _deathTime = 0f;
        }
    }

    /// <summary>
    /// Chichimonster 의 "춤 전염" (붙잡힌 플레이어 본인의 클라이언트에서만): 정해진 시간 동안 화면이 흔들리고(취한 효과)
    /// 느려진다 (거미줄과 같은 방식: isMovementHindered / hinderedMultiplier). 괴물이 사라져도 시간이 되면 반드시 원래대로.
    /// </summary>
    internal class ChichiDanceFever : MonoBehaviour
    {
        private PlayerControllerB _p;
        private float _end, _strength, _slow = 1f;
        private bool _hindered;
        private float _nextShake;

        public static void Apply(PlayerControllerB p, float time, float strength, float slowdown)
        {
            if (p == null || time <= 0f) return;
            ChichiDanceFever f = p.GetComponent<ChichiDanceFever>();
            if (f == null) f = p.gameObject.AddComponent<ChichiDanceFever>();
            f.Begin(p, time, strength, slowdown);
        }

        private void Begin(PlayerControllerB p, float time, float strength, float slowdown)
        {
            _p = p;
            _end = Mathf.Max(_end, Time.time + time);
            _strength = Mathf.Clamp01(strength);
            float slow = Mathf.Clamp(slowdown, 1f, 6f);
            if (!_hindered && slow > 1.01f)
            {
                _hindered = true;
                _slow = slow;
                p.isMovementHindered++;
                p.hinderedMultiplier *= _slow;
            }
            enabled = true;
            if (HUDManager.Instance != null)
                HUDManager.Instance.DisplayTip("Dance fever!", "You put your hands up and dropped your item. Your head is spinning.", true);
        }

        private void LateUpdate()
        {
            if (_p == null || _p.isPlayerDead || Time.time >= _end)
            {
                Stop();
                return;
            }
            float left = _end - Time.time;
            float k = Mathf.Clamp01(left / 1.2f);                  // 끝날 때쯤 서서히 가라앉음
            // 바닐라 취함(TZP) 효과로 화면을 흔든다
            _p.drunknessInertia = Mathf.Max(_p.drunknessInertia, 1.5f * _strength * k);
            _p.drunkness = Mathf.Max(_p.drunkness, _strength * k);
            _p.increasingDrunknessThisFrame = true;
            if (Time.time >= _nextShake)                          // 박자마다 살짝 흔들림
            {
                _nextShake = Time.time + 1f / ChichimonsterAI.Bps;
                if (k > 0.5f) HUDManager.Instance.ShakeCamera(ScreenShakeType.Small);
            }
        }

        private void Stop()
        {
            if (_hindered && _p != null)
            {
                _p.isMovementHindered = Mathf.Max(0, _p.isMovementHindered - 1);
                _p.hinderedMultiplier = Mathf.Max(1f, _p.hinderedMultiplier / _slow);
            }
            _hindered = false;
            _slow = 1f;
            _end = 0f;
            enabled = false;
        }

        private void OnDestroy() => Stop();
    }
}
