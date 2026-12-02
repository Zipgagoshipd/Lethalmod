using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace JeongmonsterREPO
{
    /// <summary>
    /// Pigmonster (리썰 판과 같은 규칙)
    ///  - 바닥에 놓인 귀중품을 찾아가 주워 먹는다 (귀중품은 사라짐). 먹을 때마다 몸이 커지고 체력이 늘어남.
    ///  - 플레이어를 보면 뒤뚱뒤뚱 쫓아오다가, 가까우면 콧김(예고) 뒤 배로 돌진: 40 피해 + 크게 날려 버림.
    ///    부딪히기만 해도 10 피해. 돌진 뒤에는 무릎을 짚고 숨을 몰아쉰다.
    ///  - 죽으면 먹었던 귀중품이 그대로(같은 값) 다시 쏟아져 나온다.
    /// </summary>
    internal partial class PigmonsterAI : MonsterAI
    {
        internal const int Roaming = 0, Chasing = 1, Charging = 2, Recovering = 3, GoingToFood = 4, Eating = 5;
        private const float PickupAt = 0.6f;
        private static ModConfig Cfg => Plugin.Cfg;
        private static readonly HashSet<PhysGrabObject> Claimed = new HashSet<PhysGrabObject>();

        public Transform ItemHold;

        // 호스트
        private float _lostSight, _nextCharge, _nextFoodScan, _hitCooldown;
        private bool _rushStarted;
        private Vector3 _chargeDir = Vector3.forward, _chargeEnd;
        private PhysGrabObject _food;
        private readonly List<PhysGrabObject> _stomach = new List<PhysGrabObject>();

        // 모두
        private int _meals;
        private float _sizeK = 1f;
        private float _nextVoiceAt, _nextCrunch, _burpAt = -100f;
        private PhysGrabObject _eatItem;
        private Vector3 _eatItemScale;

        private int _baseHealth;

        protected override bool HoldSpawn => State == Eating || State == Charging;

        private float Windup => Mathf.Clamp(Cfg.PigChargeWindup.Value, 0.2f, 3f);
        private float EatTime => Mathf.Clamp(Cfg.PigEatTime.Value, 1.5f, 15f);
        private float TargetSizeK => Mathf.Min(Mathf.Max(1f, Cfg.PigMaxSize.Value), 1f + Mathf.Max(0f, Cfg.PigGrowthPerMeal.Value) * _meals);

        public override void OnPrefabBuilt()
        {
            Transform hand = MonsterModel.FindDeep(ModelRoot, "Hand.R");
            ItemHold = new GameObject("ItemHold").transform;
            ItemHold.SetParent(hand, false);
            ItemHold.localPosition = new Vector3(-0.02f, -0.08f, 0.05f);
        }

        protected override void Awake()
        {
            base.Awake();
            if (ItemHold == null) ItemHold = MonsterModel.FindDeep(ModelRoot, "ItemHold");
            if (health != null) _baseHealth = health.health;
        }

        protected override void ResetLife()
        {
            base.ResetLife();
            if (health != null && _baseHealth > 0 && health.health != _baseHealth)
            {
                health.health = _baseHealth;   // 먹어서 늘었던 체력은 다시 나타나면 원래대로
                health.healthCurrent = Mathf.Min(health.healthCurrent, _baseHealth);
            }
            _meals = 0;
            _sizeK = 1f;
            _eatItem = null;
            _food = null;
            _nextVoiceAt = Time.time + Random.Range(0.3f, 1.5f);
        }

        // ================================================================ 호스트 판단

        private bool SeesTarget(PlayerAvatar p) => CanSee(p, Cfg.PigSightRange.Value + 10f);

        private void BackToRoaming()
        {
            _lostSight = 0f;
            StopRoam();
            GoState(Roaming);
        }

        private bool TrySpotPlayer()
        {
            PlayerAvatar seen = ClosestVisible(Cfg.PigSightRange.Value, -0.2f);
            if (!Alive(seen)) return false;
            AbortFood();
            _lostSight = 0f;
            GoState(Chasing, seen);
            return true;
        }

        protected override void UpdateHost(float dt)
        {
            if (Stunned || Grabbed)
            {
                Halt();
                if (State == Eating || State == GoingToFood) { AbortFood(); BackToRoaming(); }
                return;
            }
            float now = Time.time;
            switch (State)
            {
                case Roaming:
                    if (TrySpotPlayer()) return;
                    Roam(Cfg.PigRoamSpeed.Value);
                    if (Cfg.PigEatValuables.Value && now >= _nextFoodScan)
                    {
                        _nextFoodScan = now + 1.5f;
                        Claimed.RemoveWhere(c => c == null || !c.isActiveAndEnabled);
                        PhysGrabObject food = Valuables.NearestLoose(Feet, Cfg.PigFoodRange.Value, Claimed);
                        if (food != null && (nav == null || nav.CanReach(food.transform.position, 1.5f)))
                        {
                            _food = food;
                            Claimed.Add(food);
                            GoState(GoingToFood);
                        }
                    }
                    break;
                case GoingToFood:
                {
                    if (TrySpotPlayer()) return;
                    if (_food == null || !Valuables.IsValuable(_food) || _food.grabbed || StateTime > 25f)
                    {
                        AbortFood();
                        BackToRoaming();
                        return;
                    }
                    Vector3 fp = _food.transform.position;
                    MoveTo(fp, Cfg.PigRoamSpeed.Value * 1.25f);
                    if (FlatDist(Feet, fp) < 1.0f * _sizeK + 0.3f && StateTime > 0.3f)
                    {
                        Halt();
                        FaceTowards(fp, 9999f);
                        GoState(Eating);
                        SendEvent(EvEat, Net.Id(_food));
                    }
                    break;
                }
                case Eating:
                    Halt();
                    if (_food == null || _food.grabbed)
                    {
                        AbortFood();
                        BackToRoaming();
                        break;
                    }
                    if (StateTime >= PickupAt && ItemHold != null) Valuables.HoldAt(_food, ItemHold.position, ItemHold.rotation);
                    if (StateTime >= EatTime) FinishEat();
                    break;
                case Chasing:
                    Chase(now, dt);
                    break;
                case Charging:
                    ChargeTick(now);
                    break;
                case Recovering:
                    Halt();
                    if (StateTime >= Mathf.Max(0.3f, Cfg.PigRecoverTime.Value))
                    {
                        if (Alive(Target) && SeesTarget(Target))
                        {
                            _lostSight = 0f;
                            GoState(Chasing, Target);
                        }
                        else BackToRoaming();
                    }
                    break;
            }
        }

        private void Chase(float now, float dt)
        {
            if (!Alive(Target))
            {
                PlayerAvatar other = ClosestVisible(Cfg.PigSightRange.Value, -0.2f);
                if (Alive(other)) GoState(Chasing, other);
                else BackToRoaming();
                return;
            }
            bool sees = SeesTarget(Target);
            _lostSight = sees ? 0f : _lostSight + dt;
            if (_lostSight > Cfg.PigLoseInterestTime.Value)
            {
                BackToRoaming();
                return;
            }
            Vector3 tp = Target.transform.position;
            float dist = FlatDist(Feet, tp);
            // 부딪힘 (가볍게)
            if (Touching(Target, 0.75f * _sizeK + 0.3f) && now >= _hitCooldown)
            {
                _hitCooldown = now + 1f;
                Vector3 push = tp - Feet;
                push.y = 0f;
                push = push.sqrMagnitude > 0.001f ? push.normalized : Forward;
                HitPlayer(Target, Cfg.PigBumpDamage.Value, push * Cfg.PigKnockback.Value * 0.45f + Vector3.up * 2f);
                SendEvent(EvSlam, 0);
            }
            if (sees && now >= _nextCharge && dist >= 2.2f && dist <= Cfg.PigChargeRange.Value && Mathf.Abs(tp.y - Feet.y) < 1.8f &&
                !NavMesh.Raycast(Pos, tp, out _, NavMesh.AllAreas))   // 사이에 막힌 데가 없어야 돌진
            {
                Halt();
                Vector3 d = tp - Pos;
                d.y = 0f;
                _chargeDir = d.sqrMagnitude > 0.01f ? d.normalized : NavT.forward;
                _rushStarted = false;
                GoState(Charging, Target);
                return;
            }
            MoveTo(tp, Cfg.PigChaseSpeed.Value);
        }

        private void ChargeTick(float now)
        {
            if (StateTime < Windup)
            {
                Halt();
                if (Alive(Target))
                {
                    Vector3 d = Target.transform.position - Pos;
                    d.y = 0f;
                    if (d.sqrMagnitude > 0.01f) _chargeDir = d.normalized;
                }
                FaceTowards(Pos + _chargeDir, 240f);
                return;
            }
            if (!_rushStarted)
            {
                _rushStarted = true;
                float len = Cfg.PigChargeSpeed.Value * Mathf.Max(0.3f, Cfg.PigChargeTime.Value) + 1f;
                Vector3 to = Pos + _chargeDir * len;
                if (NavMesh.Raycast(Pos, to, out NavMeshHit hit, NavMesh.AllAreas)) to = hit.position;   // 벽 앞에서 멈춤
                _chargeEnd = to;
            }
            MoveTo(_chargeEnd, Cfg.PigChargeSpeed.Value, 90f);
            // 배치기: 돌진 중 닿은 플레이어 모두
            if (now >= _hitCooldown)
            {
                foreach (PlayerAvatar p in Players)
                {
                    if (!Touching(p, 0.85f * _sizeK + 0.35f)) continue;
                    _hitCooldown = now + 1.2f;
                    Vector3 push = p.transform.position - Feet;
                    push.y = 0f;
                    push = ((push.sqrMagnitude > 0.001f ? push.normalized : _chargeDir) + _chargeDir * 1.2f).normalized;   // 돌진 방향으로 날림
                    HitPlayer(p, Cfg.PigSlamDamage.Value, push * Cfg.PigKnockback.Value + Vector3.up * Cfg.PigKnockback.Value * 0.35f);
                    SendEvent(EvSlam, 1);
                }
            }
            float rushT = StateTime - Windup;
            if (rushT >= Mathf.Max(0.3f, Cfg.PigChargeTime.Value) || FlatDist(Pos, _chargeEnd) < 0.7f)
            {
                Halt();
                _nextCharge = now + Mathf.Max(0.5f, Cfg.PigChargeCooldown.Value);
                GoState(Recovering, Target);
            }
        }

        private void AbortFood()
        {
            if (_food != null) Claimed.Remove(_food);
            _food = null;
        }

        /// <summary>(호스트) 다 먹음: 귀중품을 숨겨서 뱃속에 보관 (죽으면 다시 꺼냄)</summary>
        private void FinishEat()
        {
            PhysGrabObject f = _food;
            AbortFood();
            if (f != null && !f.grabbed && f.isActiveAndEnabled)
            {
                _stomach.Add(f);
                ObjectHider.Hide(f);
                SendEvent(EvMeal, _meals + 1);
                if (health != null)
                {
                    int add = Mathf.Max(0, Cfg.PigHealthPerMeal.Value);
                    health.health += add;
                    health.healthCurrent += add;
                }
            }
            BackToRoaming();
        }

        protected override void OnHurt()
        {
            if (!IsHost) return;
            int s = State;
            if (s == Eating || s == GoingToFood) AbortFood();
            if (s == Charging || s == Recovering) return;
            PlayerAvatar p = ClosestVisible(Cfg.PigSightRange.Value, -1f);
            if (Alive(p)) GoState(Chasing, p);
            else if (s == Eating || s == GoingToFood) BackToRoaming();
        }

        protected override void OnGrabbedBy(PlayerAvatar p)
        {
            if (State != Charging && State != Recovering) GoState(Chasing, p);
        }

        protected override void OnDeath()
        {
            EndEatLocal();
            if (Voice != null)
            {
                Voice.Stop();
                if (MonsterAssets.PigVoice != null)
                {
                    Voice.pitch = 0.7f;
                    Voice.PlayOneShot(MonsterAssets.PigVoice, 1f);
                }
            }
            if (!IsHost) return;
            AbortFood();
            if (Cfg.PigDropEaten.Value)
            {
                Vector3 basePos = Feet + Vector3.up * 1.0f;
                foreach (PhysGrabObject o in _stomach)
                {
                    if (o == null) continue;
                    Vector2 r = Random.insideUnitCircle * 0.8f;
                    ObjectHider.Show(o, basePos + new Vector3(r.x, Random.Range(0f, 0.4f), r.y));
                }
            }
            _stomach.Clear();
        }

        // ================================================================ 사건 (모두)

        private const int EvEat = 1, EvMeal = 2, EvSlam = 3;

        protected override void OnEvent(int ev, int arg, Vector3 v, float f)
        {
            switch (ev)
            {
                case EvEat:
                    _eatItem = Net.Find<PhysGrabObject>(arg);
                    if (_eatItem != null) _eatItemScale = _eatItem.transform.localScale;
                    _nextCrunch = Time.time + 1.1f;
                    break;
                case EvMeal:
                    _meals = Mathf.Max(_meals, arg);
                    _burpAt = Time.time + 0.25f;
                    EndEatLocal();
                    break;
                case EvSlam:
                    PlaySfx(MonsterAssets.PigSlam, arg == 1 ? 1f : 0.55f);
                    break;
            }
        }

        protected override void OnStateChanged(int oldState, int newState)
        {
            if (newState == Charging) PlaySfx(MonsterAssets.PigSnort, 1f);   // 돌진 예고
            if (oldState == Eating && newState != Eating) EndEatLocal();
        }

        private void EndEatLocal()
        {
            if (_eatItem != null && _eatItem.isActiveAndEnabled) _eatItem.transform.localScale = _eatItemScale;
            _eatItem = null;
        }

        // ================================================================ 프레임 (모두)

        protected override void UpdateLocal(float dt)
        {
            float now = Time.time;
            // 먹을수록 커짐
            float want = TargetSizeK;
            if (Mathf.Abs(_sizeK - want) > 0.001f) _sizeK = Mathf.MoveTowards(_sizeK, want, dt * 0.08f);
            if (ModelRoot != null && !Dead) ModelRoot.localScale = Vector3.one * FullScale * _sizeK;

            // 먹는 중: 점점 작아짐 + 우적우적
            if (_eatItem != null && State == Eating)
            {
                float t = StateTime;
                float progress = Mathf.Clamp01((t - 1.25f) / Mathf.Max(0.5f, EatTime - 1.5f));
                _eatItem.transform.localScale = _eatItemScale * Mathf.Lerp(1f, 0.08f, progress);
                if (t > 1.25f && t < EatTime - 0.2f && now >= _nextCrunch)
                {
                    PlaySfx(MonsterAssets.RandomCrunch(), 0.9f);
                    _nextCrunch = now + Random.Range(0.3f, 0.5f);
                }
            }

            // 목소리 (끝나면 2초 쉬고 반복)
            AudioClip clip = MonsterAssets.PigVoice;
            if (Dead || Voice == null || clip == null || Voice.isPlaying || now < _nextVoiceAt) return;
            Voice.loop = false;
            Voice.clip = clip;
            Voice.volume = 1f;
            Voice.pitch = Stunned ? 0.85f : 1f;
            Voice.Play();
            _nextVoiceAt = now + clip.length / Voice.pitch + Mathf.Max(0f, Cfg.PigVoiceGap.Value);
        }
    }
}
