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
            // a pivot between the body and the model: a shove knocks the whole model over round it, whatever the
            // animation does underneath
            _fall = new GameObject("Fall") { layer = Layers.Monster }.transform;
            _fall.SetParent(transform, false);
            ModelRoot.SetParent(_fall, false);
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
            Agent.areaMask = AreaMask();
        }

        protected virtual void OnBuilt() { }

        /// <summary>Moved by a cutscene (the ending): no thinking, it only walks where it is sent.</summary>
        public bool Scripted;

        public void WalkTo(Vector3 p, float speed) => MoveTo(p, speed);

        /// <summary>Stops walking and lets the cutscene place it by hand.</summary>
        public void StopScripted()
        {
            if (Agent != null && Agent.enabled) Agent.enabled = false;
        }

        /// <summary>The stairs it takes: only those between two floors it lives on.</summary>
        protected virtual int AreaMask()
        {
            int mask = NavMesh.AllAreas & ~((1 << NavBuilder.MainStairs) | (1 << NavBuilder.CellarStairs));
            bool b = Storeys.Contains("B"), g = Storeys.Contains("G"), u = Storeys.Contains("U");
            if (g && u) mask |= 1 << NavBuilder.MainStairs;
            if (g && b) mask |= 1 << NavBuilder.CellarStairs;
            return mask;
        }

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
            _trackPos = pos;
            _extractSpot = null;
            _workingDoor = null;
            _heldAtDoor = false;
            _hasPrevPos = false;
            _shove = Vector3.zero;
            _downAt = -99f;
            _thudAt = -1f;
            if (_passThrough != null && Body != null) Physics.IgnoreCollision(_passThrough, Body, false);
            _passThrough = null;
            if (_fall != null)
            {
                _fall.localRotation = Quaternion.identity;
                _fall.localPosition = Vector3.zero;
            }
            ClearSearch();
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
            if (Scripted)
            {
                Steer(dt);   // a cutscene moves it
                return;
            }
            if (!Dead && Game.I.MonstersActive)
            {
                Ambient();
                ApplyShove(dt);
                if (Extracting) ExtractTick();
                else Think(dt);
                WorkDoors(dt);
                Steer(dt);
                Unstick(dt);
                FearCheck();
            }
            else if (!Dead && Agent != null && Agent.enabled && Agent.isOnNavMesh) Agent.isStopped = true;
        }

        protected virtual void LateUpdate()
        {
            if (Game.Paused || ModelRoot == null) return;
            KeepOutOfShutDoors();   // after this frame's move, before it is drawn
            Animate(Time.deltaTime);
            DownTick();
            PoseFall();
        }

        protected abstract void Think(float dt);
        protected abstract void Animate(float dt);

        /// <summary>Its own sounds (voice, shuffling feet ...), every frame whatever it is doing.</summary>
        protected virtual void Ambient() { }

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
            // the same goal but the way to it was lost (a warp, a reset): ask again
            if (!Agent.hasPath && !Agent.pathPending && FlatDist(Pos, dest) > Agent.stoppingDistance + 0.3f) return Agent.SetDestination(dest);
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

        /// <summary>Wander from room to room on the allowed storeys (after searching wherever it was told to look).</summary>
        protected void Roam(float speed, float waitMin = 0.8f, float waitMax = 3.5f)
        {
            if (SearchStep(Mathf.Max(speed, SearchSpeed))) return;
            if (!_hasRoamDest)
            {
                if (_roamWait > 0f)
                {
                    _roamWait -= Time.deltaTime;
                    Halt();
                    return;
                }
                for (int k = 0; k < 6; k++)
                {
                    if (!Game.I.RandomPoint(Storeys, out Vector3 p, Agent != null ? Agent.areaMask : NavMesh.AllAreas)) continue;
                    bool near = Time.time < _avoidUntil && (p - _avoidPos).sqrMagnitude < 8f * 8f;
                    _roamDest = p;
                    _hasRoamDest = true;
                    if (!near) break;   // somewhere else than where it just searched, if it can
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

        private Vector3 _avoidPos;
        private float _avoidUntil;

        protected static float FlatDist(Vector3 a, Vector3 b)
        {
            a.y = b.y = 0f;
            return Vector3.Distance(a, b);
        }

        protected bool SameStorey(Vector3 p) => Mathf.Abs(p.y - Pos.y) < 1.6f;

        /// <summary>A point on one of the storeys it lives on.</summary>
        public bool CanWalk(Vector3 p)
        {
            if (Storeys.IndexOf(Game.I.Level.Storey(p + Vector3.up * 0.3f)[0]) < 0) return false;
            // and not on a staircase it does not take
            return Agent == null || !NavMesh.SamplePosition(p, out NavMeshHit h, 0.4f, NavMesh.AllAreas) || (h.mask & Agent.areaMask) != 0;
        }

        // ================================================================ shut doors
        // Doors are not part of the nav mesh (so the monsters can path through doorways), which means nothing in the
        // navigation itself stops a monster walking into a shut one. Three things do:
        //  - it looks ahead along its path and stops short of any shut door it is about to go through, then works
        //    the handle for Door.ForceTime seconds before the door gives (time to get away);
        //  - after every move, whatever moved it (a charge, a lunge, another monster shoving), it may not stand in
        //    the doorway of a shut door or get past one: it is put back on its own side, clear of the leaf;
        //  - a door cannot be shut onto a monster that is already in the doorway: it bounces back open (Door).

        private Door _workingDoor;
        private float _workedFor, _nextDoorRecheck;
        private bool _heldAtDoor;
        private Vector3 _prevPos;
        private bool _hasPrevPos;
        private static NavMeshPath _aheadPath;
        private static readonly Vector3[] _corners = new Vector3[48];

        /// <summary>Waiting at a shut door (nothing else should move it).</summary>
        public bool AtDoor => _workingDoor != null;

        /// <summary>How wide it is, for doors and doorways.</summary>
        public float BodyRadius => Mathf.Max(Agent != null ? Agent.radius : 0.3f, Body != null ? Body.radius : 0.3f);

        /// <summary>How close its middle may come to a shut leaf (its body, plus a little for a head leaning forward).</summary>
        private float DoorKeep => BodyRadius + 0.08f;

        /// <summary>How far before a shut door (along its path) it stops to work the handle.</summary>
        private float DoorStop => DoorKeep + 0.35f;

        private static List<Door> Doors => Game.I != null && Game.I.Level != null ? Game.I.Level.Doors : null;

        private void WorkDoors(float dt)
        {
            if (Agent == null || !Agent.enabled || !Agent.isOnNavMesh)
            {
                _workingDoor = null;
                _heldAtDoor = false;
                return;
            }
            if (_workingDoor != null)
            {
                bool stillInTheWay = true;
                if (Time.time >= _nextDoorRecheck)
                {
                    // it may have changed its mind (another way, another goal): then it leaves the door alone
                    _nextDoorRecheck = Time.time + 0.3f;
                    stillInTheWay = ShutDoorAhead(DoorStop + 1.2f) == _workingDoor;
                }
                if (!_workingDoor.Blocks || !OpensDoors || !stillInTheWay)
                {
                    _workingDoor = null;
                    _heldAtDoor = false;
                    return;
                }
                _heldAtDoor = true;
                Agent.isStopped = true;
                Agent.velocity = Vector3.zero;
                FaceTowards(_workingDoor.transform.TransformPoint(new Vector3(0.45f, 0f, 0f)), 360f);
                _workedFor += dt;
                if (_workingDoor.Force(this, _workedFor))
                {
                    _workingDoor = null;
                    _heldAtDoor = false;
                    Agent.isStopped = false;
                }
                return;
            }
            _heldAtDoor = false;
            if (Agent.isStopped) return;
            float speed = Mathf.Max(Agent.velocity.magnitude, Agent.desiredVelocity.magnitude);
            Door d = ShutDoorAhead(DoorStop + speed * dt * 2f + 0.05f);
            if (d == null) return;
            if (!OpensDoors || d.Locked)
            {
                Halt();   // a wall, for it
                return;
            }
            StartWorking(d);
        }

        private void StartWorking(Door d)
        {
            _workingDoor = d;
            _workedFor = 0f;
            _heldAtDoor = true;
            _nextDoorRecheck = Time.time + 0.3f;
            Agent.isStopped = true;
            Agent.velocity = Vector3.zero;
        }

        /// <summary>The first shut door that its way to where it is going passes through, within <paramref name="within"/> metres.</summary>
        private Door ShutDoorAhead(float within)
        {
            List<Door> doors = Doors;
            if (doors == null || !Agent.hasPath && !Agent.pathPending) return null;
            Vector3 pos = Pos;
            bool any = false;
            foreach (Door d in doors)
                if (d != null && d.Blocks && d.DistanceTo(pos) < within + 0.6f)
                {
                    any = true;
                    break;
                }
            if (!any) return null;
            if (_aheadPath == null) _aheadPath = new NavMeshPath();
            if (!NavMesh.CalculatePath(pos, Agent.destination, Agent.areaMask, _aheadPath) || _aheadPath.status == NavMeshPathStatus.PathInvalid) return null;
            int n = _aheadPath.GetCornersNonAlloc(_corners);
            float run = 0f;
            for (int i = 1; i < n && run < within; i++)
            {
                Vector3 a = _corners[i - 1], b = _corners[i];
                float len = FlatDist(a, b);
                Door hit = null;
                float best = float.MaxValue;
                foreach (Door d in doors)
                {
                    if (d == null || !d.Blocks || !d.Crossing(a, b, out float t)) continue;
                    float at = run + t * len;
                    if (at < within && at < best)
                    {
                        best = at;
                        hit = d;
                    }
                }
                if (hit != null) return hit;
                run += len;
            }
            return null;
        }

        /// <summary>
        /// After every move: never in the doorway of a shut door, never past one. Put back on the side it was on,
        /// clear of the leaf (and if it was trying to go through, it stops there and works the handle).
        /// </summary>
        private void KeepOutOfShutDoors()
        {
            if (Agent == null || !Agent.enabled || !Agent.isOnNavMesh || Dead || Scripted)
            {
                _hasPrevPos = false;
                return;
            }
            List<Door> doors = Doors;
            Vector3 pos = Pos;
            // a jump (a reset, a warp) is no step through a door
            if (!_hasPrevPos || (pos - _prevPos).sqrMagnitude > 2.5f * 2.5f) _prevPos = pos;
            if (doors != null)
            {
                float keep = DoorKeep;
                foreach (Door d in doors)
                {
                    if (d == null || !d.Sealed) continue;
                    if (!d.InDoorway(pos, keep, out float v)) continue;
                    d.Frame(_prevPos, out _, out float pv);
                    float side = Mathf.Abs(pv) > 0.02f ? Mathf.Sign(pv) : Mathf.Abs(v) > 0.001f ? Mathf.Sign(v) : 1f;
                    Vector3 n = d.Normal;
                    Agent.Move(n * (side * keep - v));   // along the nav mesh, keeps its path
                    // nothing more of its speed towards the door
                    Vector3 vel = Agent.velocity;
                    float into = -side * Vector3.Dot(vel, n);
                    if (into > 0f) Agent.velocity = vel + n * (side * into);
                    pos = Agent.nextPosition;
                    // it was on its way through: it stops here and works the handle
                    if (_workingDoor == null && OpensDoors && !d.Locked)
                    {
                        Vector3 want = Agent.desiredVelocity;
                        want.y = 0f;
                        if (want.sqrMagnitude > 0.01f && -side * Vector3.Dot(want.normalized, n) > 0.3f) StartWorking(d);
                    }
                }
            }
            _prevPos = pos;
            _hasPrevPos = true;
        }

        /// <summary>A shut door stands between the two points.</summary>
        protected static bool ShutDoorBetween(Vector3 a, Vector3 b)
        {
            List<Door> doors = Doors;
            if (doors == null) return false;
            foreach (Door d in doors)
                if (d != null && d.Separates(a, b)) return true;
            return false;
        }

        /// <summary>
        /// Close enough to grab and nothing solid in between: no wall, no shut door, no furniture. Checked both ways
        /// (a line starting inside a wall or a door does not see that wall), plus the doorways themselves, so a
        /// monster can never catch you through a wall or a closed door.
        /// </summary>
        protected bool CanReach(Player p, float range, float fromHeight = 1.1f, float toHeight = -1f)
        {
            if (p == null) return false;
            Vector3 pp = p.transform.position;
            if (FlatDist(Pos, pp) >= range || Mathf.Abs(pp.y - Pos.y) >= 1.2f) return false;
            Vector3 from = Pos + Vector3.up * fromHeight;
            Vector3 to = toHeight >= 0f ? pp + Vector3.up * toHeight : p.ChestPos;
            if (Physics.Linecast(from, to, Layers.Solid, QueryTriggerInteraction.Ignore)) return false;
            if (Physics.Linecast(to, from, Layers.Solid, QueryTriggerInteraction.Ignore)) return false;
            return !ShutDoorBetween(Pos, pp);
        }

        /// <summary>
        /// Where it looks from: its eye height, but on its body's middle line (the head bone leans and can poke into a
        /// wall or a door; the body never does). So it never sees, or shoots, through a wall.
        /// </summary>
        protected Vector3 SightEye
        {
            get
            {
                Vector3 p = Pos;
                return new Vector3(p.x, Mathf.Max(EyePos.y, p.y + 0.3f), p.z);
            }
        }

        /// <summary>Clear line of sight between two points (walls, doors, furniture), checked both ways.</summary>
        protected static bool ClearLine(Vector3 a, Vector3 b) =>
            !Physics.Linecast(a, b, Layers.Solid, QueryTriggerInteraction.Ignore) && !Physics.Linecast(b, a, Layers.Solid, QueryTriggerInteraction.Ignore);

        private float _stuckFor, _slipUntil;

        /// <summary>
        /// Two monsters that meet in a narrow place (the stairs, a doorway) would push at each other for ever: after
        /// a moment stuck nose to nose they stop avoiding each other and slip past.
        /// </summary>
        private void Unstick(float dt)
        {
            if (Agent == null || !Agent.enabled || !Agent.isOnNavMesh) return;
            bool wants = !Agent.isStopped && Agent.hasPath && !Agent.pathPending && Agent.remainingDistance > Agent.stoppingDistance + 0.4f;
            _stuckFor = wants && Agent.velocity.sqrMagnitude < 0.04f && OtherMonsterWithin(1.3f) ? _stuckFor + dt : 0f;
            if (_stuckFor > 0.7f)
            {
                _slipUntil = Time.time + 2.5f;
                _stuckFor = 0f;
            }
            ObstacleAvoidanceType want = Time.time < _slipUntil ? ObstacleAvoidanceType.NoObstacleAvoidance : ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            if (Agent.obstacleAvoidanceType != want) Agent.obstacleAvoidanceType = want;
        }

        private bool OtherMonsterWithin(float r)
        {
            foreach (Monster m in All)
                if (m != null && m != this && !m.Dead && m.isActiveAndEnabled && (m.Pos - Pos).sqrMagnitude < r * r) return true;
            return false;
        }

        private static NavMeshPath _path;

        /// <summary>Walkable from a to b in at most maxLen metres (no long detour through other rooms).</summary>
        protected static bool Reachable(Vector3 a, Vector3 b, float maxLen)
        {
            if (_path == null) _path = new NavMeshPath();
            if (!NavMesh.CalculatePath(a, b, NavMesh.AllAreas, _path) || _path.status != NavMeshPathStatus.PathComplete) return false;
            Vector3[] c = _path.corners;
            float len = 0f;
            for (int i = 1; i < c.Length; i++) len += Vector3.Distance(c[i - 1], c[i]);
            return len <= maxLen;
        }

        // ================================================================ searching
        // Lost the player: it goes to where it last knew they were, looks around, then checks a few spots nearby on the
        // same floor (often walking right up to the hiding place they are in, standing there, and walking on) before
        // it goes back to its rounds. A noise sends it to look the same way.

        private readonly List<Vector3> _searchPts = new List<Vector3>();
        private int _searchIdx;
        private float _searchLook, _searchSince, _searchTurn;

        protected bool IsSearching => _searchIdx < _searchPts.Count;
        protected virtual float SearchSpeed => 1.9f;

        protected void ClearSearch()
        {
            _searchPts.Clear();
            _searchIdx = 0;
            _searchLook = 0f;
        }

        protected void BeginSearch(Vector3 around, int extra, float radius, bool passHidingPlaces)
        {
            ClearSearch();
            if (!NavMesh.SamplePosition(around, out NavMeshHit h0, 1.5f, NavMesh.AllAreas) || !CanWalk(h0.position)) return;
            Vector3 c = h0.position;
            _searchPts.Add(c);
            int want = extra + 1;
            if (passHidingPlaces)
            {
                want++;
                HideSpot near = null;
                float nd = radius + 1.5f;
                foreach (HideSpot s in Game.I.Level.HideSpots)
                {
                    if (s == null) continue;
                    float d = Vector3.Distance(s.Exit, c);
                    if (d < nd && Mathf.Abs(s.Exit.y - c.y) < 1f)
                    {
                        nd = d;
                        near = s;
                    }
                }
                if (near != null && Random.value < 0.8f &&
                    NavMesh.SamplePosition(near.Exit + near.Front * 0.5f, out NavMeshHit hn, 1f, NavMesh.AllAreas) && Reachable(c, hn.position, radius * 2.5f))
                    _searchPts.Add(hn.position);
            }
            for (int i = 0; i < 14 && _searchPts.Count < want; i++)
            {
                Vector2 r = Random.insideUnitCircle.normalized * Random.Range(radius * 0.4f, radius);
                if (!NavMesh.SamplePosition(c + new Vector3(r.x, 0f, r.y), out NavMeshHit h, 1.2f, NavMesh.AllAreas)) continue;
                if (Mathf.Abs(h.position.y - c.y) > 0.7f || !CanWalk(h.position)) continue;
                if (!Reachable(c, h.position, radius * 2.2f)) continue;
                _searchPts.Add(h.position);
            }
            _searchSince = Time.time;
        }

        /// <summary>Goes to look where a sound came from.</summary>
        protected void Investigate(Vector3 pos)
        {
            if (CanWalk(pos)) BeginSearch(pos, 1, 3f, false);
        }

        /// <summary>Walks the search points, stopping at each to look around. False once there is nothing left to search.</summary>
        protected bool SearchStep(float speed)
        {
            if (_searchIdx >= _searchPts.Count) return false;
            if (_searchLook > 0f)
            {
                _searchLook -= Time.deltaTime;
                Halt();
                transform.Rotate(0f, _searchTurn * Mathf.Sin(_searchLook * 2.2f) * 85f * Time.deltaTime, 0f);
                if (_searchLook <= 0f)
                {
                    _searchIdx++;
                    _searchSince = Time.time;
                    if (_searchIdx >= _searchPts.Count && _searchPts.Count > 0)
                    {
                        // nothing there: it moves on, well away, and leaves that corner alone for a while
                        _avoidPos = _searchPts[0];
                        _avoidUntil = Time.time + 60f;
                        _hasRoamDest = false;
                        _roamWait = 0f;
                    }
                }
                return true;
            }
            MoveTo(_searchPts[_searchIdx], speed);
            if (Arrived(0.6f) && Time.time - _searchSince > 0.3f || Time.time - _searchSince > 6f)
            {
                _searchLook = Random.Range(1.0f, 2.0f);
                _searchTurn = Random.value < 0.5f ? -1f : 1f;
            }
            return true;
        }

        // ================================================================ senses

        protected static bool Alive(Player p) => p != null && p.State != Player.Mode.Out && !Game.I.Ending;

        /// <summary>
        /// Line-of-sight check. Dark rooms shorten sight a lot; a lit flashlight gives the player away from far.
        /// </summary>
        protected bool CanSee(Player p, float range, float fovDot = 0f, bool locked = false)
        {
            if (!Alive(p) || p.Hidden || p.State == Player.Mode.Carried) return false;
            Vector3 eye = SightEye;
            Vector3 target = p.ChestPos;
            Vector3 d = target - eye;
            float dist = d.magnitude;
            float light = Game.I.LightAt(p.transform.position + Vector3.up);
            // once it is after you, the dark no longer hides you much
            float eff = range * Mathf.Lerp(locked ? 0.8f : 0.35f, 1f, light);
            if (p.FlashlightOn && Vector3.Dot(p.Cam.transform.forward, -d.normalized) > 0.2f) eff = Mathf.Max(eff, range * 1.2f);
            if (p.Crouching) eff *= 0.75f;
            if (dist > eff) return false;
            if (dist > 1.5f && Vector3.Dot(Forward, d / dist) < fovDot) return false;
            if (!ClearLine(eye, target) && !ClearLine(eye, p.HeadPos)) return false;
            if (ShutDoorBetween(Pos, p.transform.position)) return false;
            _lastSeenTime = Time.time;
            _lastSeenPos = p.transform.position;
            ClearSearch();
            return true;
        }

        protected float SinceSeen => Time.time - _lastSeenTime;

        // ================================================================ pursuit

        /// <summary>How long it keeps following where the player really is after losing sight (it hears them going).</summary>
        protected virtual float TrackMemory => 3.5f;
        /// <summary>Where it is heading in a chase: the player while it sees or hears them, then the last place it knew.</summary>
        protected Vector3 _trackPos;

        /// <summary>
        /// Chase sight: looks all round, and the dark hides you much less. For a moment after losing sight it still
        /// follows where you really go (round the corner, up the stairs). Returns whether it actually sees you.
        /// </summary>
        protected bool Track(Player t, float range)
        {
            bool sees = CanSee(t, range, -1f, true);
            if (sees || SinceSeen < TrackMemory && (t.State == Player.Mode.Normal || t.State == Player.Mode.Knocked))
                _trackPos = OnFloor(t.transform.position);
            return sees;
        }

        /// <summary>The walkable floor right under a point (so a chase never aims at another storey's floor).</summary>
        private static Vector3 OnFloor(Vector3 p)
        {
            return NavMesh.SamplePosition(p, out NavMeshHit h, 1f, NavMesh.AllAreas) && Mathf.Abs(h.position.y - p.y) < 0.7f ? h.position : p;
        }

        /// <summary>It knows where the player is right now (hit by something they threw, they climbed out ...).</summary>
        protected void Alert(Player p)
        {
            if (p == null) return;
            _trackPos = _lastSeenPos = OnFloor(p.transform.position);
            _lastSeenTime = Mathf.Max(_lastSeenTime, Time.time - TrackMemory * 0.5f);
        }

        // ================================================================ hiding places

        private HideSpot _extractSpot;
        private float _extractAt, _reachAt;
        public bool Extracting => _extractSpot != null;
        protected virtual float ExtractSpeed => 3f;
        /// <summary>Not to be interrupted right now (eating, carrying, giving birth ...).</summary>
        protected virtual bool Busy => false;

        /// <summary>Does it see the player getting into a hiding place right now?</summary>
        public bool Witnesses(Player p, HideSpot spot)
        {
            if (Dead || !isActiveAndEnabled || !Game.I.MonstersActive || Stunned || Busy || Extracting) return false;
            if (!Alive(p) || spot == null || !CanWalk(spot.Exit)) return false;
            Vector3 eye = SightEye, head = p.HeadPos;
            Vector3 d = head - eye;
            float dist = d.magnitude;
            bool onIt = IsHunting && Target == p;
            // a shut door between you: it neither saw nor heard which hiding place you took
            if (ShutDoorBetween(Pos, p.transform.position)) return false;
            // it was right behind you a moment ago: it heard you get in
            if (onIt && SinceSeen < 1.2f && dist < 9f) return true;
            float range = onIt ? 22f : 15f;
            if (dist > range) return false;
            if (!onIt)
            {
                if (dist > 1.5f && Vector3.Dot(Forward, d / Mathf.Max(0.01f, dist)) < -0.1f) return false;
                float eff = p.FlashlightOn ? range : range * Mathf.Lerp(0.4f, 1f, Game.I.LightAt(head));
                if (dist > eff) return false;
            }
            return ClearLine(eye, head) || ClearLine(eye, p.ChestPos);
        }

        /// <summary>It watched the player get into a hiding place: it goes straight there and drags them out.</summary>
        public void Discover(HideSpot spot)
        {
            if (Dead || spot == null || Extracting) return;
            _extractSpot = spot;
            _extractAt = Time.time;
            _reachAt = -1f;
            Target = P;
            ClearSearch();
            StopRoam();
            OnDiscover(spot);
        }

        protected virtual void OnDiscover(HideSpot spot) { }

        /// <summary>The player has just been dragged out in front of it. By default it kills them there.</summary>
        protected virtual void OnExtract(Player p, HideSpot spot) => Game.I.Caught("found", this);

        private void ExtractTick()
        {
            Player p = P;
            HideSpot s = _extractSpot;
            bool inThere = Alive(p) && (p.HiddenIn == s || p.HidingInto == s);
            if (!inThere || Time.time - _extractAt > 25f)
            {
                // they got out in time (or it cannot get there): back to its own business, knowing where they are
                _extractSpot = null;
                if (Alive(p) && !p.Hidden) Alert(p);
                return;
            }
            if (Stunned)
            {
                Halt();
                return;
            }
            Vector3 at = s.Exit;
            float d = FlatDist(Pos, at);
            // really in front of it: close, and no wall or shut door between it and the spot
            bool there = (d < 0.65f || d < 1.3f && Arrived(0.4f)) && Mathf.Abs(at.y - Pos.y) < 1.2f &&
                         ClearLine(Pos + Vector3.up * 1.0f, at + Vector3.up * 1.0f) && !ShutDoorBetween(Pos, at);
            if (!there && _reachAt < 0f)
            {
                MoveTo(at, ExtractSpeed);
                return;
            }
            Halt();
            FaceTowards(s.transform.position, 600f);
            if (p.HiddenIn != s) return;           // still climbing in: it waits right there
            if (_reachAt < 0f)
            {
                // the doors fly open: it is right there
                _reachAt = Time.time;
                foreach (Door door in s.Doors) door.SetOpen(true, 6f, false);
                return;
            }
            if (Time.time - _reachAt < 0.45f) return;
            _extractSpot = null;
            p.PulledOut(this);
            OnExtract(p, s);
        }

        private void OnNoiseHeard(Vector3 pos, float radius, NoiseKind kind, bool byMonster)
        {
            if (Dead || !isActiveAndEnabled || byMonster) return;
            float d = Vector3.Distance(pos, SightEye);
            if (d > radius) return;
            // walls, shut doors and floors muffle sound
            if (!ClearLine(SightEye, pos + Vector3.up * 0.3f))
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

        /// <summary>Hit with the hammer in the player's hand (head: the blow was aimed at its head).</summary>
        public void HitByMelee(Vector3 dir, bool head)
        {
            if (Dead) return;
            _flinch = 0.35f;
            OnMelee(head, dir);
        }

        /// <summary>
        /// Default: it reels back a step and a quarter of its health goes (at least 35), half of it on the head - four
        /// blows kill, two on the head, however much it has eaten.
        /// </summary>
        protected virtual void OnMelee(bool head, Vector3 dir)
        {
            Shove(dir, 1.6f);
            Stun(0.35f);
            Damage(Mathf.Max(35f, MaxHealth * 0.25f) * (head ? 2f : 1f), dir);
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
            if (Time.time + seconds > _stunUntil)
            {
                _stunUntil = Time.time + seconds;
                StunLength = seconds;
            }
            Halt();
        }

        /// <summary>How long the current stun was when it began (a long one knocks it down).</summary>
        protected float StunLength { get; private set; }

        /// <summary>Seconds of the stun still to go (0 when it can move).</summary>
        protected float StunLeft => Mathf.Max(0f, _stunUntil - Time.time);

        /// <summary>
        /// A shotgun blast: how many pellets hit, how many of them in the head, and their damage (already worked out
        /// from the range). Default: thrown back a step, staggered, hurt.
        /// </summary>
        public void HitByBlast(int pellets, int headPellets, float damage, Vector3 dir)
        {
            if (Dead || pellets <= 0) return;
            _flinch = 0.5f;
            OnBlast(pellets, headPellets, damage, dir);
        }

        protected virtual void OnBlast(int pellets, int headPellets, float damage, Vector3 dir)
        {
            Shove(dir, 1.5f + pellets * 0.3f);
            Stun(Mathf.Clamp(0.25f + pellets * 0.06f, 0.3f, 0.9f));
            Damage(damage, dir);
        }

        private Vector3 _shove;

        // ---------------------------------------------------------------- knocked down (the player's shove, F)

        private Transform _fall;
        private float _downAt = -99f, _downLen, _thudAt = -1f;
        private Vector3 _downDir;
        private CharacterController _passThrough;

        /// <summary>Lying on the floor after a shove.</summary>
        public bool KnockedDown => Time.time - _downAt < _downLen;
        /// <summary>How long it stays down (getting up included).</summary>
        protected virtual float KnockDownTime => 2.4f;
        /// <summary>How far it tips over (degrees): flat on its back for a person.</summary>
        protected virtual float FallAngle => 80f;
        /// <summary>Raises the pivot as it turns over (for one that flips right over, so it lands on its back, not in the floor).</summary>
        protected virtual float FallLift => 0f;

        /// <summary>
        /// Shoved hard (dir: away from the player): it goes over backwards and lies there a moment, then gets up. The
        /// player can step over it meanwhile. Not when it is already down or stunned for a while. True if it fell.
        /// </summary>
        public bool KnockDown(Vector3 dir, Player by)
        {
            if (Dead || KnockedDown || StunLeft > 1f) return false;
            dir.y = 0f;
            _downDir = dir.sqrMagnitude > 1e-4f ? dir.normalized : -Forward;
            _downAt = Time.time;
            _downLen = KnockDownTime;
            _flinch = 0.5f;
            Stun(_downLen);
            Shove(_downDir, 3.4f);
            _thudAt = Time.time + 0.3f;
            if (by != null && by.CC != null && Body != null)
            {
                Physics.IgnoreCollision(by.CC, Body, true);
                _passThrough = by.CC;
            }
            OnKnockedDown(_downDir);
            return true;
        }

        protected virtual void OnKnockedDown(Vector3 dir) { }

        private void DownTick()
        {
            if (_thudAt > 0f && Time.time >= _thudAt)
            {
                _thudAt = -1f;
                PlaySfx("land", 0.9f, Random.Range(0.8f, 0.9f));   // hits the floor
            }
            if (_passThrough != null && !KnockedDown)
            {
                Physics.IgnoreCollision(_passThrough, Body, false);
                _passThrough = null;
            }
        }

        /// <summary>The fall itself, round the pivot at its feet: over fast, a small bounce, up again at the end.</summary>
        private void PoseFall()
        {
            if (_fall == null) return;
            float t = Time.time - _downAt;
            if (Dead || t < 0f || t >= _downLen)
            {
                if (_fall.localRotation != Quaternion.identity || _fall.localPosition != Vector3.zero)
                {
                    _fall.localRotation = Quaternion.identity;
                    _fall.localPosition = Vector3.zero;
                }
                return;
            }
            float down = Mathf.Clamp01(t / 0.32f);
            down *= down;
            float up = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - (_downLen - 0.6f)) / 0.6f));
            float a = FallAngle * down * (1f - up);
            if (t > 0.32f && t < 0.5f) a -= 5f * Mathf.Sin((t - 0.32f) / 0.18f * Mathf.PI) * (1f - up);
            Vector3 axis = transform.InverseTransformDirection(Vector3.Cross(Vector3.up, _downDir));
            _fall.localRotation = Quaternion.AngleAxis(a, axis);
            _fall.localPosition = Vector3.up * (FallLift * (1f - Mathf.Cos(a * Mathf.Deg2Rad)) * 0.5f);
        }

        /// <summary>Thrown back (metres per second at first, over a quarter of a second): along the nav mesh, never through a door.</summary>
        protected void Shove(Vector3 dir, float speed)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) return;
            _shove = dir.normalized * speed;
        }

        private void ApplyShove(float dt)
        {
            if (_shove.sqrMagnitude < 1e-4f || Agent == null || !Agent.enabled || !Agent.isOnNavMesh) return;
            Agent.Move(_shove * dt);
            _shove = Vector3.MoveTowards(_shove, Vector3.zero, 14f * dt);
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
