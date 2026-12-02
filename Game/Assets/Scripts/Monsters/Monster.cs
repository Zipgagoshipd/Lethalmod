using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

namespace JeongHouse
{
    internal enum MonsterKind
    {
        Jeong,
        Yang,
        Pig,
        Chichi,
        Jw,
    }

    /// <summary>
    /// Shared monster body: the photo-faced model from the mods (same bones, same procedural animation code),
    /// a NavMeshAgent, senses (sight with light/darkness, hearing through walls), health and the
    /// bone-pose helpers the per-monster animation files use (Set/Add/ApplyPose/LookAngles ...).
    /// </summary>
    internal abstract partial class Monster : MonoBehaviour
    {
        public static readonly List<Monster> All = new List<Monster>();

        public MonsterKind Kind;
        public Transform ModelRoot;
        public AudioSource Voice, VoiceFx, Sfx;
        public NavMeshAgent Agent;
        public CapsuleCollider Body;
        public float FullScale = 1.33f, MaxHealth = 100f, Health = 100f;
        public Transform Home;
        /// <summary>Which storeys this monster walks ("G", "U", "B").</summary>
        public string Storeys = "GU";

        public int State { get; private set; }
        public float StateTime;
        public Player Target;
        public bool Dead;
        public bool OpensDoors = true;

        // rig
        protected Transform _hips, _spine, _chest, _neck, _head, _jaw;
        protected Transform _clavL, _clavR, _upArmL, _upArmR, _loArmL, _loArmR, _handL, _handR;
        protected Transform _upLegL, _upLegR, _loLegL, _loLegR, _footL, _footR;
        protected Transform _eye;
        protected Vector3 _hipsBasePos, _rootBasePos;
        protected readonly Dictionary<Transform, Vector3> _pose = new Dictionary<Transform, Vector3>();
        protected float _speed, _phase, _flinch;
        protected float _nextTwitch, _twitchUntil;
        protected Vector3 _twitch;
        private Vector3 _lastPos;
        private float _voiceBusyUntil, _stunUntil;
        private Vector3 _roamDest;
        private bool _hasRoamDest;
        private float _roamWait, _lastSeenTime = -99f;
        protected Vector3 _lastSeenPos;
        protected Vector3 _noisePos;
        protected float _noiseAt = -99f, _noiseLoud;

        protected float Scale => ModelRoot != null ? Mathf.Max(0.1f, ModelRoot.localScale.x) : 1f;
        public bool Moving => Agent != null && Agent.enabled && Agent.velocity.sqrMagnitude > 0.05f;
        public Vector3 Velocity => Agent != null && Agent.enabled ? Agent.velocity : Vector3.zero;
        protected Vector3 Pos => transform.position;
        protected Vector3 Feet => ModelRoot != null ? ModelRoot.position : Pos;
        protected Vector3 Forward => transform.forward;
        protected bool Stunned => Time.time < _stunUntil;
        protected bool Grabbed => false;
        protected Vector3 EyePos => _eye != null ? _eye.position : Feet + Vector3.up * 1.65f * Scale / FullScale;
        public Vector3 HeadPos => _head != null ? _head.position + _head.up * 0.1f * Scale : EyePos;
        protected virtual int InitialState => 0;
        protected static Player P => Player.I;

        // ================================================================ building

        public static T Create<T>(MonsterKind kind, Vector3 pos, float yaw, float height = 1.8f) where T : Monster
        {
            var go = new GameObject(kind.ToString());
            go.layer = Layers.Monster;
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var m = go.AddComponent<T>();
            m.Kind = kind;
            m.BuildBody(height);
            return m;
        }

        private void BuildBody(float height)
        {
            MonsterModel.Parts parts = MonsterModel.Build(MonsterModel.Assets(Kind), transform, Vector3.zero, height / MonsterModel.ModelHeight, Layers.Monster);
            ModelRoot = parts.ModelRoot;
            Voice = parts.Voice;
            VoiceFx = parts.VoiceFx;
            Sfx = parts.Sfx;
            FullScale = ModelRoot.localScale.x;
            _rootBasePos = ModelRoot.localPosition;
            Agent = gameObject.AddComponent<NavMeshAgent>();
            Agent.radius = 0.32f;
            Agent.height = 1.75f;
            Agent.baseOffset = 0f;
            Agent.speed = 2f;
            Agent.acceleration = 14f;
            Agent.angularSpeed = 0f;
            Agent.updateRotation = false;
            Agent.stoppingDistance = 0.2f;
            Agent.autoBraking = true;
            Agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            Agent.autoTraverseOffMeshLink = true;
            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            Body = gameObject.AddComponent<CapsuleCollider>();
            Body.height = 1.7f;
            Body.radius = 0.28f;
            Body.center = new Vector3(0f, 0.86f, 0f);
            FindRig();
            OnBuilt();
        }

