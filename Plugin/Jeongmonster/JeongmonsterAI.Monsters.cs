using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Jeongmonster
{
    /// <summary>
    /// 다른 괴물 사냥 → 잡아먹기 → 쪼그려 앉아(똥 싸는 자세) 자손 출산 → 새끼가 GrowTime(3초) 동안 자라서 일반 Jeongmonster 가 됨.
    ///
    /// 서버(호스트)가 판단하고, 상태 번호는 바닐라 RPC, "이 괴물을 먹기 시작" 이벤트는 JeongmonsterNet 으로 알린다.
    /// 먹잇감은 서버가 소유권을 가져와서 바닐라 방식으로 죽인 뒤(시체), 모든 클라이언트에서 입으로 가져가며
    /// 점점 작아지게 보여주고, 다 먹으면 서버가 시체를 없앤다.
    /// 새끼는 서버가 RoundManager.SpawnEnemyGameObject 로 낳고 Newborn 상태로 만든다.
    /// </summary>
    public partial class JeongmonsterAI
    {
        internal const int Newborn = 7, GivingBirth = 8, Hunting = 9, EatingMonster = 10;
        internal const float EatMonsterTime = 2.6f, BirthPop = 1.7f, BirthEnd = 3.0f;

        /// <summary>살아 있는 모든 Jeongmonster (개체 수 제한용)</summary>
        internal static readonly HashSet<JeongmonsterAI> All = new HashSet<JeongmonsterAI>();
        /// <summary>이미 어떤 Jeongmonster 가 노리고 있는 먹잇감 (서버)</summary>
        private static readonly HashSet<EnemyAI> Claimed = new HashSet<EnemyAI>();

        // 서버
        private EnemyAI _prey;
        private float _serverMonsterEatEnd;
        private float _serverBirthStart;
        private bool _serverBorn;

        // 로컬
        private EnemyAI _eatPrey;
        private float _eatPreyStart;
        private Vector3 _preyScale;
        private Vector3 _preyStartPos;
        private Vector3 _preyCenterOffset;
        private float _birthStart = -100f;
        private bool _birthPopped;
        private bool _birthSoundPlayed;
        private const float BirthSoundLead = 0.25f;
        private float _growStart = -100f;
        private float _fullScale = 1f;
        private bool _growing;

        private float GrowTime => Mathf.Max(0.1f, Cfg.GrowTime.Value);

        /// <summary>새끼 성장 진행도 0..1</summary>
        private float GrowK => Mathf.Clamp01((Time.time - _growStart) / GrowTime);

        private static bool IsBusy(int s) =>
            s == EatingScrap || s == Carrying || s == EatingMonster || s == GivingBirth || s == Newborn;

        // ================================================================ 먹잇감 찾기 (서버)

        private bool IsEdible(EnemyAI e) =>
            e != null && e != this && !(e is JeongmonsterAI) && !(e is YangmonsterAI) && !(e is PigmonsterAI) && !e.isEnemyDead &&
            e.NetworkObject != null && e.NetworkObject.IsSpawned &&
            e.ventAnimationFinished && e.isOutside == isOutside && e.inSpecialAnimationWithPlayer == null && !e.inSpecialAnimation &&
            e.enemyType != null && (e.enemyType.canDie || Cfg.EatUnkillableMonsters.Value);

        private EnemyAI FindPrey()
        {
            RoundManager rm = RoundManager.Instance;
            if (rm == null || rm.SpawnedEnemies == null) return null;
            Claimed.RemoveWhere(e => e == null || e.isEnemyDead);
            EnemyAI best = null;
            float bestDist = Cfg.PreyRange.Value;
            foreach (EnemyAI e in rm.SpawnedEnemies)
            {
                if (!IsEdible(e) || Claimed.Contains(e)) continue;
                float d = Vector3.Distance(transform.position, e.transform.position);
                if (d >= bestDist) continue;
                if (d > 3f && !CheckLineOfSightForPosition(e.transform.position + Vector3.up * 0.6f, 160f, Mathf.CeilToInt(bestDist) + 1, 4f))
                    continue;
                best = e;
                bestDist = d;
            }
            return best;
        }

        private void ClaimPrey(EnemyAI prey)
        {
            ReleasePrey();
            _prey = prey;
            if (prey != null) Claimed.Add(prey);
        }

        private void ReleasePrey()
        {
            if (_prey != null) Claimed.Remove(_prey);
            _prey = null;
        }

        /// <summary>DoAIInterval 의 Roaming 에서: 플레이어가 안 보이면 먹잇감을 찾는다</summary>
        private bool TryStartHunting()
        {
            if (!Cfg.EatMonsters.Value || _stateTime < 1f) return false;
            EnemyAI prey = FindPrey();
            if (prey == null) return false;
            StopSearch(_roam);
            ClaimPrey(prey);
            GoState(Hunting);
            return true;
        }

        /// <summary>DoAIInterval 의 Hunting</summary>
        private void UpdateHunting()
        {
            // 플레이어가 보이면 플레이어가 우선
            GameNetcodeStuff.PlayerControllerB seen = CheckLineOfSightForClosestPlayer(70f, Cfg.SightRange.Value, 3);
            if (ValidTarget(seen))
            {
                ReleasePrey();
                StopSearch(_roam);
                targetPlayer = seen;
                StopMoving();
                GoState(Staring);
                return;
            }
            if (!IsEdible(_prey) || _stateTime > 25f)
            {
                ReleasePrey();
                BackToRoaming();
                return;
            }
            float reach = 1.6f * Scale + 0.6f;
            if (Vector3.Distance(transform.position, _prey.transform.position) <= reach)
            {
                ServerBeginEatMonster(_prey);
                return;
            }
            agent.speed = Cfg.RunSpeed.Value;
            movingTowardsTargetPlayer = false;
            SetDestinationToPosition(_prey.transform.position);
        }

        // ================================================================ 잡아먹기 (서버)

        private void ServerBeginEatMonster(EnemyAI prey)
        {
            if (!IsServer || prey == null) return;
            StopMoving();
            Vector3 d = prey.transform.position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);

            // 바닐라 방식으로 죽인다 (드롭 아이템 등 정상 처리). 다른 사람이 소유한 괴물이면 소유권을 먼저 가져옴.
            try
            {
                if (!prey.isEnemyDead && prey.enemyType.canDie)
                {
                    if (!prey.IsOwner) prey.ChangeOwnershipOfEnemy(NetworkManager.Singleton.LocalClientId);
                    prey.KillEnemyOnOwnerClient();
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Could not kill prey normally: " + e.Message);
            }

            _serverMonsterEatEnd = Time.time + EatMonsterTime;
            GoState(EatingMonster);
            JeongmonsterNet.Broadcast(JeongmonsterNet.Op.BeginEatMonster, this, -1, prey.NetworkObjectId);
        }

        /// <summary>서버: 먹기 끝 → 출산 → 일어서기, 새끼 성장 끝</summary>
        private void ServerUpdateMonsterStates(float now)
        {
            if (!IsServer) return;
            int s = currentBehaviourStateIndex;
            if (s == EatingMonster && now >= _serverMonsterEatEnd)
            {
                EnemyAI prey = _prey;
                ReleasePrey();
                if (prey != null && prey.NetworkObject != null && prey.NetworkObject.IsSpawned)
                    prey.NetworkObject.Despawn(true);
                if (Cfg.BreedAfterEating.Value)
                {
                    _serverBirthStart = now;
                    _serverBorn = false;
                    GoState(GivingBirth);
                }
                else
                {
                    BackToRoaming(true);
                }
            }
            else if (s == GivingBirth)
            {
                float t = now - _serverBirthStart;
                if (!_serverBorn && t >= BirthPop)
                {
                    _serverBorn = true;
                    SpawnOffspring();
                }
                if (t >= BirthEnd) BackToRoaming(true);
            }
            else if (s == Newborn && now - _growStart >= GrowTime)
            {
                BackToRoaming(); // 다 자랐음: 이제 일반 Jeongmonster
            }
        }

        private void SpawnOffspring()
        {
            RoundManager rm = RoundManager.Instance;
            if (rm == null) return;
            int alive = All.Count(a => a != null && !a.isEnemyDead);
            if (alive >= Cfg.MaxJeongmonsters.Value)
            {
                Plugin.Log.LogInfo($"Birth skipped: already {alive} Jeongmonsters (MaxJeongmonsters).");
                return;
            }
            // 엉덩이 바로 뒤, 바닥에서 나온다
            Vector3 pos = transform.position - transform.forward * 0.3f * Scale;
            pos = rm.GetNavMeshPosition(pos, default, 2f);
            NetworkObjectReference r = rm.SpawnEnemyGameObject(pos, transform.eulerAngles.y + 180f, -1, Plugin.EnemyType);
            if (r.TryGet(out NetworkObject no))
            {
                var child = no.GetComponent<JeongmonsterAI>();
                if (child != null) child.ServerMakeNewborn();
                rm.currentEnemyPower += Plugin.EnemyType.PowerLevel;
            }
        }

        internal void ServerMakeNewborn()
        {
            _growStart = Time.time;
            SwitchToBehaviourState(Newborn);
        }

        // ================================================================ 잡아먹기 (모든 클라이언트)

        internal void BeginEatMonsterLocal(EnemyAI prey)
        {
            if (prey == null) return;
            EndEatMonsterLocal(false);
            _eatPrey = prey;
            _eatPreyStart = Time.time;
            _preyScale = prey.transform.localScale;
            _preyStartPos = prey.transform.position;

            // 보이는 몸통의 중심 (발 기준 오프셋). 레이더 점은 빼고 계산.
            int radar = LayerMask.NameToLayer("MapRadar");
            Bounds b = default;
            bool has = false;
            foreach (Renderer r in prey.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r.gameObject.layer == radar || !(r is SkinnedMeshRenderer || r is MeshRenderer)) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            _preyCenterOffset = has ? b.center - prey.transform.position : Vector3.up * 0.5f;

            if (prey.agent != null) prey.agent.enabled = false;
            foreach (Collider c in prey.GetComponentsInChildren<Collider>()) c.enabled = false;
            if (!prey.isEnemyDead)
            {
                // 죽지 않는 괴물(설정으로 허용한 경우)은 그대로 얼려 둔다
                prey.inSpecialAnimation = true;
                prey.enabled = false;
            }
            _nextCrunch = Time.time + 0.45f;
            PlayVoice(JeongmonsterAssets.RandomVoice(), 1f, 1.05f, true);
        }

        private void UpdateEatMonsterLocal(float now)
        {
            if (_eatPrey == null) return;
            float t = now - _eatPreyStart;
            if (t < EatMonsterTime - 0.15f && now >= _nextCrunch)
            {
                PlaySfx(JeongmonsterAssets.RandomCrunch(), 1f);
                _nextCrunch = now + Random.Range(0.28f, 0.45f);
            }
            if (t > EatMonsterTime + 2f) EndEatMonsterLocal(false); // 서버가 지웠어야 하는 시점 (안전장치)
        }

        /// <summary>먹잇감을 입 앞으로 가져와서 점점 작아지게 (LateUpdate)</summary>
        private void PosePrey()
        {
            EnemyAI prey = _eatPrey;
            if (prey == null) return;
            float t = Time.time - _eatPreyStart;
            float grab = Mathf.Clamp01(t / 0.35f);
            grab = grab * grab * (3f - 2f * grab);
            float k = Mathf.Lerp(1f, 0.35f, grab) * Mathf.Lerp(1f, 0.02f, Mathf.Clamp01((t - 0.35f) / (EatMonsterTime - 0.45f)));
            Vector3 hold = Vector3.Lerp(_itemHold.position, FacePoint() + transform.forward * 0.12f * Scale, 0.5f);
            prey.transform.localScale = _preyScale * k;
            prey.transform.position = Vector3.Lerp(_preyStartPos, hold - _preyCenterOffset * k, grab);
        }

        /// <summary>release=true: 먹다가 Jeongmonster 가 죽음 → 먹잇감을 앞에 내려놓음. false: 다 먹음 → 서버가 곧 지움</summary>
        private void EndEatMonsterLocal(bool release)
        {
            EnemyAI prey = _eatPrey;
            _eatPrey = null;
            if (prey == null) return;
            if (release)
            {
                prey.transform.localScale = _preyScale;
                prey.transform.position = transform.position + transform.forward * 0.8f * Scale;
                if (!prey.isEnemyDead)
                {
                    prey.enabled = true;
                    prey.inSpecialAnimation = false;
                    foreach (Collider c in prey.GetComponentsInChildren<Collider>()) c.enabled = true;
                    if (prey.IsOwner && prey.agent != null) prey.agent.enabled = true;
                }
            }
            else
            {
                prey.transform.localScale = _preyScale * 0.001f;
            }
        }

        // ================================================================ 출산 / 성장 (모든 클라이언트)

        private void UpdateBirthLocal(float now)
        {
            if (currentBehaviourStateIndex != GivingBirth || _birthPopped) return;
            float t = now - _birthStart;
            // 출산 소리: 가장 큰 부분(시작 후 약 0.25초)이 새끼가 나오는 순간에 맞도록 조금 먼저 튼다
            if (!_birthSoundPlayed && t >= BirthPop - BirthSoundLead)
            {
                _birthSoundPlayed = true;
                PlaySfx(JeongmonsterAssets.Birth, 1f, 1f);
            }
            if (t >= BirthPop)
            {
                _birthPopped = true;
                PlayVoice(JeongmonsterAssets.RandomVoice(), 0.7f, 1.25f, true);
            }
        }

        /// <summary>새끼: 작게 태어나서 GrowTime 동안 기본 크기까지 자람 (LateUpdate)</summary>
        private void UpdateGrowth()
        {
            if (currentBehaviourStateIndex == Newborn && !isEnemyDead)
            {
                float k = GrowK;
                k = k * k * (3f - 2f * k);
                ApplySize(_fullScale * Mathf.Lerp(0.12f, 1f, k));
                _growing = true;
            }
            else if (_growing)
            {
                _growing = false;
                ApplySize(_fullScale);
            }
        }

        // ================================================================ 사냥 대상 고개 돌리기 (클라이언트 근사)

        private EnemyAI _visualPrey;
        private float _nextVisualPreyPick;

        private EnemyAI VisualPrey()
        {
            if (_prey != null) return _prey;
            if (Time.time >= _nextVisualPreyPick && RoundManager.Instance != null)
            {
                _nextVisualPreyPick = Time.time + 0.5f;
                _visualPrey = null;
                float best = 40f;
                foreach (EnemyAI e in RoundManager.Instance.SpawnedEnemies)
                {
                    if (e == null || e == this || e is JeongmonsterAI || e is YangmonsterAI || e is PigmonsterAI || e.isEnemyDead) continue;
                    Vector3 d = e.transform.position - transform.position;
                    float dist = d.magnitude;
                    if (dist < best && dist > 0.01f && Vector3.Dot(transform.forward, d / dist) > 0.2f)
                    {
                        best = dist;
                        _visualPrey = e;
                    }
                }
            }
            return _visualPrey;
        }
    }
}
