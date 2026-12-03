using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace JeongHouse
{
    /// <summary>
    /// Chichimonster: both hands on the back of its head, it never stops the crab-leg dance. When it sees you it
    /// dances after you sideways in a zigzag. A catch is contagious: 12 damage, you drop what you hold, and for
    /// four seconds your head spins and you move at half speed while it does a little victory dance.
    /// </summary>
    internal partial class Chichi : Monster
    {
        internal const int Roaming = 0, Chasing = 1, Dancing = 2;
        internal const float Bps = 2.2f;
        private float _lostSight, _nextCatch, _nextZig, _nextShuffle;
        private int _zigSide = 1;

        public override bool IsHunting => State == Chasing;
        protected override float SearchSpeed => 2.0f;
        protected override float ExtractSpeed => 3.1f;

        protected override void OnBuilt()
        {
            MaxHealth = Health = 140f;
            Storeys = "GU";
            _beat0 = Random.Range(0f, 10f);
        }

        protected override void Ambient() => Shuffle();

        protected override void Think(float dt)
        {
            Player p = P;
            if (Stunned)
            {
                Halt();
                return;
            }
            switch (State)
            {
                case Roaming:
                    if (Alive(p) && CanSee(p, 15f, -0.3f) && CanWalk(p.transform.position))
                    {
                        _lostSight = 0f;
                        GoState(Chasing, p);
                        break;
                    }
                    Roam(1.6f);
                    break;
                case Chasing:
                    Chase(dt);
                    break;
                case Dancing:
                    Halt();
                    if (Alive(Target)) FaceTowards(Target.transform.position, 200f);
                    if (StateTime >= 1.8f)
                    {
                        if (Alive(Target) && CanSee(Target, 20f, -1f)) GoState(Chasing, Target);
                        else LoseTrail();
                    }
                    break;
            }
        }

        private void Chase(float dt)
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
            bool sees = Track(Target, 22f);
            _lostSight = sees ? 0f : _lostSight + dt;
            if (_lostSight > 12f || !sees && SinceSeen > TrackMemory && FlatDist(Pos, _trackPos) < 1.2f || !CanWalk(_trackPos))
            {
                LoseTrail();
                return;
            }
            Vector3 me = Pos, tp = _trackPos;
            Vector3 d = tp - me;
            d.y = 0f;
            float dist = d.magnitude;
            if (FlatDist(me, Target.transform.position) < 0.85f && Mathf.Abs(Target.transform.position.y - me.y) < 1.2f &&
                Time.time >= _nextCatch && Target.State == Player.Mode.Normal)
            {
                Catch(Target);
                return;
            }
            if (Time.time >= _nextZig)
            {
                _nextZig = Time.time + 2f / Bps;
                _zigSide = -_zigSide;
            }
            float width = 1.2f * Mathf.Clamp01((dist - 2.5f) / 4f);
            Vector3 dest = tp;
            if (width > 0.05f && dist > 0.1f)
            {
                Vector3 side = Vector3.Cross(Vector3.up, d / dist) * (_zigSide * width);
                Vector3 want = me + d * Mathf.Min(1f, 3f / dist) + side;
                if (NavMesh.SamplePosition(want, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) dest = hit.position;
            }
            MoveTo(dest, 3.1f);
        }

        private void Catch(Player p)
        {
            Halt();
            _nextCatch = Time.time + 3f + 1.8f;
            FaceTowards(p.transform.position, 9999f);
            Vector3 push = p.transform.position - Feet;
            push.y = 0f;
            push = push.sqrMagnitude > 0.001f ? push.normalized : Forward;
            p.Hurt(12f, Pos, "chichi", this);
            if (p.State == Player.Mode.Out) return;
            Item dropped = p.ForceDrop(push * 2f + Vector3.up);
            if (dropped != null) Noise.Make(p.transform.position, 9f, NoiseKind.Drop);
            p.MakeDizzy(4f);
            p.Shake(0.4f, 0.12f);
            JeongHouse.Sfx.Play("dizzy", p.transform.position, 0.8f);
            GoState(Dancing, p);
        }

        /// <summary>Its feet shuffle to the beat (it has no voice of its own yet).</summary>
        private void Shuffle()
        {
            if (Dead || Time.time < _nextShuffle) return;
            _nextShuffle = Time.time + 1f / Bps;
            PlaySfx("shuffle", State == Chasing ? 0.7f : 0.45f, Random.Range(0.95f, 1.05f));
        }

        /// <summary>Lost you: it dances about where it last knew you were, then goes back to its rounds.</summary>
        private void LoseTrail()
        {
            _lostSight = 0f;
            StopRoam();
            BeginSearch(CanWalk(_trackPos) ? _trackPos : _lastSeenPos, 2, 5f, true);
            GoState(Roaming);
        }

        protected override void OnNoise(Vector3 pos, float radius, NoiseKind kind)
        {
            if (State == Roaming && radius > 5f && CanWalk(pos)) Investigate(pos);
            else if (State == Chasing && SinceSeen > TrackMemory && CanWalk(pos)) _trackPos = pos;
        }

        protected override void OnDiscover(HideSpot spot) => GoState(Chasing, P);

        protected override void OnExtract(Player p, HideSpot spot)
        {
            JeongHouse.Sfx.Play("dizzy", p.transform.position, 1f);
            Game.I.Caught("found", this);
        }

        protected override void OnHurt(Vector3 dir)
        {
            if (State != Dancing && Alive(P) && !Extracting)
            {
                Alert(P);
                GoState(Chasing, P);
            }
        }

        protected override void OnDeath() => Body.enabled = false;
    }
}