        protected virtual void OnBuilt() { }

        private void FindRig()
        {
            Transform B(string n) => MonsterModel.FindDeep(ModelRoot, n);
            _hips = B("Hips"); _spine = B("Spine"); _chest = B("Chest"); _neck = B("Neck"); _head = B("Head"); _jaw = B("Jaw");
            _clavL = B("Clavicle.L"); _clavR = B("Clavicle.R");
            _upArmL = B("UpperArm.L"); _upArmR = B("UpperArm.R");
            _loArmL = B("LowerArm.L"); _loArmR = B("LowerArm.R");
            _handL = B("Hand.L"); _handR = B("Hand.R");
            _upLegL = B("UpperLeg.L"); _upLegR = B("UpperLeg.R");
            _loLegL = B("LowerLeg.L"); _loLegR = B("LowerLeg.R");
            _footL = B("Foot.L"); _footR = B("Foot.R");
            _eye = B("Eye");
            if (_hips != null) _hipsBasePos = _hips.localPosition;
            _lastPos = ModelRoot.position;
        }

        // ================================================================ life

        protected virtual void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            Noise.Heard += OnNoiseHeard;
        }

        protected virtual void OnDisable()
        {
            All.Remove(this);
            Noise.Heard -= OnNoiseHeard;
        }

        /// <summary>Back to its home spot at the start of a day (dead monsters stay dead).</summary>
        public virtual void ResetForDay(Vector3 pos, float yaw)
        {
            if (Dead) return;
            Agent.enabled = false;
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            Agent.enabled = true;
            if (Agent.isOnNavMesh) Agent.Warp(pos);
            State = InitialState;
            StateTime = 0f;
            Target = null;
            _hasRoamDest = false;
            _stunUntil = 0f;
            _noiseAt = -99f;
            _lastSeenTime = -99f;
            if (ModelRoot != null)
            {
                ModelRoot.localRotation = Quaternion.identity;
                ModelRoot.localPosition = _rootBasePos;
            }
            OnDayReset();
        }

        protected virtual void OnDayReset() { }

        protected virtual void Update()
        {
            float dt = Time.deltaTime;
            if (Game.Paused || dt <= 0f) return;
            StateTime += dt;
            if (!Dead && Game.I.MonstersActive)
            {
                Think(dt);
                Steer(dt);
                FearCheck();
            }
            else if (!Dead && Agent != null && Agent.enabled && Agent.isOnNavMesh) Agent.isStopped = true;
        }

        protected virtual void LateUpdate()
        {
            if (Game.Paused || ModelRoot == null) return;
            Animate(Time.deltaTime);
        }

        protected abstract void Think(float dt);
        protected abstract void Animate(float dt);

        protected void GoState(int s, Player target = null)
        {
            int old = State;
            State = s;
            StateTime = 0f;
            if (target != null) Target = target;
            OnStateChanged(old, s);
        }

        protected virtual void OnStateChanged(int oldState, int newState) { }

        // ================================================================ movement

        /// <summary>Turn the body towards the way it is walking.</summary>
        private void Steer(float dt)
        {
            if (Agent == null || !Agent.enabled) return;
            Vector3 v = Agent.velocity;
            v.y = 0f;
            if (v.sqrMagnitude > 0.04f)
            {
                Quaternion want = Quaternion.LookRotation(v.normalized, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, want, TurnRate * dt);
            }
        }

        protected virtual float TurnRate => 300f;

        protected bool MoveTo(Vector3 dest, float speed, float accel = -1f)
        {
            if (Agent == null || !Agent.enabled || !Agent.isOnNavMesh) return false;
            Agent.isStopped = false;
            Agent.speed = speed;
            if (accel > 0f) Agent.acceleration = accel;
            if ((Agent.destination - dest).sqrMagnitude > 0.04f) return Agent.SetDestination(dest);
            return true;
        }

        protected void Halt()
        {
            if (Agent == null || !Agent.enabled || !Agent.isOnNavMesh) return;
            Agent.isStopped = true;
            Agent.velocity = Vector3.zero;
        }

