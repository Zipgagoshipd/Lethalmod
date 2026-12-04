using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongHouse
{
    /// <summary>
    /// Pigmonster: lives in the dining room and kitchen. It grunts nonstop (its sound, two seconds, again).
    /// It eats whatever lies on the floor (and the meat you throw it); every meal makes it bigger and tougher.
    /// When it sees you it waddles after you; close and with a clear path it snorts, paws the floor and
    /// charges belly-first (40 damage, knocks you over); after a charge it has to catch its breath.
    /// Walking into it costs 10. It swallowed the padlock key: everything it ate comes back out when it dies.
    /// </summary>
    internal partial class Pig : Monster
    {
        internal const int Roaming = 0, Chasing = 1, Charging = 2, Recovering = 3, GoingToFood = 4, Eating = 5;
        private const float PickupAt = 0.6f, Windup = 0.9f, EatTime = 3.5f, ChargeSpeed = 8.5f, ChargeTime = 1.15f, ChargeRange = 8f;

        public readonly List<Item> Stomach = new List<Item>();
        private Item _food, _eatItem;
        private Vector3 _eatItemScale;
        private Transform _itemHold;
        private Vector3 _chargeEnd;
        private float _nextCharge, _lostSight, _nextVoiceAt, _nextCrunch, _burpAt = -100f, _nextBump, _nextFoodScan;
        private bool _slammed;
        private int _meals;
        private float _sizeK = 1f;

        public override bool IsHunting => State == Chasing || State == Charging;
        protected override float TurnRate => State == Charging ? 120f : 200f;
        protected override bool Busy => State == Eating;
        protected override float SearchSpeed => 1.7f;
        protected override float ExtractSpeed => 2.8f;

        protected override void OnBuilt()
        {
            MaxHealth = Health = 300f;
            Storeys = "G";
            Agent.radius = 0.45f;
            Body.radius = 0.45f;
            _itemHold = new GameObject("ItemHold").transform;
            _itemHold.SetParent(_handR != null ? _handR : ModelRoot, false);
            _itemHold.localPosition = new Vector3(-0.02f, -0.08f, 0.05f);
            _snack = Props.GnawedBone(_itemHold);
        }

        private Transform _snack;

        /// <summary>Puts an item in its stomach from the start (the padlock key).</summary>
        public void FeedAtStart(Item it)
        {
            it.Swallow();
            Stomach.Add(it);
        }

        protected override void OnDayReset()
        {
            _food = null;
            _eatItem = null;
        }

        protected override void Ambient() => VoiceTick();

        /// <summary>Heavy: a shove only tips it back onto its rump, and not for long.</summary>
        protected override float KnockDownTime => 1.8f;
        protected override float FallAngle => 62f;

        protected override void Think(float dt)
        {
            Player p = P;
            if (Stunned)
            {
                Halt();
                return;
            }
            float now = Time.time;
            switch (State)
            {
                case Roaming:
                    if (Alive(p) && CanSee(p, 14f, 0.1f) && CanWalk(p.transform.position))
                    {
                        GoState(Chasing, p);
                        break;
                    }
                    if (now >= _nextFoodScan)
                    {
                        _nextFoodScan = now + 0.7f;
                        _food = FindFood(12f);
                        if (_food != null)
                        {
                            GoState(GoingToFood);
                            break;
                        }
                    }
                    Roam(1.4f);
                    break;
                case GoingToFood:
                    if (_food == null || !_food.Loose)
                    {
                        GoState(Roaming);
                        break;
                    }
                    MoveTo(_food.transform.position, 2.0f);
                    if (FlatDist(Pos, _food.transform.position) < 0.9f)
                    {
                        Halt();
                        _eatItem = _food;
                        _eatItemScale = _food.transform.localScale;
                        GoState(Eating);
                    }
                    else if (StateTime > 15f) GoState(Roaming);
                    break;
                case Eating:
                    Halt();
                    if (_eatItem != null && StateTime >= PickupAt && _eatItem.Loose)
                    {
                        _eatItem.Rb.isKinematic = true;
                        _eatItem.transform.SetParent(_itemHold, true);
                        _eatItem.transform.localPosition = Vector3.Lerp(_eatItem.transform.localPosition, Vector3.zero, 0.3f);
                    }
                    if (_eatItem != null && StateTime > PickupAt)
                    {
                        float k = Mathf.Clamp01((StateTime - PickupAt) / (EatTime - PickupAt));
                        _eatItem.transform.localScale = _eatItemScale * Mathf.Lerp(1f, 0.1f, k);
                        if (now >= _nextCrunch)
                        {
                            _nextCrunch = now + Random.Range(0.35f, 0.6f);
                            PlaySfx(Sounds.RandomCrunch(), 0.9f);
                        }
                    }
                    if (StateTime >= EatTime) FinishMeal();
                    break;
                case Chasing:
                    ChaseTick(p, dt);
                    break;
                case Charging:
                    ChargeTick(now);
                    break;
                case Recovering:
                    Halt();
                    if (StateTime >= 2.4f) GoState(Alive(Target) ? Chasing : Roaming, Target);
                    break;
            }
            Bump(p, now);
        }

        private Item FindFood(float range)
        {
            Item best = null;
            float bd = range;
            foreach (Item it in Game.I.Level.Items)
            {
                if (it == null || !it.Loose || it.Rb == null || it.Rb.isKinematic) continue;
                // not arrows, and not what you need to get out or to fight (keys, hammer, bow, shotgun, shells)
                if (it.Kind == "arrow" || it.Kind == "shells" || it.IsKey) continue;
                Vector3 ip = it.transform.position;
                if (!SameStorey(ip)) continue;
                // only things lying on the floor (or the meat on the table)
                float above = ip.y - Pos.y;
                if (above > 0.5f && !(it.Food && above < 1f)) continue;
                if (!ClearLine(SightEye, ip + Vector3.up * 0.05f)) continue;
                float d = Vector3.Distance(ip, Pos) * (it.Food ? 0.5f : 1f);
                if (d < bd)
                {
                    bd = d;
                    best = it;
                }
            }
            return best;
        }

        protected override void OnNoise(Vector3 pos, float radius, NoiseKind kind)
        {
            if (kind == NoiseKind.Food && (State == Roaming || State == GoingToFood) && SameStorey(pos))
            {
                _nextFoodScan = 0f;
                StopRoam();
                if (State == Roaming) Investigate(pos);
            }
            else if (State == Roaming && CanWalk(pos)) Investigate(pos);
            else if (State == Chasing && SinceSeen > TrackMemory && CanWalk(pos)) _trackPos = pos;
        }

        private void FinishMeal()
        {
            if (_eatItem != null)
            {
                _eatItem.transform.localScale = _eatItemScale;
                _eatItem.Swallow();
                Stomach.Add(_eatItem);
                _eatItem = null;
                _meals++;
                _sizeK = Mathf.Min(1.4f, 1f + 0.06f * _meals);
                MaxHealth += 20f;
                Health += 20f;
                _burpAt = Time.time + 0.25f;
                PlaySfx("burp", 1f);
            }
            _food = null;
            GoState(Roaming);
        }

        private void ChaseTick(Player p, float dt)
        {
            if (!Alive(Target))
            {
                GoState(Roaming);
                return;
            }
            if (Target.Hidden)
            {
                LoseTrail();
                return;
            }
            Vector3 tp = Target.transform.position;
            bool sees = Track(Target, 18f);
            _lostSight = sees ? 0f : _lostSight + dt;
            if (_lostSight > 12f || !sees && SinceSeen > TrackMemory && FlatDist(Pos, _trackPos) < 1.2f || !CanWalk(_trackPos))
            {
                LoseTrail();
                return;
            }
            MoveTo(_trackPos, 1.9f);
            float dist = FlatDist(Pos, tp);
            if (sees && Time.time >= _nextCharge && dist >= 2.2f && dist <= ChargeRange && Mathf.Abs(tp.y - Pos.y) < 1.2f &&
                !ShutDoorBetween(Pos, tp) &&
                !Physics.SphereCast(SightEye, 0.3f, (tp - Pos).normalized, out _, dist - 0.6f, Layers.Solid, QueryTriggerInteraction.Ignore))
            {
                Halt();
                GoState(Charging, Target);
                PlaySfx(Sounds.PigSnort, 1f);
            }
        }

        /// <summary>Lost you: it snuffles around where it last knew you were, then goes back to its rounds.</summary>
        private void LoseTrail()
        {
            _lostSight = 0f;
            BeginSearch(CanWalk(_trackPos) ? _trackPos : _lastSeenPos, 2, 4.5f, true);
            GoState(Roaming);
        }

        protected override void OnDiscover(HideSpot spot) => GoState(Chasing, P);

        protected override void OnExtract(Player p, HideSpot spot)
        {
            PlaySfx(Sounds.PigSlam, 1f);
            Game.I.Caught("found", this);
        }

        private void ChargeTick(float now)
        {
            Player t = Target;
            if (StateTime < Windup)
            {
                Halt();
                if (Alive(t)) FaceTowards(t.transform.position, 220f);
                _slammed = false;
                return;
            }
            if (StateTime - Time.deltaTime < Windup)
            {
                Vector3 dir = Forward;
                float len = ChargeSpeed * ChargeTime + 1f;
                _chargeEnd = Pos + dir * len;
                if (UnityEngine.AI.NavMesh.Raycast(Pos, _chargeEnd, out UnityEngine.AI.NavMeshHit hit, UnityEngine.AI.NavMesh.AllAreas)) _chargeEnd = hit.position;
                // a shut door on the way ends the charge in front of it (doors are not in the nav mesh)
                foreach (Door d in Game.I.Level.Doors)
                    if (d != null && d.Blocks && d.Crossing(Pos, _chargeEnd, out float tc))
                    {
                        float stop = Mathf.Max(0f, tc * Vector3.Distance(Pos, _chargeEnd) - (BodyRadius + 0.3f));
                        _chargeEnd = Pos + (_chargeEnd - Pos).normalized * stop;
                    }
            }
            MoveTo(_chargeEnd, ChargeSpeed, 90f);
            if (!_slammed && Alive(t) && CanReach(t, 1.25f) && !t.Hidden)
            {
                _slammed = true;
                Vector3 push = t.transform.position - Pos;
                push.y = 0f;
                push = push.normalized;
                PlaySfx(Sounds.PigSlam, 1f);
                t.Hurt(40f, Pos, "pig", this);
                if (t.State != Player.Mode.Out) t.Knock(push * 6f, 1.8f);
            }
            float rushT = StateTime - Windup;
            if (rushT >= ChargeTime || FlatDist(Pos, _chargeEnd) < 0.7f)
            {
                Halt();
                _nextCharge = now + 4f;
                GoState(Recovering, Target);
            }
        }

        private void Bump(Player p, float now)
        {
            if (!Alive(p) || p.State != Player.Mode.Normal || now < _nextBump || State == Charging) return;
            if (CanReach(p, 0.85f))
            {
                _nextBump = now + 1.5f;
                Vector3 push = p.transform.position - Pos;
                push.y = 0f;
                p.Hurt(10f, Pos, "pig", this);
                if (p.State != Player.Mode.Out) p.Knock(push.normalized * 2.5f, 0.9f);
                PlaySfx(Sounds.PigSlam, 0.6f, 1.2f);
            }
        }

        /// <summary>A shotgun blast hurts it in proportion to its size: two close shots, however much it has eaten.</summary>
        protected override void OnBlast(int pellets, int headPellets, float damage, Vector3 dir) =>
            base.OnBlast(pellets, headPellets, damage * Mathf.Max(1f, MaxHealth / 300f), dir);

        protected override void OnHurt(Vector3 dir)
        {
            if ((State == Roaming || State == GoingToFood) && Alive(P) && !Extracting)
            {
                Alert(P);
                GoState(Chasing, P);
            }
        }

        protected override void OnDeath()
        {
            if (Voice != null)
            {
                Voice.Stop();
                if (Sounds.PigVoice != null)
                {
                    Voice.pitch = 0.6f;
                    Voice.PlayOneShot(Sounds.PigVoice, 1f);
                }
            }
            if (_eatItem != null)
            {
                _eatItem.transform.localScale = _eatItemScale;
                Stomach.Add(_eatItem);
                _eatItem.Swallow();
                _eatItem = null;
            }
            // everything it ate comes back out
            int i = 0;
            foreach (Item it in Stomach)
            {
                if (it == null) continue;
                Vector3 pos = Feet + Vector3.up * (0.9f + i * 0.1f) + Forward * 0.4f;
                it.SpitOut(pos, new Vector3(Random.Range(-1.5f, 1.5f), 2.5f, Random.Range(-1.5f, 1.5f)) + Forward * 1.5f);
                i++;
            }
            Stomach.Clear();
            PlaySfx("splat", 1f, 0.8f);
            Body.enabled = false;
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            // gnawing a bone whenever its hands are free
            if (_snack != null) _snack.gameObject.SetActive(!Dead && State != Eating && State != Charging);
            if (!Dead && ModelRoot != null)
            {
                float target = FullScale * _sizeK;
                float s = Mathf.MoveTowards(ModelRoot.localScale.x, target, Time.deltaTime * 0.3f);
                ModelRoot.localScale = Vector3.one * s;
            }
        }

        private void VoiceTick()
        {
            if (Dead || Voice == null || Sounds.PigVoice == null) return;
            if (Voice.isPlaying || Time.time < _nextVoiceAt || State == Eating) return;
            Voice.loop = false;
            Voice.clip = Sounds.PigVoice;
            Voice.volume = 1f;
            Voice.pitch = Random.Range(0.95f, 1.05f);
            Voice.Play();
            _nextVoiceAt = Time.time + Sounds.PigVoice.length + 2f;
        }
    }
}
