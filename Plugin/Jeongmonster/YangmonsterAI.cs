using GameNetcodeStuff;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Jeongmonster
{
    /// <summary>
    /// Yangmonster 괴물 AI (Jeongmonster 모드에 포함된 두 번째 괴물).
    ///
    /// 행동 규칙 (사용자 지정)
    ///  - 체력 1. 무엇에 맞든 한 방에 죽는다.
    ///  - 늘 활을 들고 다니며, 플레이어를 보면 사거리까지 다가가 멈춰 서서 활을 당겨 쏜다.
    ///    화살: 머리 = 즉사, 몸 = 체력 절반 (두 대 맞으면 사망). (ArrowDamage)
    ///  - 대사 3개 중 하나를 무작위로, 끝나면 2초 쉬고 또 하나 (계속 반복). 음량은 Jeongmonster 와 같음.
    ///  - 죽으면 플레이어가 쓸 수 있는 활 1개와 화살 3개를 떨어뜨린다.
    ///  - 매 판 1마리 (JeongmonsterSpawner). Jeongmonster 는 Yangmonster 를 공격하지/먹지 않는다.
    ///
    /// AI 판단과 발사는 오너(보통 호스트), 상태 번호는 바닐라 RPC, 화살은 ArrowNet 으로 모두에게 동기화.
    /// 활 당기기 연출은 모든 클라이언트가 상태 변화와 발사 메시지를 기준으로 같은 시간표로 그린다.
    /// </summary>
    public partial class YangmonsterAI : EnemyAI
    {
        internal const int Roaming = 0, Approaching = 1, Shooting = 2;

        private JeongmonsterConfig Cfg => Plugin.Cfg;

        // ---------------------------------------------------------------- 오너
        private AISearchRoutine _roam;
        private float _stateTime;
        private float _lostSight;
        private Vector3 _lastTargetPos;
        private Vector3 _targetVel;

        // ---------------------------------------------------------------- 로컬 (모든 클라이언트)
        private int _lastState = -1;
        /// <summary>지금 하는 시위 당기기가 시작된(또는 시작될) 시각</summary>
        private float _drawStart = float.MaxValue;
        private float _nextVoiceAt;
        private int _lastVoice = -1;
        private bool _dropped;
        private ScanNodeProperties _scanNode;

        private float DrawTime => Mathf.Clamp(Cfg.YangDrawTime.Value, 0.2f, 5f);
        private float RecoverTime => Mathf.Max(0.25f, Cfg.YangShootInterval.Value - DrawTime);

        // ================================================================ 생명주기

        public override void Start()
        {
            FindRig();
            _fullScale = ComputeScale();
            MonsterPrefabBuilder.ApplySize(transform, _modelRoot, _fullScale);
            JeongmonsterAssets.Yang.ApplyMaterials(gameObject);
            BowItems.ApplyMaterials(gameObject);
            JeongmonsterAssets.SetupAudio(this);
            _scanNode = GetComponentInChildren<ScanNodeProperties>();
            if (_scanNode != null && Plugin.YangInfoNode != null) _scanNode.creatureScanID = Plugin.YangInfoNode.creatureFileID;
            _roam = new AISearchRoutine();

            base.Start();
            if (IsServer) JeongmonsterSpawner.YangSpawnedThisRound++;
            ArrowNet.EnsureRegistered();

            currentBehaviourState = enemyBehaviourStates[currentBehaviourStateIndex];
            _lastState = currentBehaviourStateIndex;
            if (currentBehaviourStateIndex == Shooting) _drawStart = Time.time + 0.3f;
            _nextVoiceAt = Time.time + Random.Range(0.3f, 1.5f);
            if (IsOwner) StartSearch(transform.position, _roam);
        }

        /// <summary>Jeongmonster 와 같은 방식: 눈높이가 플레이어 눈높이 x SizeRelativeToPlayer</summary>
        private float ComputeScale()
        {
            float modelEye = _modelRoot.InverseTransformPoint(eye.position).y;
            if (modelEye < 0.1f) modelEye = 1.235f;
            float size = Mathf.Max(0.2f, Cfg.SizeRelativeToPlayer.Value);
            return Mathf.Clamp(JeongmonsterAI.PlayerEyeHeight() / modelEye * size, 0.3f, 6f);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            ArrowNet.EnsureRegistered();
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
            moveTowardsDestination = true;
            _lostSight = 0f;
            GoState(Roaming);
            if (_roam != null && !_roam.inProgress) StartSearch(transform.position, _roam);
        }

        private bool SeesTarget(PlayerControllerB p) =>
            p != null && p.gameplayCamera != null &&
            CheckLineOfSightForPosition(p.gameplayCamera.transform.position, 160f, Cfg.YangSightRange.Value + 10, 3f);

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

            if (currentBehaviourStateIndex == Roaming)
            {
                agent.speed = Cfg.YangRoamSpeed.Value;
                if (_roam != null && !_roam.inProgress) StartSearch(transform.position, _roam);
                PlayerControllerB seen = CheckLineOfSightForClosestPlayer(70f, Cfg.YangSightRange.Value, 3);
                if (Valid(seen))
                {
                    StopSearch(_roam);
                    targetPlayer = seen;
                    _lostSight = 0f;
                    _lastTargetPos = seen.transform.position;
                    GoState(Approaching);
                }
                return;
            }

            // 다가가기 / 쏘기
            if (!Valid(targetPlayer))
            {
                PlayerControllerB other = CheckLineOfSightForClosestPlayer(70f, Cfg.YangSightRange.Value, 3);
                if (Valid(other)) targetPlayer = other;
                else
                {
                    BackToRoaming();
                    return;
                }
            }
            bool sees = SeesTarget(targetPlayer);
            _lostSight = sees ? 0f : _lostSight + AIIntervalTime;
            if (_lostSight > Cfg.YangLoseInterestTime.Value)
            {
                BackToRoaming();
                return;
            }
            float dist = Vector3.Distance(transform.position, targetPlayer.transform.position);
            if (currentBehaviourStateIndex == Shooting)
            {
                StopMoving();
                if ((!sees && _lostSight > 1.2f) || dist > Cfg.YangShootRange.Value + 4f) GoState(Approaching);
            }
            else
            {
                if (sees && dist <= Cfg.YangShootRange.Value)
                {
                    StopMoving();
                    GoState(Shooting);
                    return;
                }
                agent.speed = Cfg.YangWalkSpeed.Value;
                moveTowardsDestination = true;
                SetMovingTowardsTargetPlayer(targetPlayer);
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
                OnStateChanged(old, _lastState);
            }

            if (stunNormalizedTimer > 0f && currentBehaviourStateIndex == Shooting)
                _drawStart = now + 0.4f; // 기절하면 당기던 시위를 놓고, 풀린 뒤 다시 당김

            if (IsOwner && !isEnemyDead)
            {
                if (targetPlayer != null)
                {
                    float dt = Mathf.Max(1e-3f, Time.deltaTime);
                    Vector3 tp = targetPlayer.transform.position;
                    Vector3 v = (tp - _lastTargetPos) / dt;
                    _lastTargetPos = tp;
                    if (v.sqrMagnitude < 400f) _targetVel = Vector3.Lerp(_targetVel, v, 1f - Mathf.Exp(-6f * dt));
                }
                if (currentBehaviourStateIndex == Shooting && targetPlayer != null && stunNormalizedTimer <= 0f)
                {
                    Vector3 d = targetPlayer.transform.position - transform.position;
                    d.y = 0f;
                    if (d.sqrMagnitude > 0.01f)
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 300f * Time.deltaTime);
                    if (now >= _drawStart + DrawTime) TryShoot(now);
                }
            }

            UpdateVoice(now);
        }

        private void OnStateChanged(int oldState, int newState)
        {
            if (isEnemyDead) return;
            if (newState == Shooting) _drawStart = Time.time + 0.3f;
            else _drawStart = float.MaxValue;
        }

        // ================================================================ 활 쏘기

        /// <summary>오너: 지금 대상에게 화살을 쏜다 (가슴 조준 + 움직임 예측 + 중력 보정 + 약간 빗나감)</summary>
        private void TryShoot(float now)
        {
            PlayerControllerB t = targetPlayer;
            if (t == null || t.gameplayCamera == null) return;
            Vector3 origin = ArrowOrigin();
            Vector3 aim = t.gameplayCamera.transform.position + Vector3.down * 0.5f;

            // 활 앞이 막혀 있으면 조금 기다림
            if (Physics.Linecast(origin, aim, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore))
            {
                _drawStart = now - DrawTime + 0.3f;
                return;
            }

            float speed = Mathf.Clamp(Cfg.YangArrowSpeed.Value, 5f, 200f);
            float flight = Vector3.Distance(origin, aim) / speed;
            aim += _targetVel * (flight * 0.6f);
            aim += Vector3.up * (0.5f * ArrowNet.Gravity * flight * flight);
            Vector3 dir = (aim - origin).normalized;
            float spread = Mathf.Max(0f, Cfg.YangAimSpread.Value);
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            if (side.sqrMagnitude < 1e-6f) side = transform.right;
            dir = Quaternion.AngleAxis(Random.Range(-spread, spread), Vector3.up) *
                  Quaternion.AngleAxis(Random.Range(-spread, spread), side.normalized) * dir;

            _drawStart = now + RecoverTime; // (서버가 아닌 오너) 메시지 왕복 중에 또 쏘지 않게
            ArrowNet.MonsterFire(this, origin, dir, speed);
        }

        /// <summary>모든 클라이언트: 이 괴물이 방금 화살을 쐈다 (ArrowNet 이 부름)</summary>
        internal void OnShotLocal()
        {
            float now = Time.time;
            _drawStart = now + RecoverTime;
            _releaseTime = now;
            PlaySfx(JeongmonsterAssets.BowTwang, 1f);
        }

        private void PlaySfx(AudioClip clip, float volume)
        {
            if (clip == null || creatureSFX == null) return;
            creatureSFX.pitch = Random.Range(0.95f, 1.05f);
            creatureSFX.PlayOneShot(clip, volume);
            WalkieTalkie.TransmitOneShotAudio(creatureSFX, clip, volume);
        }

        // ================================================================ 대사 (3개 중 무작위, 2초 간격으로 계속)

        private void UpdateVoice(float now)
        {
            var voices = JeongmonsterAssets.YangVoices;
            if (isEnemyDead || creatureVoice == null || voices.Count == 0) return;
            if (creatureVoice.isPlaying || now < _nextVoiceAt) return;
            int i = Random.Range(0, voices.Count);
            if (voices.Count > 1 && i == _lastVoice) i = (i + 1 + Random.Range(0, voices.Count - 1)) % voices.Count;
            _lastVoice = i;
            AudioClip clip = voices[i];
            creatureVoice.loop = false;
            creatureVoice.clip = clip;
            creatureVoice.volume = 1f;
            creatureVoice.pitch = stunNormalizedTimer > 0f ? 0.85f : 1f;
            creatureVoice.Play();
            WalkieTalkie.TransmitOneShotAudio(creatureVoice, clip, 1f);
            _nextVoiceAt = now + clip.length / creatureVoice.pitch + Mathf.Max(0f, Cfg.YangVoiceGap.Value);
        }

        // ================================================================ 피격 / 사망

        public override void HitEnemy(int force = 1, PlayerControllerB playerWhoHit = null, bool playHitSFX = false, int hitID = -1)
        {
            base.HitEnemy(force, playerWhoHit, playHitSFX, hitID);
            if (isEnemyDead) return;
            enemyHP -= force;
            if (!IsOwner) return;
            if (enemyHP <= 0)
            {
                KillEnemyOnOwnerClient();
                return;
            }
            // (체력을 1보다 높게 설정한 경우) 때린 사람을 노림
            if (Valid(playerWhoHit))
            {
                StopSearch(_roam);
                targetPlayer = playerWhoHit;
                _lostSight = 0f;
                GoState(Approaching);
            }
        }

        public override void KillEnemy(bool destroy = false)
        {
            base.KillEnemy(destroy);
            _drawStart = float.MaxValue;
            if (creatureVoice != null)
            {
                creatureVoice.Stop();
                var voices = JeongmonsterAssets.YangVoices;
                if (!destroy && voices.Count > 0)
                {
                    creatureVoice.pitch = 0.72f;
                    creatureVoice.PlayOneShot(voices[Random.Range(0, voices.Count)], 1f);
                }
            }
            _deathTime = 0f;
            SetBowVisible(false);
            if (IsServer && !destroy) DropBowAndArrows();
        }

        /// <summary>서버: 활 1개 + 화살 N개(기본 3)를 시체 주변에 떨어뜨림</summary>
        private void DropBowAndArrows()
        {
            if (_dropped) return;
            _dropped = true;
            try
            {
                Vector3 basePos = transform.position + Vector3.up * 0.9f;
                bool inside = !isOutside;
                BowItems.ServerSpawn(BowItems.BowProps, basePos + transform.right * 0.25f, transform.eulerAngles.y, inside);
                int n = Mathf.Clamp(Cfg.ArrowsDropped.Value, 0, 20);
                for (int i = 0; i < n; i++)
                {
                    Vector2 o = Random.insideUnitCircle * 0.55f;
                    BowItems.ServerSpawn(BowItems.ArrowProps, basePos + new Vector3(o.x, 0.08f * i, o.y), Random.Range(0f, 360f), inside);
                }
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError("Could not drop the bow: " + e);
            }
        }
    }
}
