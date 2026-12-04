using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongHouse
{
    /// <summary>
    /// Jeongmonster, the one who owns the house. Same rules as the mods:
    ///  - holding something: it screams and runs at you, 20 damage, knocks you over, rips the item out of your hands
    ///    and eats it in front of you (a key item comes back up later, spat out on its bed).
    ///  - empty hands: it walks after you without stopping; if it reaches you it lifts you like a bride,
    ///    stares into your face, screams and eats you (the day ends).
    ///  - it hears everything; it searches hiding places it saw you get into.
    ///  - from the second day it hunts the rats in the basement; after a meal it squats and gives birth,
    ///    and the baby grows to full size in three seconds.
    /// It cannot be killed: a hit staggers it, a head shot drops it for a while.
    /// </summary>
    internal partial class Jeong : Monster
    {
        internal const int Roaming = 0, Staring = 1, Stalking = 2, Rushing = 3, EatingValuable = 4, Carrying = 5, Fed = 6,
            Newborn = 7, GivingBirth = 8, Hunting = 9, EatingMonster = 10, Investigating = 11, Searching = 12;

        internal const float CarryGrab = 0.45f, CarryGiggle = 1.1f, CarryScream = 3.0f, CarryBite1 = 4.35f, CarryBiteGap = 0.45f,
            CarryKill = 5.7f, CarryEnd = 7.2f, EatMonsterTime = 2.6f, BirthPop = 1.7f, BirthEnd = 3.0f, GrowTime = 3f;
        private static readonly Vector3 CarryHeadStare = new Vector3(0f, 1.05f, 0.45f);

        public static int Count => Monster.All.FindAll(m => m is Jeong && !m.Dead).Count;
        public static int MaxJeongs = 3;

        private Transform _eatPreyRoot;
        private Vector3 _eatPreyScale = Vector3.one;
        private Rat _prey;
        private Item _stolen;
        private float _lostSight, _fedUntil, _nextHunt, _bornScaleFrom = 0.3f;
        private bool _carryKilled, _voiceLoop;
        private Vector3 _carryFrom;
        private float GrowK => State == Newborn ? Mathf.Clamp01(StateTime / GrowTime) : 1f;

        public override bool IsHunting => State == Staring || State == Stalking || State == Rushing || State == Carrying;
        protected override bool Busy => State == EatingValuable || State == Carrying || State == EatingMonster || State == GivingBirth || State == Newborn;
        /// <summary>It hears everything: it keeps after you a good while round corners.</summary>
        protected override float TrackMemory => 5f;
        protected override float SearchSpeed => 2.1f;
        protected override float ExtractSpeed => 4.6f;

        protected override void OnBuilt()
        {
            MaxHealth = Health = 160f;
            Storeys = "GU";
            Agent.avoidancePriority = 30;   // the others make way for the owner
            Voice.loop = true;
            Voice.clip = Sounds.Scream;
            Voice.volume = 0.55f;
            Voice.maxDistance = 26f;
            _nextHunt = Time.time + Random.Range(60f, 120f);
        }

        /// <summary>The owner takes every staircase: it hunts the rats in the basement and follows you down.</summary>
        protected override int AreaMask() => UnityEngine.AI.NavMesh.AllAreas;

        protected override void OnDayReset()
        {
            _stolen = null;
            _prey = null;
            _lostSight = 0f;
            _carryKilled = false;
            StartVoiceLoop();
        }

        // ================================================================ thinking

        protected override void Think(float dt)
        {
            Player p = P;
            if (Stunned)
            {
                Halt();
                if (State == Carrying && StateTime < CarryKill) ReleaseCarry();
                return;
            }
            switch (State)
            {
                case Roaming:
                case Investigating:
                case Searching:
                    Patrol(p, dt);
                    break;
                case Fed:
                    Roam(1.3f);
                    if (Time.time >= _fedUntil) GoState(Roaming);
                    break;
                case Staring:
                    Halt();
                    if (!Alive(p)) { GoState(Roaming); break; }
                    FaceTowards(p.transform.position, 400f);
                    if (StateTime >= 0.9f) Chase(p);
                    break;
                case Stalking:
                case Rushing:
                    ChaseTick(p, dt);
                    break;
                case EatingValuable:
                    Halt();
                    if (Alive(Target)) FaceTowards(Target.transform.position, 120f);
                    if (StateTime >= 4.5f) FinishStolenMeal();
                    break;
                case Carrying:
                    Halt();
                    if (P == null || P.CarriedBy != this)
                    {
                        // you got away (it was hit): it comes straight back for you
                        Alert(P);
                        GoState(Alive(P) ? Staring : Roaming, P);
                    }
                    break;
                case Hunting:
                    HuntTick(dt);
                    break;
                case EatingMonster:
                    Halt();
                    if (StateTime >= EatMonsterTime)
                    {
                        if (_prey != null) Destroy(_prey.gameObject);
                        _prey = null;
                        _eatPreyRoot = null;
                        if (Count < MaxJeongs && Game.I.Day >= 2) GoState(GivingBirth);
                        else BackToRoaming(true);
                    }
                    break;
                case GivingBirth:
                    Halt();
                    if (StateTime >= BirthPop && !_born)
                    {
                        _born = true;
                        PlayVoice(Sounds.Birth, 1f, 1f, true);
                        Game.I.SpawnBabyJeong(Feet - Forward * 0.5f, transform.eulerAngles.y + 180f);
                    }
                    if (StateTime >= BirthEnd) BackToRoaming(true);
                    break;
                case Newborn:
                    Halt();
                    ModelRoot.localScale = Vector3.one * FullScale * Mathf.Lerp(_bornScaleFrom, 1f, Mathf.SmoothStep(0f, 1f, GrowK));
                    if (Voice != null) Voice.pitch = Mathf.Lerp(1.8f, 1f, GrowK);
                    if (StateTime >= GrowTime) GoState(Roaming);
                    break;
            }
        }

        protected override void Ambient() => VoiceTick();

        private bool _born;

        protected override void OnStateChanged(int oldState, int newState)
        {
            if (newState == GivingBirth) _born = false;
            if (newState == Rushing) PlayVoice(Sounds.LoudestVoice ?? Sounds.RandomVoice(), 1f, Random.Range(1.0f, 1.12f), true);
            if (newState == Staring) PlayVoice(Sounds.RandomVoice(), 0.9f, Random.Range(0.85f, 0.95f), true);
            if (newState == Carrying)
            {
                _carryKilled = false;
                PlaySfx("grab", 1f);
            }
            if (oldState == Carrying && newState != Carrying) ReleaseCarry();
            if (newState == Roaming || newState == Fed) StopRoam();
        }

        private void BackToRoaming(bool fed = false)
        {
            StopRoam();
            if (fed)
            {
                _fedUntil = Time.time + 15f;
                GoState(Fed);
            }
            else GoState(Roaming);
        }

        private void Patrol(Player p, float dt)
        {
            if (Alive(p) && CanSee(p, 15f, 0.05f))
            {
                Halt();
                GoState(Staring, p);
                return;
            }
            // idle: go and hunt rats now and then (only once the days pass)
            if (State == Roaming && !IsSearching && Game.I.Day >= 2 && Time.time >= _nextHunt && Count < MaxJeongs)
            {
                _nextHunt = Time.time + Random.Range(70f, 140f);
                _prey = Rat.Nearest(Pos, 60f);
                if (_prey != null)
                {
                    GoState(Hunting);
                    return;
                }
            }
            // Investigating = it lost you or heard something: it walks the search, then goes back to its rounds
            Roam(1.7f);
            if (State != Roaming && !IsSearching) GoState(Roaming);
        }

        protected override void OnNoise(Vector3 pos, float radius, NoiseKind kind)
        {
            if (State == Roaming || State == Investigating || State == Searching || (State == Fed && radius > 12f))
            {
                if (!CanWalk(pos)) return;
                Investigate(pos);
                if (State == Fed) GoState(Investigating);
            }
            else if ((State == Stalking || State == Rushing) && SinceSeen > TrackMemory && CanWalk(pos))
            {
                _trackPos = pos;   // it follows your footsteps
            }
        }

        private void Chase(Player p)
        {
            bool holding = p.Held != null;
            int want = holding ? Rushing : Stalking;
            if (State != want || Target != p) GoState(want, p);
        }

        private void ChaseTick(Player p, float dt)
        {
            if (!Alive(Target))
            {
                BackToRoaming();
                return;
            }
            Player t = Target;
            if (t.Hidden)
            {
                // it did not see where you went (if it had, it would be on its way to drag you out)
                LoseTrail();
                return;
            }
            bool sees = Track(t, 22f);
            _lostSight = sees ? 0f : _lostSight + dt;
            if (_lostSight > 14f || !sees && SinceSeen > TrackMemory && FlatDist(Pos, _trackPos) < 1f)
            {
                LoseTrail();
                return;
            }
            // switch walk <-> run when the player picks something up or puts it down
            Chase(t);
            MoveTo(_trackPos, State == Rushing ? 5.6f : 2.05f, State == Rushing ? 22f : 10f);
            bool close = CanReach(t, 1.05f);
            if (close && (t.State == Player.Mode.Normal || t.State == Player.Mode.Knocked && t.Held == null))
            {
                if (t.Held != null) StealFrom(t);
                else BeginCarry(t);
            }
        }

        /// <summary>Lost you: it searches where it last knew you were, then goes back to its rounds.</summary>
        private void LoseTrail()
        {
            _lostSight = 0f;
            BeginSearch(_trackPos, 3, 5.5f, true);
            GoState(Investigating);
        }

        protected override void OnDiscover(HideSpot spot) => GoState(Rushing, P);

        protected override void OnExtract(Player p, HideSpot spot)
        {
            Vector3 away = p.transform.position - Pos;
            away.y = 0f;
            if (p.Held != null) p.ForceDrop(away.normalized * 1.5f + Vector3.up);
            BeginCarry(p);
        }

        // ================================================================ stealing

        private void StealFrom(Player p)
        {
            Vector3 push = p.transform.position - Pos;
            push.y = 0f;
            push = push.sqrMagnitude > 0.001f ? push.normalized : -p.transform.forward;
            Item it = p.Snatch();
            p.Hurt(20f, Pos, "jeong", this);
            if (p.State != Player.Mode.Out) p.Knock(push * 4f);
            _stolen = it;
            if (it != null)
            {
                it.transform.SetParent(_handR != null ? _handR : ModelRoot, false);
                it.transform.localPosition = new Vector3(0f, -0.08f, 0.05f) / Scale;
                it.transform.localScale = Vector3.one / Mathf.Max(0.1f, ModelRoot.localScale.x);
            }
            GoState(EatingValuable, p);
        }

        private void FinishStolenMeal()
        {
            if (_stolen != null)
            {
                Item it = _stolen;
                _stolen = null;
                it.transform.localScale = Vector3.one;
                it.Swallow();
                if (it.IsKey) Game.I.SpitLater(it, 25f);
                else it.Broken = true;
            }
            BackToRoaming(true);
        }

        // ================================================================ the carry

        private void BeginCarry(Player p)
        {
            if (p.State == Player.Mode.Carried) return;
            Halt();
            FaceTowards(p.transform.position, 9999f);
            _carryFrom = p.Cam.transform.position;
            p.CarriedBy = this;
            p.State = Player.Mode.Carried;
            p.CC.enabled = false;
            p.Flashlight.enabled = false;
            GoState(Carrying, p);
            Game.I.OnCarryStarted(this);
        }

        private void ReleaseCarry()
        {
            Player p = P;
            if (p != null && p.CarriedBy == this && !_carryKilled)
            {
                p.CarriedBy = null;
                p.ResetForDay();
                p.Health = Mathf.Min(p.Health, 60f);
                Vector3 spot = DropSpot(out Vector3 dir);
                p.Teleport(spot, Quaternion.LookRotation(-dir).eulerAngles.y);
                p.State = Player.Mode.Normal;
                p.Knock(dir * 2f);
            }
        }

        /// <summary>Where it drops you: in front of it if there is room, else beside or behind it - never into a wall or through a door.</summary>
        private Vector3 DropSpot(out Vector3 dir)
        {
            Vector3 chest = Pos + Vector3.up * 0.9f;
            foreach (float a in new[] { 0f, 55f, -55f, 110f, -110f, 180f })
            {
                dir = Quaternion.Euler(0f, a, 0f) * Forward;
                dir.y = 0f;
                dir.Normalize();
                if (Physics.SphereCast(chest, 0.28f, dir, out _, 1.0f, Layers.Solid, QueryTriggerInteraction.Ignore)) continue;
                Vector3 spot = Pos + dir * 0.9f;
                if (ShutDoorBetween(Pos, spot)) continue;
                if (UnityEngine.AI.NavMesh.SamplePosition(spot, out UnityEngine.AI.NavMeshHit h, 0.5f, UnityEngine.AI.NavMesh.AllAreas)) spot = h.position;
                return spot;
            }
            dir = Forward;
            return Pos;   // no room anywhere: at its feet
        }

        /// <summary>Where the carried player's eyes are: in its arms, in front of its chest.</summary>
        private Vector3 CarryEye()
        {
            float lean = Mathf.Clamp01(StateTime / CarryGrab);
            Vector3 local = new Vector3(-0.12f, 1.12f, 0.42f);
            return Vector3.Lerp(_carryFrom, transform.TransformPoint(local), Mathf.SmoothStep(0f, 1f, lean));
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            if (State != Carrying || Dead) return;
            Player p = P;
            if (p == null || p.CarriedBy != this) return;
            float t = StateTime;
            Vector3 eye = CarryEye();
            Vector3 face = _head != null ? _head.position + _head.up * 0.05f : HeadPos;
            // each bite yanks you into its face
            float lurch = 0f;
            for (int b = 0; b < 3; b++)
            {
                float tb = CarryBite1 + b * CarryBiteGap;
                if (t >= tb) lurch += Mathf.Exp(-(t - tb) * 9f) * (1f - Mathf.Exp(-(t - tb) * 60f));
            }
            lurch = Mathf.Clamp01(lurch);
            eye = Vector3.Lerp(eye, face, lurch * 0.25f) + Random.insideUnitSphere * (0.012f * lurch);
            if (t >= CarryScream && t < CarryBite1 - 0.3f) eye += Random.insideUnitSphere * 0.007f;   // its scream shakes you
            Quaternion look = Quaternion.LookRotation(face - eye, transform.up);
            float struggle = t < CarryKill ? 0.6f : 0f;
            look *= Quaternion.Euler(Mathf.Sin(Time.time * 17f) * struggle + lurch * 8f, Mathf.Sin(Time.time * 13f) * struggle, 0f);
            if (t >= CarryKill)
            {
                // it is over: the head lolls back and to the side, the eyes drift off its face
                float k = Mathf.SmoothStep(0f, 1f, (t - CarryKill) / 1.6f);
                look *= Quaternion.Euler(-34f * k, 12f * k, 38f * k);
                eye += Vector3.down * (0.12f * k);
            }
            p.transform.position = eye - Vector3.up * 1.6f;
            p.SetCamera(eye, look);
            if (!_carryKilled && t >= CarryBite1)
            {
                float bt = t - CarryBite1;
                int bite = Mathf.FloorToInt(bt / CarryBiteGap);
                if (bite >= 0 && bite < 3 && bt - bite * CarryBiteGap < Time.deltaTime * 1.5f)
                {
                    PlaySfx(Sounds.RandomCrunch(), 1f, Random.Range(0.9f, 1.1f));
                    JeongHouse.Sfx.Play2D("hurt", 0.55f, Random.Range(0.85f, 1f));
                    p.FlashHurt();
                }
            }
            if (!_carryKilled && t >= CarryKill)
            {
                _carryKilled = true;
                Game.I.Caught("eaten", this);
            }
            if (t >= CarryScream && t < CarryScream + Time.deltaTime * 1.5f) PlayVoice(Sounds.LoudestVoice, 1f, 1f, true);
        }

        // ================================================================ rats, babies

        private void HuntTick(float dt)
        {
            Player p = P;
            if (Alive(p) && CanSee(p, 12f, 0.2f))
            {
                _prey = null;
                GoState(Staring, p);
                return;
            }
            if (_prey == null || StateTime > 45f)
            {
                BackToRoaming();
                return;
            }
            MoveTo(_prey.transform.position, 3.4f);
            if (FlatDist(Pos, _prey.transform.position) < 0.9f && Mathf.Abs(_prey.transform.position.y - Pos.y) < 1f)
            {
                _prey.Caught(_handR != null ? _handR : ModelRoot);
                _eatPreyRoot = _prey.transform;
                _eatPreyScale = _prey.transform.localScale;
                GoState(EatingMonster);
                PlaySfx(Sounds.RandomCrunch(), 1f);
            }
        }

        public void BecomeNewborn()
        {
            _bornScaleFrom = 0.3f;
            ModelRoot.localScale = Vector3.one * FullScale * _bornScaleFrom;
            GoState(Newborn);
            PlayVoice(Sounds.RandomVoice(), 1f, 1.8f, true);
        }

        // ================================================================ damage (it cannot die)

        protected override void OnArrow(bool head, Vector3 dir)
        {
            if (head)
            {
                Stun(18f);
                PlayVoice(Sounds.LoudestVoice, 1f, 0.7f, true);
            }
            else
            {
                Stun(1.2f);
                PlayVoice(Sounds.RandomVoice(), 1f, 1.2f, true);
            }
            if (State == Carrying) ReleaseCarry();
            if (State == EatingValuable) FinishStolenMeal();
            if (Alive(P) && !IsHunting && State != Carrying && !Extracting)
            {
                Alert(P);
                GoState(Staring, P);
            }
        }

        /// <summary>
        /// A shotgun blast: it cannot die, but it is thrown back and goes down. It crumples to the floor and stays
        /// down for a good while (longer when the blast took its head), then gets up and comes for you.
        /// </summary>
        protected override void OnBlast(int pellets, int headPellets, float damage, Vector3 dir)
        {
            Shove(dir, 2f + pellets * 0.35f);
            bool hard = headPellets >= 2 || pellets >= 6;
            Stun(hard ? 14f : 7f);
            PlayVoice(Sounds.LoudestVoice ?? Sounds.RandomVoice(), 1f, hard ? 0.7f : 0.82f, true);
            if (State == Carrying) ReleaseCarry();
            if (State == EatingValuable) FinishStolenMeal();
            if (Alive(P) && !IsHunting && State != Carrying && !Extracting)
            {
                Alert(P);
                GoState(Staring, P);
            }
        }

        /// <summary>The hammer: it cannot die; it reels (longer on the head) and lets go of you.</summary>
        protected override void OnMelee(bool head, Vector3 dir)
        {
            Shove(dir, 1.2f);
            Stun(head ? 2.5f : 0.8f);
            PlayVoice(Sounds.RandomVoice(), 0.9f, Random.Range(1.15f, 1.3f), true);
            if (State == Carrying) ReleaseCarry();
            if (Alive(P) && State != EatingValuable && State != Carrying && State != Newborn && !Extracting)
            {
                Alert(P);
                GoState(Staring, P);
            }
        }

        protected override void OnItemHit(Item it, Vector3 relVel, bool head)
        {
            Stun(head ? 2.5f : 0.8f);
            PlayVoice(Sounds.RandomVoice(), 0.9f, Random.Range(1.15f, 1.3f), true);
            if (State == Carrying) ReleaseCarry();
            if (Alive(P) && State != EatingValuable && State != Carrying && State != Newborn && !Extracting)
            {
                Alert(P);
                GoState(Staring, P);
            }
        }

        // ================================================================ voice

        private void StartVoiceLoop()
        {
            if (Voice == null || Voice.clip == null) return;
            Voice.loop = true;
            if (!Voice.isPlaying) Voice.Play();
            _voiceLoop = true;
        }

        private void VoiceTick()
        {
            if (Voice == null) return;
            if (!_voiceLoop) StartVoiceLoop();
            float target = VoiceBusy ? 0.2f : (IsHunting ? 0.8f : 0.5f);
            Voice.volume = Mathf.MoveTowards(Voice.volume, target, Time.deltaTime);
            if (Stunned) Voice.pitch = 0.8f;
            else if (State != Newborn) Voice.pitch = 1f;
        }

        protected override void OnDeath()
        {
            if (Voice != null) Voice.Stop();
        }
    }
}
