using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace Jeongmonster
{
    /// <summary>
    /// Pigmonster 괴물 AI (Jeongmonster 모드에 포함된 세 번째 괴물). 고도비만 체형.
    ///
    /// 사용자 지정: 소리는 보내준 소리를 2초 간격으로 계속 반복 (다른 괴물과 같은 크기), 매 판 1마리,
    /// Jeongmonster 는 Pigmonster 를 공격하지/먹지 않는다. 능력은 "알아서" -> 이렇게 정함:
    ///  - 뒤뚱뒤뚱 돌아다니다 시설 바닥에 떨어진 폐품을 찾아가 주워 먹는다 (폐품이 사라짐).
    ///    먹을 때마다 조금씩 커지고(최대 1.4배) 체력이 1씩 늘어난다.
    ///  - 플레이어를 보면 뒤뚱뒤뚱 쫓아오다가(걷는 플레이어보다 느림), 가까워지고 앞이 트여 있으면
    ///    몸을 뒤로 젖히고 콧김을 뿜은 뒤(예고) 배를 내밀고 돌진한다. 맞으면 큰 피해 + 멀리 튕겨 나감.
    ///  - 돌진 뒤에는 무릎을 짚고 숨을 헐떡이며 잠깐 멈춘다 (때릴 기회).
    ///  - 쫓아오다 몸에 닿아도 배치기 (작은 피해 + 밀침).
    ///  - 체력 8. 활은 다른 괴물과 같은 규칙 (머리 = 즉사, 몸 두 방 = 사망).
    ///  - 죽으면 그때까지 먹은 폐품이 같은 값으로 전부 쏟아져 나온다 (돼지 저금통).
    ///
    /// AI 판단은 오너(호스트), 상태 번호는 바닐라 RPC, 폐품 먹기는 JeongmonsterNet 메시지로 동기화.
    /// 돌진/배치기 피해는 맞은 플레이어 본인의 클라이언트가 판단 (바닐라 괴물들과 같은 방식).
    /// </summary>
    public partial class PigmonsterAI : EnemyAI
    {
        internal const int Roaming = 0, Chasing = 1, Charging = 2, Recovering = 3, GoingToFood = 4, Eating = 5;

        /// <summary>폐품을 바닥에서 집어 드는 시점 (먹기 시작 후 초) - 허리를 숙여 손이 바닥에 닿을 때</summary>
        private const float PickupAt = 0.6f;

        /// <summary>여러 마리가 같은 폐품을 노리지 않게 (서버)</summary>
        private static readonly HashSet<GrabbableObject> Claimed = new HashSet<GrabbableObject>();

        private JeongmonsterConfig Cfg => Plugin.Cfg;

        // ---------------------------------------------------------------- 오너 (서버)
        private AISearchRoutine _roam;
        private float _stateTime;
        private float _lostSight;
        private float _nextCharge;
        private float _nextFoodScan;
        private bool _rushStarted;
        private Vector3 _chargeDir = Vector3.forward;
        private Vector3 _chargeEnd;
        private float _defaultAccel = 24f, _defaultAngular = 400f;
        private GrabbableObject _food;
        private float _eatEnd;
        private readonly List<KeyValuePair<Item, int>> _stomach = new List<KeyValuePair<Item, int>>();
        private bool _dropped;

        // ---------------------------------------------------------------- 로컬 (모든 클라이언트)
        private int _lastState = -1;
        private float _stateChangedAt;
        private int _meals;
        private float _nextVoiceAt;
        private float _hitCooldown;
        private GrabbableObject _eatItem;
        private float _eatStart;
        private bool _eatAttached;
        private Vector3 _eatItemScale;
        private float _nextCrunch;
        private ScanNodeProperties _scanNode;

        private float Windup => Mathf.Clamp(Cfg.PigChargeWindup.Value, 0.2f, 3f);
        private float EatTime => Mathf.Clamp(Cfg.PigEatTime.Value, 1.5f, 15f);

        // ================================================================ 생명주기

        public override void Start()
        {
            FindRig();
            _baseScale = ComputeScale();
            _sizeK = 1f;
            ApplyPigSize();
            JeongmonsterAssets.Pig.ApplyMaterials(gameObject);
            JeongmonsterAssets.SetupAudio(this);
            _scanNode = GetComponentInChildren<ScanNodeProperties>();
            if (_scanNode != null && Plugin.PigInfoNode != null) _scanNode.creatureScanID = Plugin.PigInfoNode.creatureFileID;
            _roam = new AISearchRoutine();

            base.Start();
            if (agent != null)
            {
                _defaultAccel = agent.acceleration;
                _defaultAngular = agent.angularSpeed;
            }
            if (IsServer) JeongmonsterSpawner.PigSpawnedThisRound++;
            JeongmonsterNet.EnsureRegistered();

            currentBehaviourState = enemyBehaviourStates[currentBehaviourStateIndex];
            _lastState = currentBehaviourStateIndex;
            _stateChangedAt = Time.time;
            _nextVoiceAt = Time.time + Random.Range(0.3f, 1.5f);
            if (IsOwner) StartSearch(transform.position, _roam);
        }

        /// <summary>다른 괴물과 같은 방식: 눈높이가 플레이어 눈높이 x SizeRelativeToPlayer</summary>
        private float ComputeScale()
        {
            float modelEye = _modelRoot.InverseTransformPoint(eye.position).y;
            if (modelEye < 0.1f) modelEye = 1.2f;
            float size = Mathf.Max(0.2f, Cfg.SizeRelativeToPlayer.Value);
            return Mathf.Clamp(JeongmonsterAI.PlayerEyeHeight() / modelEye * size, 0.3f, 6f);
        }

        private void ApplyPigSize() =>
            MonsterPrefabBuilder.ApplySize(transform, _modelRoot, _baseScale * _sizeK, PigmonsterPrefab.BodyWidth, PigmonsterPrefab.NavRadius);

        /// <summary>먹은 개수에 따른 목표 크기 배율</summary>
        private float TargetSizeK =>
            Mathf.Min(Mathf.Max(1f, Cfg.PigMaxSize.Value), 1f + Mathf.Max(0f, Cfg.PigGrowthPerMeal.Value) * _meals);

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            JeongmonsterNet.EnsureRegistered();
        }

        public override void OnDestroy()
        {
            if (_food != null) Claimed.Remove(_food);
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
            RestoreAgent();
            GoState(Roaming);
            if (_roam != null && !_roam.inProgress) StartSearch(transform.position, _roam);
        }

        private void RestoreAgent()
        {
            if (agent == null) return;
            agent.acceleration = _defaultAccel;
            agent.angularSpeed = _defaultAngular;
            agent.autoBraking = true;
        }

        private bool SeesTarget(PlayerControllerB p) =>
            p != null && p.gameplayCamera != null &&
            CheckLineOfSightForPosition(p.gameplayCamera.transform.position, 180f, Cfg.PigSightRange.Value + 10, 3f);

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
            float now = Time.time;

            switch (currentBehaviourStateIndex)
            {
                case Roaming:
                    if (TrySpotPlayer()) return;
                    Roam(now);
                    break;
                case GoingToFood:
                    if (TrySpotPlayer()) return;
                    WalkToFood();
                    break;
                case Eating:
                    StopMoving();
                    if (IsServer && now >= _eatEnd) ServerFinishEat();
                    else if (!IsServer && _stateTime > EatTime + 2f) BackToRoaming();
                    break;
                case Chasing:
                    Chase(now);
                    break;
                case Charging:
                    ChargeTick();
                    break;
                case Recovering:
                    StopMoving();
                    if (_stateTime >= Mathf.Max(0.3f, Cfg.PigRecoverTime.Value))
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
            PlayerControllerB seen = CheckLineOfSightForClosestPlayer(100f, Cfg.PigSightRange.Value, 2);
            if (!Valid(seen)) return false;
            AbortFood();
            StopSearch(_roam);
            targetPlayer = seen;
            _lostSight = 0f;
            GoState(Chasing);
            return true;
        }

        private void Chase(float now)
        {
            if (!Valid(targetPlayer))
            {
                PlayerControllerB other = CheckLineOfSightForClosestPlayer(100f, Cfg.PigSightRange.Value, 2);
                if (Valid(other)) targetPlayer = other;
                else
                {
                    BackToRoaming();
                    return;
                }
            }
            bool sees = SeesTarget(targetPlayer);
            _lostSight = sees ? 0f : _lostSight + AIIntervalTime;
            if (_lostSight > Cfg.PigLoseInterestTime.Value)
            {
                BackToRoaming();
                return;
            }

            Vector3 tp = targetPlayer.transform.position;
            float dist = Vector3.Distance(transform.position, tp);
            if (sees && now >= _nextCharge && dist >= 2.2f && dist <= Cfg.PigChargeRange.Value &&
                Mathf.Abs(tp.y - transform.position.y) < 1.8f && agent.isOnNavMesh &&
                !NavMesh.Raycast(transform.position, tp, out _, agent.areaMask))   // 사이에 막힌 데가 없어야 돌진
            {
                StartCharge(tp);
                return;
            }
            agent.speed = Cfg.PigChaseSpeed.Value;
            moveTowardsDestination = true;
            SetMovingTowardsTargetPlayer(targetPlayer);
        }

        // ---------------------------------------------------------------- 돌진

        private void StartCharge(Vector3 targetPos)
        {
            StopMoving();
            Vector3 d = targetPos - transform.position;
            d.y = 0f;
            _chargeDir = d.sqrMagnitude > 0.01f ? d.normalized : transform.forward;
            _rushStarted = false;
            GoState(Charging);
        }

        private void ChargeTick()
        {
            if (_stateTime < Windup)
            {
                // 예고: 제자리에서 대상 쪽으로 몸을 돌림 (방향은 마지막 순간까지 따라감)
                StopMoving();
                if (Valid(targetPlayer))
                {
                    Vector3 d = targetPlayer.transform.position - transform.position;
                    d.y = 0f;
                    if (d.sqrMagnitude > 0.01f) _chargeDir = d.normalized;
                }
                return;
            }
            if (!_rushStarted)
            {
                _rushStarted = true;
                Vector3 from = transform.position;
                float len = Cfg.PigChargeSpeed.Value * Mathf.Max(0.3f, Cfg.PigChargeTime.Value) + 1f;
                Vector3 to = from + _chargeDir * len;
                if (NavMesh.Raycast(from, to, out NavMeshHit hit, agent.areaMask)) to = hit.position; // 벽 앞에서 멈춤
                agent.speed = Cfg.PigChargeSpeed.Value;
                agent.acceleration = 90f;
                agent.angularSpeed = 60f;
                agent.autoBraking = false;
                movingTowardsTargetPlayer = false;
                SetDestinationToPosition(to);
                _chargeEnd = to;
                return;
            }
            float rushT = _stateTime - Windup;
            Vector3 left = _chargeEnd - transform.position;
            left.y = 0f;
            if (rushT >= Mathf.Max(0.3f, Cfg.PigChargeTime.Value) || left.magnitude < 0.7f)
            {
                RestoreAgent();
                StopMoving();
                _nextCharge = Time.time + Mathf.Max(0.5f, Cfg.PigChargeCooldown.Value);
                GoState(Recovering);
            }
        }

        // ---------------------------------------------------------------- 폐품 먹기 (서버)

        private void Roam(float now)
        {
            agent.speed = Cfg.PigRoamSpeed.Value;
            if (_roam != null && !_roam.inProgress) StartSearch(transform.position, _roam);
            if (!IsServer || !Cfg.PigEatScrap.Value || now < _nextFoodScan) return;
            _nextFoodScan = now + 1.5f;
            GrabbableObject food = FindFood();
            if (food == null) return;
            _food = food;
            Claimed.Add(food);
            StopSearch(_roam);
            GoState(GoingToFood);
        }

        /// <summary>먹을 수 있는 폐품: 시설 안 바닥에 놓인 (아무도 안 든) 값어치 있는 폐품. 장치(Apparatus), 시체는 제외.</summary>
        private bool IsFood(GrabbableObject g) =>
            g != null && g.isActiveAndEnabled && g.itemProperties != null && g.itemProperties.isScrap && g.scrapValue > 0 &&
            !g.isHeld && !g.isHeldByEnemy && !g.isPocketed && !g.isInShipRoom && !g.isInElevator &&
            g.isInFactory == !isOutside && !(g is RagdollGrabbableObject) && !(g is LungProp) &&
            g.NetworkObject != null && g.NetworkObject.IsSpawned;

        private GrabbableObject FindFood()
        {
            Claimed.RemoveWhere(c => c == null || !c.isActiveAndEnabled);
            float range = Cfg.PigFoodRange.Value;
            Vector3 me = transform.position;
            List<GrabbableObject> near = Object.FindObjectsByType<GrabbableObject>(FindObjectsSortMode.None)
                .Where(g => IsFood(g) && !Claimed.Contains(g) && Vector3.Distance(me, g.transform.position) < range)
                .OrderBy(g => Vector3.Distance(me, g.transform.position))
                .Take(4).ToList();
            foreach (GrabbableObject g in near)
                if (SetDestinationToPosition(g.transform.position, true)) return g; // 갈 수 있는 것 중 가장 가까운 것
            return null;
        }

        private void WalkToFood()
        {
            if (!IsServer || !IsFood(_food) || _stateTime > 25f)
            {
                AbortFood();
                BackToRoaming();
                return;
            }
            agent.speed = Cfg.PigRoamSpeed.Value * 1.25f;
            SetDestinationToPosition(_food.transform.position);
            Vector3 d = _food.transform.position - transform.position;
            d.y = 0f;
            if (d.magnitude < 1.1f * Mathf.Max(1f, _baseScale * _sizeK * 0.75f) && _stateTime > 0.3f) ServerBeginEat();
        }

        private void ServerBeginEat()
        {
            StopMoving();
            Vector3 d = _food.transform.position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
            _eatEnd = Time.time + EatTime;
            GoState(Eating);
            JeongmonsterNet.Broadcast(JeongmonsterNet.Op.PigBeginEat, this, -1, _food.NetworkObjectId);
        }

        private void ServerFinishEat()
        {
            GrabbableObject f = _food;
            _food = null;
            if (f != null) Claimed.Remove(f);
            bool ok = f != null && f.NetworkObject != null && f.NetworkObject.IsSpawned && !f.isHeld && !f.isPocketed;
            if (ok)
            {
                _stomach.Add(new KeyValuePair<Item, int>(f.itemProperties, f.scrapValue));
                JeongmonsterNet.Broadcast(JeongmonsterNet.Op.PigEndEat, this, _meals + 1, f.NetworkObjectId);
                f.NetworkObject.Despawn(true);
            }
            else
            {
                JeongmonsterNet.Broadcast(JeongmonsterNet.Op.PigEndEat, this, -1, f != null ? f.NetworkObjectId : 0UL);
            }
            BackToRoaming();
        }

        /// <summary>먹으러 가거나 먹던 것을 그만둠 (먹던 중이면 모두의 화면에서 바닥에 떨굼)</summary>
        private void AbortFood()
        {
            GrabbableObject f = _food;
            _food = null;
            if (f == null) return;
            Claimed.Remove(f);
            if (IsServer && currentBehaviourStateIndex == Eating)
                JeongmonsterNet.Broadcast(JeongmonsterNet.Op.PigEndEat, this, -1, f.NetworkObjectId);
        }

        // ================================================================ 폐품 먹기 연출 (모든 클라이언트)

        internal void BeginEatLocal(GrabbableObject item)
        {
            if (item == null) return;
            EndEatLocal(false);
            _eatItem = item;
            _eatStart = Time.time;
            _eatAttached = false;
            _eatItemScale = item.transform.localScale;
            _nextCrunch = Time.time + 1.1f;
            item.grabbable = false;            // 먹는 동안은 아무도 못 집음
            item.grabbableToEnemies = false;
        }

        private void UpdateEatLocal(float now)
        {
            GrabbableObject item = _eatItem;
            if (item == null) return;
            float t = now - _eatStart;
            if (!_eatAttached && t >= PickupAt)
            {
                if (item.isHeld || item.isPocketed)
                {
                    _eatItem = null;
                    return;
                }
                // 허리를 숙여 손이 바닥에 닿는 순간 집어 듦
                _eatAttached = true;
                item.parentObject = _itemHold;
                item.isHeldByEnemy = true;
                item.hasHitGround = false;
                item.EnablePhysics(false);
                try { item.GrabItemFromEnemy(this); }
                catch (System.Exception e) { Plugin.Log.LogDebug("GrabItemFromEnemy: " + e.Message); }
            }
            if (!_eatAttached) return;
            // 입에 넣고 우적우적: 점점 작아짐
            float progress = Mathf.Clamp01((t - 1.25f) / Mathf.Max(0.5f, EatTime - 1.5f));
            item.transform.localScale = _eatItemScale * Mathf.Lerp(1f, 0.08f, progress);
            if (t > 1.25f && t < EatTime - 0.2f && now >= _nextCrunch)
            {
                PlaySfx(JeongmonsterAssets.RandomCrunch(), 0.9f);
                _nextCrunch = now + Random.Range(0.3f, 0.5f);
            }
            if (t > EatTime + 3f) EndEatLocal(false); // 안전장치 (서버 소식이 없으면 내려놓음)
        }

        /// <summary>먹기 끝. eaten = 다 먹음(서버가 곧 아이템을 지움), 아니면 바닥에 떨굼. meals = 서버가 센 먹은 개수.</summary>
        internal void EndEatLocal(bool eaten, int meals = -1)
        {
            if (eaten && meals > _meals)
            {
                enemyHP += (meals - _meals) * Mathf.Max(0, Cfg.PigHealthPerMeal.Value);
                _meals = meals;
                _burpAt = Time.time + 0.25f;
            }
            GrabbableObject item = _eatItem;
            _eatItem = null;
            if (item == null) return;
            if (eaten)
            {
                try { item.EnableItemMeshes(false); }
                catch { /* ignored */ }
                return;
            }
            item.transform.localScale = _eatItemScale;
            item.grabbable = true;
            item.grabbableToEnemies = true;
            if (!_eatAttached) return;
            item.parentObject = null;
            item.isHeldByEnemy = false;
            item.EnablePhysics(true);
            try
            {
                item.DiscardItemFromEnemy();
                item.FallToGround();
            }
            catch (System.Exception e) { Plugin.Log.LogDebug("Drop food: " + e.Message); }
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
                OnStateChanged(old, _lastState);
            }

            // 오너: 돌진 예고 동안 대상 쪽으로 몸을 돌림
            if (IsOwner && !isEnemyDead && stunNormalizedTimer <= 0f && currentBehaviourStateIndex == Charging && _stateTime < Windup)
            {
                Vector3 d = _chargeDir;
                d.y = 0f;
                if (d.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 240f * Time.deltaTime);
            }

            // 먹은 만큼 천천히 커짐
            float want = TargetSizeK;
            if (Mathf.Abs(_sizeK - want) > 0.001f)
            {
                _sizeK = Mathf.MoveTowards(_sizeK, want, Time.deltaTime * 0.08f);
                ApplyPigSize();
            }

            UpdateEatLocal(now);
            UpdateVoice(now);
        }

        private void OnStateChanged(int oldState, int newState)
        {
            if (isEnemyDead) return;
            if (newState == Charging) PlaySfx(JeongmonsterAssets.PigSnort, 1f);  // 돌진 예고
            if (oldState == Eating && newState != Eating && _eatItem != null && Time.time - _eatStart > EatTime + 1f)
                EndEatLocal(false);
        }

        private void PlaySfx(AudioClip clip, float volume)
        {
            if (clip == null || creatureSFX == null) return;
            creatureSFX.pitch = Random.Range(0.94f, 1.06f);
            creatureSFX.PlayOneShot(clip, volume);
            WalkieTalkie.TransmitOneShotAudio(creatureSFX, clip, volume);
        }

        // ================================================================ 소리 (보내준 소리를 2초 간격으로 계속)

        private void UpdateVoice(float now)
        {
            AudioClip clip = JeongmonsterAssets.PigVoice;
            if (isEnemyDead || creatureVoice == null || clip == null) return;
            if (creatureVoice.isPlaying || now < _nextVoiceAt) return;
            creatureVoice.loop = false;
            creatureVoice.clip = clip;
            creatureVoice.volume = 1f;
            creatureVoice.pitch = stunNormalizedTimer > 0f ? 0.85f : 1f;
            creatureVoice.Play();
            WalkieTalkie.TransmitOneShotAudio(creatureVoice, clip, 1f);
            _nextVoiceAt = now + clip.length / creatureVoice.pitch + Mathf.Max(0f, Cfg.PigVoiceGap.Value);
        }

        // ================================================================ 몸통 박치기 / 배치기 (맞은 플레이어 본인의 클라이언트)

        public override void OnCollideWithPlayer(Collider other)
        {
            base.OnCollideWithPlayer(other);
            if (isEnemyDead || stunNormalizedTimer > 0f) return;
            PlayerControllerB p = MeetsStandardPlayerCollisionConditions(other);
            if (p == null) return;
            float now = Time.time;
            if (now < _hitCooldown) return;
            int s = currentBehaviourStateIndex;
            bool slam = s == Charging && now - _stateChangedAt >= Windup - 0.05f;
            if (!slam && s != Chasing) return;
            _hitCooldown = now + (slam ? 1.2f : 1.0f);

            Vector3 push = p.transform.position - transform.position;
            push.y = 0f;
            push = push.sqrMagnitude > 0.001f ? push.normalized : transform.forward;
            if (slam) push = (push + transform.forward * 1.2f).normalized;   // 돌진 방향으로 날려 버림
            int dmg = slam ? Cfg.PigSlamDamage.Value : Cfg.PigBumpDamage.Value;
            p.DamagePlayer(dmg, true, true, CauseOfDeath.Crushing, 0, false, push * (slam ? 14f : 5f) + Vector3.up * (slam ? 5f : 2f));
            PlaySfx(JeongmonsterAssets.PigSlam, slam ? 1f : 0.55f);
            if (p.isPlayerDead) return;
            HUDManager.Instance.ShakeCamera(slam ? ScreenShakeType.Big : ScreenShakeType.Small);
            p.JumpToFearLevel(slam ? 1f : 0.5f);
            float speed = Cfg.PigKnockback.Value * (slam ? 1f : 0.45f);
            StartCoroutine(Knockback(p, push, speed, slam ? 0.45f : 0.3f, slam ? 4f : 1.5f));
        }

        private static IEnumerator Knockback(PlayerControllerB player, Vector3 dir, float speed, float time, float lift)
        {
            float t = 0f;
            while (t < time && player != null && !player.isPlayerDead && player.thisController != null && player.thisController.enabled)
            {
                float k = 1f - t / time;
                player.thisController.Move((dir * speed * k + Vector3.up * lift * k) * Time.deltaTime);
                t += Time.deltaTime;
                yield return null;
            }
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
            int s = currentBehaviourStateIndex;
            bool wasEating = s == Eating || s == GoingToFood;
            if (wasEating) AbortFood();
            // 때린 사람을 쫓아감 (돌진/헐떡임 중이면 그대로). 플레이어가 아닌 것(화살 등)에 맞았으면 먹던 것만 그만둠
            if (Valid(playerWhoHit) && s != Charging && s != Recovering)
            {
                StopSearch(_roam);
                targetPlayer = playerWhoHit;
                _lostSight = 0f;
                GoState(Chasing);
            }
            else if (wasEating)
            {
                BackToRoaming();
            }
        }

        public override void KillEnemy(bool destroy = false)
        {
            EndEatLocal(false);
            base.KillEnemy(destroy);
            if (creatureVoice != null)
            {
                creatureVoice.Stop();
                if (!destroy && JeongmonsterAssets.PigVoice != null)
                {
                    creatureVoice.pitch = 0.7f;
                    creatureVoice.PlayOneShot(JeongmonsterAssets.PigVoice, 1f);
                }
            }
            _deathTime = 0f;
            if (!IsServer) return;
            if (_food != null)
            {
                Claimed.Remove(_food);
                _food = null;
            }
            RestoreAgent();
            if (!destroy) DropStomach();
        }

        /// <summary>서버: 먹은 폐품을 같은 값으로 전부 시체 주변에 쏟아 냄</summary>
        private void DropStomach()
        {
            if (_dropped || !Cfg.PigDropEatenScrap.Value || _stomach.Count == 0) return;
            _dropped = true;
            var refs = new List<NetworkObjectReference>();
            var values = new List<int>();
            Vector3 basePos = transform.position + Vector3.up * 0.9f;
            Transform parent = RoundManager.Instance != null ? RoundManager.Instance.spawnedScrapContainer : null;
            foreach (KeyValuePair<Item, int> kv in _stomach)
            {
                try
                {
                    Item props = kv.Key;
                    if (props == null || props.spawnPrefab == null) continue;
                    Vector2 o = Random.insideUnitCircle * 0.9f;
                    GameObject go = Instantiate(props.spawnPrefab, basePos + new Vector3(o.x, Random.Range(0f, 0.35f), o.y),
                                                Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), parent);
                    var g = go.GetComponent<GrabbableObject>();
                    var no = go.GetComponent<NetworkObject>();
                    if (g == null || no == null)
                    {
                        Destroy(go);
                        continue;
                    }
                    g.fallTime = 0f;
                    g.isInFactory = !isOutside;
                    g.SetScrapValue(kv.Value);
                    no.Spawn();
                    refs.Add(no);
                    values.Add(kv.Value);
                }
                catch (System.Exception e)
                {
                    Plugin.Log.LogWarning("Pigmonster could not drop an eaten item: " + e.Message);
                }
            }
            _stomach.Clear();
            if (refs.Count > 0 && RoundManager.Instance != null)
            {
                RoundManager.Instance.SyncScrapValuesClientRpc(refs.ToArray(), values.ToArray());
                Plugin.Log.LogInfo($"Pigmonster died and dropped {refs.Count} eaten scrap items worth {values.Sum()}.");
            }
        }
    }
}
