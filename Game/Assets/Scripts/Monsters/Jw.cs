using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongHouse
{
    /// <summary>
    /// Jwmonster: lives in the basement and never stands up; it scuttles like a spider in jerky bursts.
    /// While someone looks at it, it creeps slowly. The moment nobody looks, it skitters terrifyingly fast,
    /// and within about three metres it pounces. It grabs your ankle (you cannot walk away) and bites three
    /// times (12 each). Hit it and it lets go at once, crawls off, and comes back later.
    /// </summary>
    internal partial class Jw : Monster
    {
        internal const int Roaming = 0, Stalking = 1, Grabbing = 2, Retreating = 3;
        private const float GrabTime = 2.4f, WatchedSpeed = 1.2f, UnwatchedSpeed = 4.4f, LungeSpeed = 7f, GrabRange = 1.15f;
        private const int Bites = 3;

        private float _lostSight, _nextGrab, _burstSwitch, _nextSkitter;
        private bool _burstOn = true, _watched;
        private int _bitesDone;
        private Vector3 _retreatTo;

        public override bool IsHunting => State == Stalking || State == Grabbing;
        protected override bool Busy => State == Grabbing;
        protected override float SearchSpeed => 2.4f;
        protected override float ExtractSpeed => 4.2f;
        private float BiteGap => Mathf.Max(0.35f, (GrabTime - 0.6f) / Bites);

        protected override void OnBuilt()
        {
            MaxHealth = Health = 120f;
            Storeys = "B";
            Agent.height = 0.8f;
            Body.height = 0.8f;
            Body.center = new Vector3(0f, 0.4f, 0f);
            Body.radius = 0.4f;
            _snapPose = true;
        }

        protected override void OnDayReset()
        {
            _snapPose = true;
            _bitesDone = 0;
        }

        /// <summary>Is the player looking at it right now (and could see it)?</summary>
        private bool Watched()
        {
            Player p = P;
            if (!Alive(p) || p.Hidden) return false;
            Vector3 body = Feet + Vector3.up * 0.35f;
            Vector3 eye = p.Cam.transform.position;
            Vector3 d = body - eye;
            float dist = d.magnitude;
            if (dist > 30f) return false;
            if (Vector3.Dot(p.Cam.transform.forward, d / Mathf.Max(0.01f, dist)) < 0.55f) return false;
            float light = Game.I.LightAt(body);
            if (light < 0.15f && !(p.FlashlightOn && dist < 16f)) return false;   // too dark to make it out
            return !Physics.Linecast(eye, body, Layers.Solid, QueryTriggerInteraction.Ignore);
        }

        protected override void Ambient() => Skitter();

        /// <summary>A shove flips it right over onto its back; it lets go of your ankle.</summary>
        protected override float KnockDownTime => 2.2f;
        protected override float FallAngle => 170f;
        protected override float FallLift => 0.55f;

        protected override void OnKnockedDown(Vector3 dir)
        {
            if (State == Grabbing) Release(true);
        }

        protected override void Think(float dt)
        {
            Player p = P;
            if (Stunned)
            {
                Halt();
                if (State == Grabbing) Release(true);
                return;
            }
            float now = Time.time;
            switch (State)
            {
                case Roaming:
                    if (Alive(p) && CanSee(p, 16f, -0.5f) && SameStorey(p.transform.position))
                    {
                        _lostSight = 0f;
                        GoState(Stalking, p);
                        break;
                    }
                    Roam(1.1f);
                    break;
                case Stalking:
                    Stalk(now, dt);
                    break;
                case Grabbing:
                    Halt();
                    if (Alive(Target)) FaceTowards(Target.transform.position, 240f);
                    if (!Alive(Target) || StateTime >= GrabTime || FlatDist(Feet, Target.transform.position) > 3.5f)
                    {
                        Release(true);
                        break;
                    }
                    if (_bitesDone < Bites && StateTime >= 0.45f + _bitesDone * BiteGap)
                    {
                        _bitesDone++;
                        _biteAt = Time.time;
                        PlaySfx(Sounds.RandomCrunch(), 0.8f, Random.Range(1.2f, 1.4f));
                        Target.Shake(0.25f, 0.1f);
                        Target.Hurt(12f, Pos, "jw", this);
                    }
                    break;
                case Retreating:
                    MoveTo(_retreatTo, UnwatchedSpeed * 0.85f);
                    if (StateTime >= 4f || FlatDist(Pos, _retreatTo) < 0.8f)
                    {
                        StopRoam();
                        GoState(Roaming);
                    }
                    break;
            }
        }

        private void Stalk(float now, float dt)
        {
            if (!Alive(Target))
            {
                StopRoam();
                GoState(Roaming);
                return;
            }
            if (Target.Hidden)
            {
                LoseTrail();
                return;
            }
            bool sees = Track(Target, 25f);
            _lostSight = sees ? 0f : _lostSight + dt;
            if (_lostSight > 12f || !sees && SinceSeen > TrackMemory && FlatDist(Pos, _trackPos) < 1f || !CanWalk(_trackPos))
            {
                LoseTrail();
                return;
            }
            Vector3 tp = _trackPos;
            if (CanReach(Target, GrabRange + 0.3f, 0.35f, 0.25f) && now >= _nextGrab && Target.State == Player.Mode.Normal)
            {
                Grab(Target);
                return;
            }
            if (Time.frameCount % 6 == 0) _watched = Watched();
            if (now >= _burstSwitch)
            {
                _burstOn = !_burstOn;
                _burstSwitch = now + (_burstOn ? Random.Range(0.45f, 1.1f) : Random.Range(0.12f, 0.38f));
            }
            float speed = _watched ? WatchedSpeed : UnwatchedSpeed;
            bool lunge = FlatDist(Feet, tp) < 3f;
            float v = lunge ? Mathf.Max(speed, LungeSpeed) : _burstOn ? speed * 1.2f : speed * 0.05f;
            MoveTo(tp, v, lunge ? 40f : 30f);
        }

        private void Grab(Player p)
        {
            Halt();
            _bitesDone = 0;
            _nextGrab = Time.time + GrabTime + 6f;
            FaceTowards(p.transform.position, 9999f);
            p.Root(GrabTime + 0.3f);
            p.Shake(0.4f, 0.15f);
            JeongHouse.Sfx.Play("grab", p.transform.position, 1f);
            GoState(Grabbing, p);
        }

        private void Release(bool retreat)
        {
            if (Alive(Target)) Target.Root(0f);
            if (!retreat || Dead)
            {
                GoState(Roaming);
                return;
            }
            _retreatTo = Game.I.FarPoint(Pos, "B", 8f);
            GoState(Retreating, Target);
        }

        /// <summary>Lost you: it scuttles about where it last knew you were, then goes back to its rounds.</summary>
        private void LoseTrail()
        {
            _lostSight = 0f;
            StopRoam();
            BeginSearch(CanWalk(_trackPos) ? _trackPos : _lastSeenPos, 2, 4.5f, true);
            GoState(Roaming);
        }

        protected override void OnNoise(Vector3 pos, float radius, NoiseKind kind)
        {
            if (State == Roaming && CanWalk(pos)) Investigate(pos);
            else if (State == Stalking && SinceSeen > TrackMemory && CanWalk(pos)) _trackPos = pos;
        }

        protected override void OnDiscover(HideSpot spot) => GoState(Stalking, P);

        protected override void OnExtract(Player p, HideSpot spot)
        {
            JeongHouse.Sfx.Play("grab", p.transform.position, 1f);
            PlaySfx(Sounds.RandomCrunch(), 1f, 1.25f);
            Game.I.Caught("found", this);
        }

        protected override void OnHurt(Vector3 dir)
        {
            if (State == Grabbing)
            {
                Release(true);
                return;
            }
            if (State != Retreating && Alive(P) && !Extracting)
            {
                Alert(P);
                GoState(Stalking, P);
            }
        }

        protected override void OnItemHit(Item it, Vector3 relVel, bool head)
        {
            base.OnItemHit(it, relVel, head);
            if (!Dead && State == Grabbing) Release(true);
        }

        protected override void OnDeath()
        {
            if (State == Grabbing && Alive(Target)) Target.Root(0f);
            Body.enabled = false;
        }

        private void Skitter()
        {
            if (Dead || Time.time < _nextSkitter || !Moving) return;
            _nextSkitter = Time.time + Random.Range(0.12f, 0.28f) * (State == Stalking ? 0.6f : 1f);
            PlaySfx("skitter", 0.5f, Random.Range(0.85f, 1.2f));
        }

        protected override float TurnRate => 520f;
    }
}