        protected void FaceTowards(Vector3 p, float degPerSec = 360f)
        {
            Vector3 d = p - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude < 1e-4f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), degPerSec * Time.deltaTime);
        }

        protected bool Arrived(float within = 0.5f) =>
            Agent != null && Agent.enabled && Agent.isOnNavMesh && !Agent.pathPending && Agent.remainingDistance <= within;

        /// <summary>Wander from room to room on the allowed storeys.</summary>
        protected void Roam(float speed, float waitMin = 0.8f, float waitMax = 3.5f)
        {
            if (!_hasRoamDest)
            {
                if (_roamWait > 0f)
                {
                    _roamWait -= Time.deltaTime;
                    Halt();
                    return;
                }
                if (Game.I.RandomPoint(Storeys, out Vector3 p))
                {
                    _roamDest = p;
                    _hasRoamDest = true;
                }
            }
            if (_hasRoamDest)
            {
                MoveTo(_roamDest, speed);
                if (Arrived(0.6f) || StateTime > 25f && Random.value < 0.01f)
                {
                    _hasRoamDest = false;
                    _roamWait = Random.Range(waitMin, waitMax);
                }
            }
        }

        protected void StopRoam() => _hasRoamDest = false;

        protected static float FlatDist(Vector3 a, Vector3 b)
        {
            a.y = b.y = 0f;
            return Vector3.Distance(a, b);
        }

        protected bool SameStorey(Vector3 p) => Mathf.Abs(p.y - Pos.y) < 1.6f;

        // ================================================================ senses

        protected static bool Alive(Player p) => p != null && p.State != Player.Mode.Out && !Game.I.Ending;

        /// <summary>
        /// Line-of-sight check. Dark rooms shorten sight a lot; a lit flashlight gives the player away from far.
        /// </summary>
        protected bool CanSee(Player p, float range, float fovDot = 0f)
        {
            if (!Alive(p) || p.Hidden || p.State == Player.Mode.Carried) return false;
            Vector3 eye = EyePos;
            Vector3 target = p.ChestPos;
            Vector3 d = target - eye;
            float dist = d.magnitude;
            float light = Game.I.LightAt(p.transform.position + Vector3.up);
            float eff = range * Mathf.Lerp(0.35f, 1f, light);
            if (p.FlashlightOn && Vector3.Dot(p.Cam.transform.forward, -d.normalized) > 0.2f) eff = Mathf.Max(eff, range * 1.2f);
            if (p.Crouching) eff *= 0.75f;
            if (dist > eff) return false;
            if (dist > 1.5f && Vector3.Dot(Forward, d / dist) < fovDot) return false;
            if (Physics.Linecast(eye, target, Layers.Solid, QueryTriggerInteraction.Ignore))
            {
                if (Physics.Linecast(eye, p.HeadPos, Layers.Solid, QueryTriggerInteraction.Ignore)) return false;
            }
            _lastSeenTime = Time.time;
            _lastSeenPos = p.transform.position;
            return true;
        }

        protected float SinceSeen => Time.time - _lastSeenTime;

        private void OnNoiseHeard(Vector3 pos, float radius, NoiseKind kind)
        {
            if (Dead || !isActiveAndEnabled) return;
            float d = Vector3.Distance(pos, EyePos);
            if (d > radius) return;
            // walls and floors muffle sound
            if (Physics.Linecast(EyePos, pos + Vector3.up * 0.3f, Layers.Solid, QueryTriggerInteraction.Ignore))
            {
                float floors = Mathf.Abs(pos.y - Pos.y) > 2f ? 0.45f : 0.65f;
                if (d > radius * floors) return;
            }
            _noisePos = pos;
            _noiseAt = Time.time;
            _noiseLoud = radius;
            OnNoise(pos, radius, kind);
        }

        protected virtual void OnNoise(Vector3 pos, float radius, NoiseKind kind) { }

        protected bool HeardRecently(float within) => Time.time - _noiseAt < within;

        private void FearCheck()
        {
            Player p = P;
            if (p == null) return;
            float d = Vector3.Distance(p.transform.position, Pos);
            float f = Mathf.Clamp01(1f - d / 14f) * (IsHunting ? 1f : 0.45f);
            if (f > 0f) p.SetFear(f);
        }

        /// <summary>Actively going for the player (drives the heartbeat and the chase music).</summary>
        public virtual bool IsHunting => false;

        // ================================================================ damage

        public bool IsHeadHit(Vector3 point) => _head != null && Vector3.Distance(point, HeadPos) < 0.2f;

        public void HitByArrow(Vector3 point, Vector3 dir)
        {
            if (Dead) return;
            bool head = IsHeadHit(point);
            _flinch = 0.35f;
            OnArrow(head, dir);
        }

        /// <summary>Default rule: head = dead, body = half of max health (two body hits kill).</summary>
        protected virtual void OnArrow(bool head, Vector3 dir)
        {
            Damage(head ? MaxHealth * 10f : MaxHealth * 0.5f + 0.01f, dir);
        }

        public void HitByItem(Item it, Vector3 relVel, Vector3 point)
        {
            if (Dead) return;
            _flinch = 0.35f;
            OnItemHit(it, relVel, IsHeadHit(point));
        }

        protected virtual void OnItemHit(Item it, Vector3 relVel, bool head)
        {
            Damage(it.ThrowDamage * (head ? 1.5f : 1f), relVel.normalized);
        }

        protected void Damage(float amount, Vector3 dir)
        {
            if (Dead) return;
            Health -= amount;
            OnHurt(dir);
            if (Health <= 0f) Die();
        }

        protected virtual void OnHurt(Vector3 dir) { }

        public void Stun(float seconds)
        {
            _stunUntil = Time.time + seconds;
            Halt();
        }

        protected void Die()
        {
            if (Dead) return;
            Dead = true;
            Halt();
            if (Agent != null) Agent.enabled = false;
            OnDeath();
            Game.I.OnMonsterDied(this);
        }

        protected virtual void OnDeath() { }

        // ================================================================ sound

        protected void PlayVoice(AudioClip clip, float volume, float pitch, bool interrupt)
        {
            if (VoiceFx == null || clip == null) return;
            if (!interrupt && Time.time < _voiceBusyUntil) return;
            VoiceFx.Stop();
            VoiceFx.clip = clip;
            VoiceFx.volume = volume;
            VoiceFx.pitch = pitch;
            VoiceFx.Play();
            _voiceBusyUntil = Time.time + clip.length / Mathf.Max(0.1f, pitch);
        }

        protected bool VoiceBusy => Time.time < _voiceBusyUntil;

        protected void PlaySfx(AudioClip clip, float volume = 1f, float pitch = 0f)
        {
            if (Sfx == null || clip == null) return;
            Sfx.pitch = pitch > 0f ? pitch : Random.Range(0.9f, 1.1f);
            Sfx.PlayOneShot(clip, volume);
        }

        protected void PlaySfx(string name, float volume = 1f, float pitch = 0f) => PlaySfx(JeongHouse.Sfx.Pick(name), volume, pitch);

        // ================================================================ animation helpers (same as the mods)

        protected void Set(Transform bone, float x, float y = 0f, float z = 0f)
        {
            if (bone != null) _pose[bone] = new Vector3(x, y, z);
        }

        protected void Add(Transform bone, float x, float y = 0f, float z = 0f)
        {
            if (bone == null) return;
            _pose[bone] = (_pose.TryGetValue(bone, out Vector3 v) ? v : Vector3.zero) + new Vector3(x, y, z);
        }

        protected float MeasureSpeed(float dt)
        {
            Vector3 p = ModelRoot.position;
            Vector3 d = p - _lastPos;
            _lastPos = p;
            d.y = 0f;
            float v = d.magnitude / Mathf.Max(1e-4f, dt);
            if (v > 30f) v = 0f;
            _speed = Mathf.Lerp(_speed, v, 1f - Mathf.Exp(-8f * dt));
            if (_flinch > 0f) _flinch -= dt;
            return _speed / Scale;
        }

        protected Vector2 LookAngles(Vector3 worldTarget, float bodyLean)
        {
            if (_head == null) return Vector2.zero;
            Vector3 from = _head.position + _head.up * 0.08f * Scale;
            Vector3 d = ModelRoot.InverseTransformDirection(worldTarget - from);
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg - bodyLean;
            return new Vector2(Mathf.Clamp(yaw, -85f, 85f), Mathf.Clamp(pitch, -45f, 75f));
        }

        protected void SettleRoot(float dt, float rate = 10f)
        {
            float k = 1f - Mathf.Exp(-rate * dt);
            ModelRoot.localRotation = Quaternion.Slerp(ModelRoot.localRotation, Quaternion.identity, k);
            ModelRoot.localPosition = Vector3.Lerp(ModelRoot.localPosition, _rootBasePos, k);
        }

        protected void ApplyPose(float rate, Vector3 hipsOffset, float dt)
        {
            float k = 1f - Mathf.Exp(-rate * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), k);
            if (_hips != null) _hips.localPosition = Vector3.Lerp(_hips.localPosition, _hipsBasePos + hipsOffset, k);
        }

        protected void AddStunGrab(ref Vector3 headRot, ref float rate, float now)
        {
            if (Stunned)
            {
                headRot += new Vector3(Random.Range(-4f, 4f), Random.Range(-4f, 4f), Random.Range(-6f, 6f));
                rate = 40f;
            }
        }

        protected void SetHead(Vector3 headRot)
        {
            Set(_neck, headRot.x * 0.35f, headRot.y * 0.4f, headRot.z * 0.3f);
            Set(_head, headRot.x * 0.65f, headRot.y * 0.6f, headRot.z * 0.7f);
        }

        protected static Vector3 PlayerHead(Player p) => p != null ? p.HeadPos : Vector3.zero;

        protected Player VisualTarget()
        {
            if (Alive(Target)) return Target;
            Player p = P;
            if (!Alive(p) || p.Hidden) return null;
            Vector3 d = p.transform.position - Feet;
            float dist = d.magnitude;
            return dist < 20f && dist > 0.01f && Vector3.Dot(Forward, d / dist) > 0.2f ? p : null;
        }
    }
}
