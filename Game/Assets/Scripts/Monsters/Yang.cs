using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongHouse
{
    /// <summary>
    /// Yangmonster: the archer upstairs. It never stops talking (one of its three lines, a two-second pause, another).
    /// When it sees you it walks into range, stops, draws for a second and shoots, again and again.
    /// Its arrows hit whatever is in the way (other monsters too). It is fragile: any hit kills it,
    /// and then it drops its bow with three arrows.
    /// </summary>
    internal partial class Yang : Monster
    {
        internal const int Roaming = 0, Approaching = 1, Shooting = 2;
        private const float DrawTime = 1.0f, RecoverTime = 1.6f, ShootRange = 12f, SightRange = 18f, ArrowSpeed = 26f;

        public Transform Bow, NockedArrow;
        private float _drawStart = float.MaxValue;
        private float _releaseTime = -100f;
        private float _lostSight, _nextVoiceAt;
        private int _lastVoice = -1;
        private Vector3 _lastTargetPos, _targetVel;

        public override bool IsHunting => State != Roaming;
        protected override float TrackMemory => 3f;
        protected override float SearchSpeed => 2.0f;
        protected override float ExtractSpeed => 2.8f;

        protected override void OnBuilt()
        {
            MaxHealth = Health = 40f;
            Storeys = "U";
            var bow = new GameObject("YangBow") { layer = Layers.Monster };
            bow.transform.SetParent(transform, false);
            bow.transform.localScale = Vector3.one * 1.15f * BowVisuals.UnitScale;
            BowVisuals.CreateBow(bow.transform, true);
            Bow = bow.transform;
            var nocked = new GameObject("YangNockedArrow") { layer = Layers.Monster };
            nocked.transform.SetParent(transform, false);
            nocked.transform.localScale = Vector3.one * BowVisuals.UnitScale;
            BowVisuals.CreateArrow(nocked.transform);
            nocked.SetActive(false);
            NockedArrow = nocked.transform;
            BowVisuals.ApplyMaterials(bow);
            BowVisuals.ApplyMaterials(nocked);
            FindBowParts();               // the bow follows the left hand only once its parts are known
            if (_chest != null) Props.Quiver(_chest);
        }

        protected override void OnDayReset()
        {
            _drawStart = float.MaxValue;
            if (!Dead) SetBowVisible(true);
            _lostSight = 0f;
        }

        protected override void Ambient() => VoiceTick();

        protected override void Think(float dt)
        {
            Player p = P;
            if (Stunned)
            {
                Halt();
                if (State == Shooting) _drawStart = Time.time + 0.4f;
                return;
            }
            if (State == Roaming)
            {
                if (Alive(p) && CanSee(p, SightRange, 0.1f) && CanWalk(p.transform.position))
                {
                    GoState(Approaching, p);
                    return;
                }
                Roam(1.8f);
                return;
            }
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
            Vector3 v = (tp - _lastTargetPos) / Mathf.Max(1e-3f, dt);
            _lastTargetPos = tp;
            if (v.sqrMagnitude < 400f) _targetVel = Vector3.Lerp(_targetVel, v, 1f - Mathf.Exp(-6f * dt));
            bool sees = Track(Target, SightRange + 6f);
            _lostSight = sees ? 0f : _lostSight + dt;
            if (_lostSight > 10f || !sees && SinceSeen > TrackMemory && FlatDist(Pos, _trackPos) < 1f || !CanWalk(_trackPos))
            {
                LoseTrail();
                return;
            }
            float dist = Vector3.Distance(Feet, tp);
            if (State == Shooting)
            {
                Halt();
                FaceTowards(tp, 300f);
                if ((!sees && _lostSight > 1.2f) || dist > ShootRange + 4f) GoState(Approaching, Target);
                else if (Time.time >= _drawStart + DrawTime) TryShoot();
            }
            else
            {
                if (sees && dist <= ShootRange)
                {
                    Halt();
                    GoState(Shooting, Target);
                    return;
                }
                MoveTo(_trackPos, 2.6f);
            }
        }

        private void TryShoot()
        {
            Player t = Target;
            if (!Alive(t)) return;
            Vector3 origin = ArrowOrigin();
            // the bow can reach into a wall or a door it stands against: then the arrow leaves from its body
            Vector3 body = new Vector3(Pos.x, origin.y, Pos.z);
            if (!ClearLine(body, origin)) origin = body;
            Vector3 aim = t.HeadPos + Vector3.down * 0.35f;
            if (!ClearLine(origin, aim) || ShutDoorBetween(Pos, t.transform.position))
            {
                _drawStart = Time.time - DrawTime + 0.3f;
                return;
            }
            float flight = Vector3.Distance(origin, aim) / ArrowSpeed;
            aim += _targetVel * (flight * 0.6f);
            aim += Vector3.up * (0.5f * 5f * flight * flight);
            Vector3 dir = (aim - origin).normalized;
            const float spread = 1.6f;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            if (side.sqrMagnitude < 1e-6f) side = transform.right;
            dir = Quaternion.AngleAxis(Random.Range(-spread, spread), Vector3.up) * Quaternion.AngleAxis(Random.Range(-spread, spread), side.normalized) * dir;
            Arrows.Fire(origin, dir, ArrowSpeed, this);
            _drawStart = Time.time + RecoverTime;
            _releaseTime = Time.time;
        }

        protected override void OnStateChanged(int oldState, int newState)
        {
            _drawStart = newState == Shooting ? Time.time + 0.3f : float.MaxValue;
            if (newState == Shooting) PlaySfx(Sounds.BowDraw, 0.8f);
            if (newState == Roaming) StopRoam();
        }

        protected override void OnNoise(Vector3 pos, float radius, NoiseKind kind)
        {
            if (State == Roaming && CanWalk(pos)) Investigate(pos);
            else if (State != Roaming && SinceSeen > TrackMemory && CanWalk(pos)) _trackPos = pos;
        }

        /// <summary>Lost you: it walks about where it last knew you were, bow ready, then goes back to its rounds.</summary>
        private void LoseTrail()
        {
            _lostSight = 0f;
            BeginSearch(CanWalk(_trackPos) ? _trackPos : _lastSeenPos, 2, 5f, true);
            GoState(Roaming);
        }

        protected override void OnDiscover(HideSpot spot) => GoState(Approaching, P);

        protected override void OnExtract(Player p, HideSpot spot)
        {
            // point blank
            PlaySfx(Sounds.BowDraw, 0.8f);
            JeongHouse.Sfx.Play("bow_twang", Pos + Vector3.up * 1.3f, 1f);
            JeongHouse.Sfx.Play("arrow_flesh", p.HeadPos, 1f);
            Game.I.Caught("found", this);
        }

        /// <summary>Fragile: any thrown thing kills it.</summary>
        protected override void OnItemHit(Item it, Vector3 relVel, bool head) => Damage(MaxHealth * 10f, relVel.normalized);

        /// <summary>Fragile: one blow of the hammer kills it.</summary>
        protected override void OnMelee(bool head, Vector3 dir) => Damage(MaxHealth * 10f, dir);

        protected override void OnHurt(Vector3 dir)
        {
            if (State == Roaming && Alive(P) && !Extracting)
            {
                Alert(P);
                GoState(Approaching, P);
            }
        }

        protected override void OnDeath()
        {
            _drawStart = float.MaxValue;
            if (Voice != null)
            {
                Voice.Stop();
                if (Sounds.YangVoices.Count > 0)
                {
                    Voice.pitch = 0.72f;
                    Voice.PlayOneShot(Sounds.YangVoices[Random.Range(0, Sounds.YangVoices.Count)], 1f);
                }
            }
            SetBowVisible(false);
            Vector3 pos = (Bow != null ? Bow.position : Feet + Vector3.up) + Vector3.up * 0.2f;
            Item bow = JeongHouse.Bow.Create(pos, 3);
            Game.I.Level.Items.Add(bow);
            Body.enabled = false;
        }

        private void VoiceTick()
        {
            if (Dead || Voice == null || Sounds.YangVoices.Count == 0) return;
            if (Voice.isPlaying || Time.time < _nextVoiceAt) return;
            var voices = Sounds.YangVoices;
            int i = Random.Range(0, voices.Count);
            if (voices.Count > 1 && i == _lastVoice) i = (i + 1 + Random.Range(0, voices.Count - 1)) % voices.Count;
            _lastVoice = i;
            AudioClip clip = voices[i];
            Voice.loop = false;
            Voice.clip = clip;
            Voice.volume = 1f;
            Voice.pitch = Stunned ? 0.85f : 1f;
            Voice.Play();
            _nextVoiceAt = Time.time + clip.length / Voice.pitch + 2f;
        }
    }
}
