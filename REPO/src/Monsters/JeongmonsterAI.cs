using System.Linq;
using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongmonsterREPO
{
    /// <summary>
    /// Jeongmonster (리썰 판과 같은 규칙)
    ///  - 귀중품을 든 플레이어: 미친 듯이 "뛰어와서" 20 피해 + 넘어뜨리고, 귀중품을 빼앗아 그 앞에서 우적우적 먹어치움 (귀중품은 사라짐).
    ///    먹은 뒤 잠깐은 배불러서 플레이어를 무시.
    ///  - 빈손인 플레이어: 천천히 "걸어와서" 공주님 안기로 안아 올리고, 위에서 내려다보다가 얼굴 앞에서 비명을 지르고 잡아먹음 (즉사).
    ///    안긴 플레이어의 시선은 괴물 얼굴에 고정. 그 사이 다른 플레이어가 괴물을 기절시키거나 죽이면 풀려남.
    ///  - 다른 적: 플레이어가 안 보이면 근처의 다른 (바닐라) 적을 사냥해서 잡아먹고, 쪼그려 앉아 새끼를 낳음.
    ///    새끼는 작게 태어나 GrowTime(3초) 동안 자란 뒤 보통 Jeongmonster 가 됨 (MaxJeongmonsters 까지).
    ///  - 다른 괴물(Yang/Pig/Chichi/Jw)은 절대 공격하거나 먹지 않음.
    /// </summary>
    internal partial class JeongmonsterAI : MonsterAI
    {
        internal const int Roaming = 0, Staring = 1, Stalking = 2, Rushing = 3, EatingValuable = 4, Carrying = 5, Fed = 6,
                           Newborn = 7, GivingBirth = 8, Hunting = 9, EatingMonster = 10;

        // 안아서 잡아먹는 연출 타이밍 (초) - 리썰 판과 같음
        internal const float CarryGrab = 0.45f, CarryGiggle = 1.1f, CarryScream = 3.0f, CarryBite1 = 4.35f,
                             CarryBiteGap = 0.45f, CarryKill = 5.7f, CarryEnd = 7.2f;
        internal const float EatMonsterTime = 2.6f, BirthPop = 1.7f, BirthEnd = 3.0f;

        // 안긴 플레이어의 머리 위치 (모델 기준). 노려볼 때 / 물어뜯을 때
        internal static readonly Vector3 CarryHeadStare = new Vector3(-0.30f, 0.98f, 0.34f);
        internal static readonly Vector3 CarryHeadBite = new Vector3(-0.13f, 1.07f, 0.27f);

        private static ModConfig Cfg => Plugin.Cfg;

        public Transform ItemHold;

        // 호스트
        private float _lostSight, _satisfiedUntil;
        private PhysGrabObject _stolen;
        private Enemy _prey;
        private bool _born;

        // 모두
        private PhysGrabObject _eatItem;
        private Vector3 _eatItemScale;
        private Enemy _eatPrey;
        private Transform _eatPreyRoot;
        private Vector3 _eatPreyScale, _eatPreyStartPos;
        private float _nextCrunch, _nextAmbientVoice, _nextRushScream;
        private bool _carryScreamed, _carryGiggled, _carryKilled, _birthSound;
        private int _carryBites;
        private bool _voiceLoop;
        private float _growStart = -100f;
        private bool _wasCarried;

        private float GrowTime => Mathf.Max(0.1f, Cfg.GrowTime.Value);
        private float GrowK => Mathf.Clamp01((Time.time - _growStart) / GrowTime);
        protected override bool HoldSpawn => IsBusy(State) || State == Rushing || State == Stalking;

        private static bool IsBusy(int s) => s == EatingValuable || s == Carrying || s == EatingMonster || s == GivingBirth || s == Newborn;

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
        }

        protected override void ResetLife()
        {
            base.ResetLife();
            _stolen = null;
            _prey = null;
            _eatItem = null;
            _eatPrey = null;
            _growStart = -100f;
            _nextAmbientVoice = Time.time + Random.Range(6f, 15f);
            if (Cfg != null && Cfg.ContinuousVoice.Value) StartVoiceLoop();
        }

        protected override void OnLifeEnd()
        {
            ReleaseCarryLocal();
            StopVoiceLoop();
            RestorePrey();
        }

        // ================================================================ 호스트 판단

        private bool ValidTarget(PlayerAvatar p) => Alive(p) && !Busy(p);

        /// <summary>다른 Jeongmonster 가 안고 있는 플레이어는 대상에서 뺌</summary>
        private static bool Busy(PlayerAvatar p) =>
            All.Any(m => m is JeongmonsterAI j && j.State == Carrying && j.Target == p);

        private void BackToRoaming(bool fed = false)
        {
            StopRoam();
            if (fed) _satisfiedUntil = Time.time + Cfg.SatisfiedTime.Value;
            GoState(fed && Cfg.SatisfiedTime.Value > 0f ? Fed : Roaming);
        }

        private void Chase(PlayerAvatar p)
        {
            bool valuable = Valuables.Held(p) != null;
            int want = valuable ? Rushing : Stalking;
            if (State != want || Target != p) GoState(want, p);
        }

        protected override void UpdateHost(float dt)
        {
            if (Stunned || Grabbed)
            {
                Halt();
                if (State == Carrying && StateTime < CarryKill) BackToRoaming(); // 기절/잡힘 -> 놓침
                return;
            }
            switch (State)
            {
                case Roaming:
                {
                    Roam(Cfg.RoamSpeed.Value);
                    PlayerAvatar seen = ClosestVisible(Cfg.SightRange.Value, 0.1f);
                    if (ValidTarget(seen))
                    {
                        Halt();
                        GoState(Staring, seen);
                    }
                    else if (StateTime > 1f && Cfg.EatMonsters.Value && Time.frameCount % 15 == 0)
                    {
                        _prey = FindPrey();
                        if (_prey != null) GoState(Hunting);
                    }
                    break;
                }
                case Fed:
                    Roam(Cfg.RoamSpeed.Value);
                    if (Time.time >= _satisfiedUntil) GoState(Roaming);
                    break;
                case Staring:
                    Halt();
                    if (!ValidTarget(Target)) { BackToRoaming(); break; }
                    FaceTowards(Target.transform.position);
                    if (StateTime >= Cfg.StareTime.Value) Chase(Target);
                    break;
                case Stalking:
                case Rushing:
                {
                    if (!ValidTarget(Target))
                    {
                        PlayerAvatar other = ClosestVisible(Cfg.SightRange.Value, 0.1f);
                        if (ValidTarget(other)) Chase(other);
                        else BackToRoaming();
                        break;
                    }
                    _lostSight = CanSee(Target, Cfg.SightRange.Value + 10f) ? 0f : _lostSight + dt;
                    if (_lostSight > Cfg.LoseInterestTime.Value) { BackToRoaming(); break; }
                    PhysGrabObject held = Valuables.Held(Target);
                    if (Touching(Target, 1.0f * Scale / 1.33f + 0.35f))
                    {
                        if (held != null) StealFrom(Target, held);
                        else BeginCarry(Target);
                        break;
                    }
                    Chase(Target); // 귀중품을 들었는지에 따라 걷기 <-> 뛰기
                    MoveTo(Target.transform.position, State == Rushing ? Cfg.RunSpeed.Value : Cfg.WalkSpeed.Value);
                    break;
                }
                case EatingValuable:
                    Halt();
                    if (Alive(Target)) FaceTowards(Target.transform.position);
                    if (_stolen != null && ItemHold != null) Valuables.HoldAt(_stolen, ItemHold.position, ItemHold.rotation);
                    if (StateTime >= Mathf.Max(1.5f, Cfg.EatValuableTime.Value))
                    {
                        if (_stolen != null) _stolen.DestroyPhysGrabObject();
                        _stolen = null;
                        BackToRoaming(true);
                    }
                    break;
                case Carrying:
                {
                    Halt();
                    bool gone = !Alive(Target);
                    if (gone && StateTime < CarryKill) { BackToRoaming(); break; }   // 연출 중 사라짐 (접속 종료 등)
                    if (StateTime >= CarryEnd + 0.5f || (gone && StateTime >= CarryKill)) BackToRoaming(true);
                    break;
                }
                case Hunting:
                    UpdateHunting();
                    break;
                case EatingMonster:
                    Halt();
                    if (StateTime >= EatMonsterTime)
                    {
                        if (_prey != null && _prey.EnemyParent != null) _prey.EnemyParent.Despawn();
                        _prey = null;
                        if (Cfg.BreedAfterEating.Value)
                        {
                            _born = false;
                            GoState(GivingBirth);
                        }
                        else BackToRoaming(true);
                    }
                    break;
                case GivingBirth:
                    Halt();
                    if (!_born && StateTime >= BirthPop)
                    {
                        _born = true;
                        SpawnOffspring();
                    }
                    if (StateTime >= BirthEnd) BackToRoaming(true);
                    break;
                case Newborn:
                    Halt();
                    if (StateTime >= GrowTime) GoState(Roaming);
                    break;
            }
        }

        /// <summary>(호스트) 공격받으면 때린 쪽(보이는 가장 가까운 플레이어)을 쫓아감</summary>
        protected override void OnHurt()
        {
            PlayVoice(MonsterAssets.RandomVoice(), 0.9f, Random.Range(1.15f, 1.3f), true);
            if (!IsHost || IsBusy(State) || State == Fed) return;
            PlayerAvatar p = ClosestVisible(Cfg.SightRange.Value, -1f);
            if (ValidTarget(p))
            {
                _prey = null;
                Chase(p);
            }
        }

        protected override void OnGrabbedBy(PlayerAvatar p)
        {
            if (!IsBusy(State) && State != Fed && ValidTarget(p)) Chase(p);
        }

        protected override void OnDeath()
        {
            StopVoiceLoop();
            PlayVoice(MonsterAssets.LoudestVoice, 1f, 0.62f, true);
            ReleaseCarryLocal();
            RestorePrey();
            _stolen = null;   // 호스트: 먹던 귀중품은 그대로 떨어짐
        }

        // ================================================================ 귀중품 빼앗기 / 안기 (호스트가 시작)

        private void StealFrom(PlayerAvatar p, PhysGrabObject item)
        {
            Vector3 push = p.transform.position - Feet;
            push.y = 0f;
            push = push.sqrMagnitude > 0.001f ? push.normalized : -p.transform.forward;
            PlayerFx(p, LocalPlayerFx.Fx.DropHeld, Net.Id(item));
            HitPlayer(p, Cfg.ValuableDamage.Value, push * Cfg.Knockback.Value + Vector3.up * Cfg.Knockback.Value * 0.35f);
            _stolen = item;
            GoState(EatingValuable, p);
            SendEvent(EvEatValuable, Net.Id(item));
        }

        private void BeginCarry(PlayerAvatar p)
        {
            Halt();
            FaceTowards(p.transform.position, 9999f);
            GoState(Carrying, p);
        }

        // ================================================================ 다른 적 사냥 (호스트)

        private static bool IsOurs(Enemy e) => e != null && e.GetComponentInChildren<MonsterAI>(true) != null;

        private bool Edible(Enemy e)
        {
            if (e == null || e == enemy || IsOurs(e)) return false;
            EnemyParent ep = e.EnemyParent != null ? e.EnemyParent : e.GetComponentInParent<EnemyParent>();
            if (ep == null || !ep.Spawned) return false;
            EnemyHealth h = e.GetComponentInChildren<EnemyHealth>(true) ?? ep.GetComponentInChildren<EnemyHealth>(true);
            if (h != null && h.dead) return false;
            return !All.Any(m => m is JeongmonsterAI j && j != this && (j._prey == e || j._eatPrey == e));
        }

        private Enemy FindPrey()
        {
            EnemyDirector d = EnemyDirector.instance;
            if (d == null || d.enemiesSpawned == null) return null;
            Enemy best = null;
            float bd = Cfg.PreyRange.Value;
            foreach (EnemyParent ep in d.enemiesSpawned)
            {
                if (ep == null) continue;
                Enemy e = ep.Enemy != null ? ep.Enemy : ep.GetComponentInChildren<Enemy>();
                if (!Edible(e)) continue;
                Vector3 c = PreyPos(e);
                float dist = Vector3.Distance(Feet, c);
                if (dist >= bd) continue;
                if (dist > 3f && Physics.Linecast(EyePos, c + Vector3.up * 0.5f, SemiFunc.LayerMaskGetVisionObstruct(), QueryTriggerInteraction.Ignore))
                    continue;
                best = e;
                bd = dist;
            }
            return best;
        }

        private static Vector3 PreyPos(Enemy e) =>
            e.CenterTransform != null ? e.CenterTransform.position : e.transform.position;

        private void UpdateHunting()
        {
            PlayerAvatar seen = ClosestVisible(Cfg.SightRange.Value, 0.1f);
            if (ValidTarget(seen))
            {
                _prey = null;
                Halt();
                GoState(Staring, seen);
                return;
            }
            if (!Edible(_prey) || StateTime > 25f)
            {
                _prey = null;
                BackToRoaming();
                return;
            }
            Vector3 c = PreyPos(_prey);
            if (FlatDist(Feet, c) <= 1.3f * Scale / 1.33f + 0.8f && Mathf.Abs(Feet.y - c.y) < 2.5f)
            {
                Halt();
                FaceTowards(c, 9999f);
                try
                {
                    _prey.Freeze(EatMonsterTime + 1f);
                }
                catch (System.Exception e)
                {
                    MonsterFactory.LogOnce("freeze", "Freeze prey: " + e.Message);
                }
                if (_prey.EnemyParent != null) _prey.EnemyParent.SpawnedTimerPause(EatMonsterTime + 2f);
                GoState(EatingMonster);
                SendEvent(EvEatMonster, Net.Id(_prey));
                return;
            }
            MoveTo(c, Cfg.RunSpeed.Value);
        }

        private void SpawnOffspring()
        {
            int alive = All.Count(m => m is JeongmonsterAI && !m.IsDead);
            if (alive >= Cfg.MaxJeongmonsters.Value)
            {
                Plugin.Log.LogInfo($"Birth skipped: already {alive} Jeongmonsters (MaxJeongmonsters).");
                return;
            }
            Vector3 pos = Pos - NavT.forward * 0.4f;
            MonsterAI baby = MonsterSpawner.Spawn(MonsterKind.Jeong, pos, true);
            if (baby is JeongmonsterAI j) StartCoroutine(MakeNewborn(j));
        }

        /// <summary>(호스트) 새끼가 나타나면 새끼 상태로 (모두에게 알림). 새끼 오브젝트는 아직 꺼져 있을 수 있어서 엄마가 기다림.</summary>
        private static System.Collections.IEnumerator MakeNewborn(JeongmonsterAI baby)
        {
            float until = Time.time + 4f;
            while (baby != null && !baby.isActiveAndEnabled && Time.time < until) yield return null;
            yield return null;
            if (baby != null) baby.GoState(Newborn);
        }

        // ================================================================ 상태 바뀜 / 사건 (모두)

        private const int EvEatValuable = 1, EvEatMonster = 2;

        protected override void OnStateChanged(int oldState, int newState)
        {
            if (oldState == Carrying) ReleaseCarryLocal();
            if (oldState == EatingValuable) EndEatItemLocal();
            if (oldState == EatingMonster) RestorePrey();
            switch (newState)
            {
                case Carrying:
                    _carryScreamed = _carryGiggled = _carryKilled = false;
                    _carryBites = 0;
                    if (IsLocal(Target))
                    {
                        SemiFunc.CameraShake(6f, 0.5f);
                        _wasCarried = true;
                    }
                    break;
                case Newborn:
                    _growStart = Time.time;
                    if (ModelRoot != null) ModelRoot.localScale = Vector3.one * FullScale * 0.12f;
                    break;
                case GivingBirth:
                    _birthSound = false;
                    PlayVoice(MonsterAssets.RandomVoice(), 0.8f, 0.7f, true);  // 끙...
                    break;
                case Hunting:
                case Rushing:
                    PlayVoice(MonsterAssets.RandomVoice(), 1f, Random.Range(0.95f, 1.08f), !VoiceBusy);
                    _nextRushScream = Time.time + Random.Range(2.5f, 4.5f);
                    break;
                case Stalking:
                    if (!_voiceLoop) PlayVoice(MonsterAssets.RandomVoice(), 0.45f, 0.82f, false);
                    break;
                case Staring:
                    _flinch = 0f;
                    break;
            }
        }

        protected override void OnEvent(int ev, int arg, Vector3 v, float f)
        {
            switch (ev)
            {
                case EvEatValuable:
                {
                    PhysGrabObject item = Net.Find<PhysGrabObject>(arg);
                    if (item == null) break;
                    _eatItem = item;
                    _eatItemScale = item.transform.localScale;
                    _nextCrunch = Time.time + 0.9f;
                    if (!_voiceLoop) PlayVoice(MonsterAssets.RandomVoice(), 0.8f, 1.15f, true);
                    break;
                }
                case EvEatMonster:
                {
                    Enemy prey = Net.Find<Enemy>(arg);
                    if (prey == null) break;
                    RestorePrey();
                    _eatPrey = prey;
                    EnemyParent ep = prey.EnemyParent != null ? prey.EnemyParent : prey.GetComponentInParent<EnemyParent>();
                    _eatPreyRoot = ep != null ? ep.transform : prey.transform;
                    _eatPreyScale = _eatPreyRoot.localScale;
                    _eatPreyStartPos = _eatPreyRoot.position;
                    _nextCrunch = Time.time + 0.45f;
                    PlayVoice(MonsterAssets.RandomVoice(), 1f, 1.05f, true);
                    break;
                }
            }
        }

        // ================================================================ 프레임 (모두)

        protected override void UpdateLocal(float dt)
        {
            float now = Time.time;
            UpdateVoiceLoop();
            if (Dead) return;

            // 귀중품 씹기: 점점 작아짐 + 우적우적
            if (_eatItem != null)
            {
                float dur = Mathf.Max(1.5f, Cfg.EatValuableTime.Value);
                float t = StateTime;
                float progress = Mathf.Clamp01((t - 0.8f) / (dur - 1.2f));
                _eatItem.transform.localScale = _eatItemScale * Mathf.Lerp(1f, 0.08f, progress);
                if (t > 0.8f && t < dur - 0.25f && now >= _nextCrunch)
                {
                    PlaySfx(MonsterAssets.RandomCrunch(), 0.9f);
                    _nextCrunch = now + Random.Range(0.32f, 0.55f);
                }
                if (State != EatingValuable) EndEatItemLocal();
            }

            if (State == EatingMonster && _eatPrey != null && StateTime < EatMonsterTime - 0.15f && now >= _nextCrunch)
            {
                PlaySfx(MonsterAssets.RandomCrunch(), 1f);
                _nextCrunch = now + Random.Range(0.28f, 0.45f);
            }

            if (State == GivingBirth && !_birthSound && StateTime >= BirthPop - 0.25f)
            {
                _birthSound = true;
                PlaySfx(MonsterAssets.Birth, 1f, 1f);
                SemiFunc.CameraShakeDistance(Feet, 3f, 0.4f, 3f, 12f);
            }

            if (State == Newborn && ModelRoot != null)
            {
                float k = Mathf.SmoothStep(0.12f, 1f, GrowK);
                ModelRoot.localScale = Vector3.one * FullScale * k;
            }

            if (State == Carrying) UpdateCarryLocal(now);
            UpdateAmbientVoice(now);
        }

        private void EndEatItemLocal()
        {
            if (_eatItem != null && State != EatingValuable)
            {
                // 다 못 먹었으면 (괴물이 죽음 등) 크기를 되돌림
                if (_eatItem.isActiveAndEnabled) _eatItem.transform.localScale = _eatItemScale;
            }
            _eatItem = null;
        }

        private void RestorePrey()
        {
            if (_eatPreyRoot != null)
            {
                _eatPreyRoot.localScale = _eatPreyScale;
            }
            _eatPrey = null;
            _eatPreyRoot = null;
        }

        // ================================================================ 안기 (모두: 피해자 본인 게임에서 몸을 팔 위로 끌어옴)

        private void UpdateCarryLocal(float now)
        {
            float t = StateTime;
            PlayerAvatar p = Target;
            if (!_carryGiggled && t >= CarryGiggle)
            {
                _carryGiggled = true;
                if (!_voiceLoop) PlayVoice(MonsterAssets.RandomVoice(), 0.55f, 0.78f, true);   // 낮고 느린 웃음
            }
            if (!_carryScreamed && t >= CarryScream)
            {
                _carryScreamed = true;
                PlayVoice(MonsterAssets.LoudestVoice, 1f, 1f, true);
                if (IsLocal(p)) SemiFunc.CameraShake(9f, 0.8f);
            }
            if (_carryBites < 3 && t >= CarryBite1 + _carryBites * CarryBiteGap)
            {
                _carryBites++;
                PlaySfx(MonsterAssets.RandomCrunch(), 1f);
                if (IsLocal(p)) SemiFunc.CameraShakeImpact(5f, 0.25f);
            }
            if (!_carryKilled && t >= CarryKill)
            {
                _carryKilled = true;
                if (IsLocal(p) && Alive(p) && p.playerHealth != null) p.playerHealth.Hurt(9999, false, EnemyIndex());
            }
        }

        /// <summary>(피해자 본인 게임) 넘어진(텀블) 몸을 괴물 팔 위로 끌어오고 시선을 괴물 얼굴에 고정</summary>
        private void FixedUpdate()
        {
            if (State != Carrying || Dead || _carryKilled) return;
            PlayerAvatar p = Target;
            if (!IsLocal(p) || !Alive(p) || p.tumble == null || ModelRoot == null) return;
            try
            {
                PlayerTumble tumble = p.tumble;
                if (!p.isTumbling) tumble.TumbleRequest(true, false);
                tumble.TumbleOverrideTime(1f);
                Rigidbody rb = tumble.rb;
                if (rb != null)
                {
                    float t = StateTime;
                    float bite = t >= CarryBite1 - 0.35f ? Mathf.Clamp01((t - (CarryBite1 - 0.35f)) / 0.35f) : 0f;
                    Vector3 head = ModelRoot.TransformPoint(Vector3.Lerp(CarryHeadStare, CarryHeadBite, bite));
                    Vector3 target = head - Vector3.up * 0.25f;
                    Vector3 to = target - rb.position;
                    float grab = Mathf.Clamp01(t / CarryGrab);
                    rb.velocity = to * Mathf.Lerp(4f, 16f, grab);
                    rb.angularVelocity *= 0.3f;
                }
                if (CameraAim.Instance != null) CameraAim.Instance.AimTargetSet(FacePoint(), 0.2f, 6f, gameObject, 95);
            }
            catch (System.Exception e)
            {
                MonsterFactory.LogOnce("carry", "Carry follow failed: " + e.Message);
            }
        }

        private void ReleaseCarryLocal()
        {
            if (!_wasCarried) return;
            _wasCarried = false;
            // 잡아먹히기 전에 풀려남: 그냥 바닥으로 떨어짐 (넘어진 상태에서 일어나면 됨)
        }

        /// <summary>괴물 얼굴 정면 (월드)</summary>
        internal Vector3 FacePoint() => _head != null ? _head.TransformPoint(new Vector3(0f, 0.012f, 0.1f)) : EyePos;

        // ================================================================ 소리

        private void StartVoiceLoop()
        {
            AudioClip clip = MonsterAssets.Scream;
            if (Voice == null || clip == null) return;
            Voice.clip = clip;
            Voice.loop = true;
            Voice.pitch = 1f;
            Voice.volume = 1f;
            Voice.Play();
            Voice.time = Random.Range(0f, clip.length * 0.9f);
            _voiceLoop = true;
        }

        private void StopVoiceLoop()
        {
            if (!_voiceLoop || Voice == null) return;
            _voiceLoop = false;
            Voice.loop = false;
            Voice.Stop();
        }

        private void UpdateVoiceLoop()
        {
            if (!_voiceLoop || Voice == null) return;
            if (!Voice.isPlaying) Voice.Play();
            float target = VoiceBusy ? 0.3f : 1f;   // 순간 비명이 잘 들리게
            Voice.volume = Mathf.MoveTowards(Voice.volume, target, 3f * Time.deltaTime);
            if (Stunned) Voice.pitch = 0.8f;
            else if (State == Newborn) Voice.pitch = Mathf.Lerp(1.9f, 1f, GrowK);   // 새끼 목소리 -> 점점 굵어짐
            else Voice.pitch = 1f;
        }

        private void UpdateAmbientVoice(float now)
        {
            if (Stunned || _voiceLoop) return;
            if (State == Rushing && now >= _nextRushScream)
            {
                PlayVoice(MonsterAssets.RandomVoice(), 1f, Random.Range(0.95f, 1.1f), false);
                _nextRushScream = now + Random.Range(2.5f, 5f);
            }
            else if ((State == Roaming || State == Stalking || State == Fed) && now >= _nextAmbientVoice)
            {
                PlayVoice(MonsterAssets.RandomVoice(), State == Roaming ? 0.3f : 0.5f, Random.Range(0.78f, 0.92f), false);
                _nextAmbientVoice = now + Random.Range(10f, 22f);
            }
        }
    }
}
