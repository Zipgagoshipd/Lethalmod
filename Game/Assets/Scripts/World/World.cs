using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongHouse
{
    internal interface IInteractable
    {
        bool CanInteract(Player p);
        void Interact(Player p);
    }

    internal enum NoiseKind
    {
        Step,
        Run,
        Door,
        Drop,
        Crash,
        Creak,
        Voice,
        Music,
        Food,
    }

    /// <summary>
    /// Sounds the monsters can hear. Radius = how far it carries through open air.
    /// byMonster: made by a monster (a snort, its arrows hitting a wall) - the others ignore it, so they only ever
    /// come after what the player does.
    /// </summary>
    internal static class Noise
    {
        public static event Action<Vector3, float, NoiseKind, bool> Heard;

        public static void Make(Vector3 pos, float radius, NoiseKind kind, bool byMonster = false)
        {
            if (radius <= 0f) return;
            Heard?.Invoke(pos, radius, kind, byMonster);
        }

        public static void Clear() => Heard = null;
    }

    // ====================================================================== doors

    internal class Door : MonoBehaviour, IInteractable
    {
        public float Sign = 1f, Angle = 95f;
        public bool Small, StartRoomDoor;
        public bool Locked;
        public float Open;            // 0 closed .. 1 open
        /// <summary>A wardrobe or locker door: using it means getting in.</summary>
        public HideSpot Hide;
        protected float _target, _speed = 1.6f;
        private Quaternion _closed;
        private AudioSource _src;
        /// <summary>How far of Angle it may swing on the side it opens to now (a wall or furniture can stop it short).</summary>
        private float _reach = 1f;
        private static readonly Collider[] _hits = new Collider[16];

        protected virtual void Awake()
        {
            _closed = transform.localRotation;
            _src = Sfx.Attach(gameObject, Small ? 8f : 14f);
        }

        public bool IsOpen => _target > 0.5f;

        public virtual bool CanInteract(Player p) => Hide == null || Hide.CanInteract(p);

        public virtual void Interact(Player p)
        {
            if (Hide != null)
            {
                Hide.Interact(p);
                return;
            }
            if (Locked)
            {
                Sfx.PlayOn(_src, "door_locked", 0.8f);
                Noise.Make(transform.position, 5f, NoiseKind.Door);
                return;
            }
            Vector3 look = p.Cam.transform.forward;
            look.y = 0f;
            SetOpen(!IsOpen, 1.6f, true, p.transform.position - look.normalized * 0.4f);
        }

        /// <summary>
        /// Room doors swing either way: always away from whoever opens them (pushed open, never pulled into their face).
        /// Wardrobe and cabinet doors and the front door only open the way they are hung.
        /// </summary>
        private bool PushOpens => !Small && Hide == null && !(this is FrontDoor);

        public void SetOpen(bool open, float speed, bool byPlayer, Vector3? from = null)
        {
            if (Locked && open) return;
            if ((_target > 0.5f) == open) return;
            if (open && from.HasValue && PushOpens && Open < 0.02f) SwingAwayFrom(from.Value);
            _target = open ? 1f : 0f;
            _speed = speed;
            string clip = Small ? (open ? "cabinet_open" : "cabinet_close") : (open ? "door_open" : "door_close");
            Sfx.PlayOn(_src, clip, speed > 2.5f ? 1f : 0.75f, Random.Range(0.92f, 1.06f));
            if (byPlayer) Noise.Make(transform.position, Small ? 3f : (open ? 6f : 7f), NoiseKind.Door);
        }

        /// <summary>Moves to any opening (0..1), e.g. pulled shut but left a crack open to look through.</summary>
        public void SetTarget(float target, float speed)
        {
            if (Locked && target > 0.01f) return;
            target = Mathf.Clamp01(target);
            if (Mathf.Abs(target - _target) < 0.01f) return;
            bool closing = target < _target;
            _target = target;
            _speed = speed;
            string clip = Small ? (closing ? "cabinet_close" : "cabinet_open") : (closing ? "door_close" : "door_open");
            Sfx.PlayOn(_src, clip, closing ? 0.6f : 0.75f, Random.Range(0.92f, 1.06f));
        }

        public void Snap(bool open)
        {
            _target = Open = open ? 1f : 0f;
            Apply();
        }

        protected virtual void Update()
        {
            if (!Mathf.Approximately(Open, _target))
            {
                Open = Mathf.MoveTowards(Open, _target, Time.deltaTime * _speed);
                Apply();
            }
            if (_forcedAt > 0f)
            {
                // a monster on the other side is working the handle: the door jolts in its frame
                float k = Time.time - _forcedAt;
                if (k > ForceTime + 0.3f || Open > 0.05f) _forcedAt = 0f;
                else if (Open < 0.01f) transform.localRotation = _closed * Quaternion.Euler(0f, Mathf.Sin(k * 38f) * 1.2f * Mathf.Clamp01(k * 4f), 0f);
            }
        }

        /// <summary>How long a monster has to work a shut door before it gives.</summary>
        public const float ForceTime = 1.5f;
        private float _forcedAt, _nextRattle;

        /// <summary>A monster pulls at the handle (call every frame while it waits). True once the door gives.</summary>
        public bool Force(Monster m, float workedFor)
        {
            if (_forcedAt <= 0f) _forcedAt = Time.time;
            if (Time.time >= _nextRattle)
            {
                _nextRattle = Time.time + Random.Range(0.35f, 0.5f);
                Sfx.PlayOn(_src, "door_locked", 0.9f, Random.Range(0.9f, 1.05f));
            }
            if (workedFor < ForceTime) return false;
            _forcedAt = 0f;
            SetOpen(true, 3.5f, false, m.transform.position);
            return true;
        }

        private void Apply()
        {
            float e = Open * Open * (3f - 2f * Open);
            // the exporter keeps the house's handedness: opening towards local +Y (house) is a negative yaw here,
            // which swings the leaf (local +X from the hinge) towards the closed door's local +Z
            transform.localRotation = _closed * Quaternion.Euler(0f, -Sign * Angle * _reach * e, 0f);
        }

        private Quaternion ClosedWorld => (transform.parent != null ? transform.parent.rotation : Quaternion.identity) * _closed;

        /// <summary>Picks the side away from <paramref name="who"/> and how far the leaf can swing that way.</summary>
        private void SwingAwayFrom(Vector3 who)
        {
            Vector3 local = Quaternion.Inverse(ClosedWorld) * (who - transform.position);
            Sign = local.z > 0f ? -1f : 1f;
            _reach = FreeReach(Sign);
        }

        /// <summary>Sweeps the leaf through its swing and stops it short of the first wall or piece of furniture.</summary>
        private float FreeReach(float sign)
        {
            if (!LeafBounds(out Bounds b)) return 1f;
            Vector3 min = b.min, max = b.max;
            // leave out the hinge edge, the floor and the top (they touch the frame) and test a thin slab
            var lc = new Vector3((min.x + 0.12f + max.x - 0.03f) * 0.5f, (min.y + 0.15f + max.y - 0.1f) * 0.5f, b.center.z);
            var half = new Vector3(Mathf.Max(0.05f, (max.x - 0.03f - min.x - 0.12f) * 0.5f), Mathf.Max(0.1f, (max.y - 0.1f - min.y - 0.15f) * 0.5f), 0.012f);
            Quaternion closed = ClosedWorld;
            Vector3 hinge = transform.position;
            float free = 0f;
            for (float a = 10f; a <= Angle + 0.01f; a += 5f)
            {
                Quaternion q = closed * Quaternion.Euler(0f, -sign * a, 0f);
                int n = Physics.OverlapBoxNonAlloc(hinge + q * lc, half, _hits, q, Layers.Solid, QueryTriggerInteraction.Ignore);
                bool hit = false;
                for (int i = 0; i < n && !hit; i++)
                    hit = _hits[i] != null && !_hits[i].transform.IsChildOf(transform);
                if (hit) break;
                free = a;
            }
            return Mathf.Clamp(free / Angle, 0.35f, 1f);
        }

        /// <summary>The leaf's box colliders in the door's own (closed) space.</summary>
        private bool LeafBounds(out Bounds b)
        {
            b = default;
            bool any = false;
            foreach (BoxCollider bc in GetComponentsInChildren<BoxCollider>())
            {
                Transform t = bc.transform;
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f);
                    Vector3 w = t.TransformPoint(bc.center + Vector3.Scale(c, bc.size));
                    Vector3 l = Quaternion.Inverse(transform.rotation) * (w - transform.position);
                    if (!any) b = new Bounds(l, Vector3.zero);
                    else b.Encapsulate(l);
                    any = true;
                }
            }
            return any;
        }
    }

    /// <summary>The front door: opens only when its three locks are gone. Opening it ends the game.</summary>
    internal class FrontDoor : Door
    {
        public readonly List<Lock> Locks = new List<Lock>();

        protected override void Awake()
        {
            base.Awake();
            Locked = true;
        }

        public int LocksLeft
        {
            get
            {
                int n = 0;
                foreach (Lock l in Locks)
                    if (l != null && !l.Removed) n++;
                return n;
            }
        }

        public override void Interact(Player p)
        {
            Locked = LocksLeft > 0;
            if (Locked)
            {
                Sfx.Play("door_rattle", transform.position + Vector3.up, 1f);
                Noise.Make(transform.position, 10f, NoiseKind.Door);
                p.Shake(0.4f, 0.15f);
                return;
            }
            Game.I.BeginEscape(this);
        }
    }

    /// <summary>One of the front door's locks. Each needs a specific item.</summary>
    internal class Lock : MonoBehaviour, IInteractable
    {
        public string Kind = "padlock";
        public FrontDoor Door;
        public bool Removed;

        public string NeedsItem => Kind == "padlock" ? "padkey" : Kind == "planks" ? "hammer" : "brasskey";

        public bool CanInteract(Player p) => !Removed;

        public void Interact(Player p)
        {
            if (Removed) return;
            Item held = p.Held;
            if (held == null || held.Kind != NeedsItem)
            {
                Sfx.Play(Kind == "planks" ? "plank_knock" : "lock_rattle", transform.position, 0.9f);
                if (Door != null) Noise.Make(Door.transform.position, 6f, NoiseKind.Door);
                return;
            }
            StartCoroutine(Unlock(p, held));
        }

        private System.Collections.IEnumerator Unlock(Player p, Item tool)
        {
            Removed = true;
            Vector3 at = GetComponentInChildren<Renderer>() != null ? GetComponentInChildren<Renderer>().bounds.center : transform.position;
            if (Kind == "padlock")
            {
                p.ConsumeHeld();
                Sfx.Play("lock_turn", at, 1f);
                yield return new WaitForSeconds(0.6f);
                Sfx.Play("chain_fall", at, 1f);
                Noise.Make(at, 10f, NoiseKind.Crash);
                Drop(gameObject);
            }
            else if (Kind == "planks")
            {
                // pry the boards off one by one
                var boards = new List<Transform>();
                foreach (Transform c in transform) boards.Add(c);
                Sfx.Play("plank_pry", at, 1f);
                Noise.Make(at, 12f, NoiseKind.Crash);
                p.Shake(0.5f, 0.2f);
                yield return new WaitForSeconds(0.7f);
                Sfx.Play("plank_pry", at + Vector3.down * 0.6f, 1f, 0.9f);
                Noise.Make(at, 12f, NoiseKind.Crash);
                Drop(gameObject);
            }
            else
            {
                p.ConsumeHeld();
                Sfx.Play("lock_turn", at, 1f, 0.85f);
                yield return new WaitForSeconds(0.35f);
                Sfx.Play("lock_clunk", at, 1f);
                Noise.Make(at, 6f, NoiseKind.Door);
                gameObject.SetActive(false);
            }
            Game.I.OnLockRemoved(this);
        }

        /// <summary>The lock's parts fall to the floor as loose physics bodies.</summary>
        private static void Drop(GameObject go)
        {
            go.layer = Layers.Item;
            foreach (Collider c in go.GetComponentsInChildren<Collider>()) c.enabled = false;
            var bc = go.AddComponent<BoxCollider>();
            Bounds b = new Bounds(go.transform.position, Vector3.zero);
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            bc.center = go.transform.InverseTransformPoint(b.center);
            bc.size = new Vector3(Mathf.Max(0.05f, b.size.x), Mathf.Max(0.05f, b.size.y), Mathf.Max(0.05f, b.size.z));
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 2f;
            rb.AddForce(new Vector3(Random.Range(-1f, 1f), 0.5f, 2f), ForceMode.Impulse);
            rb.AddTorque(Random.onUnitSphere * 2f, ForceMode.Impulse);
            go.AddComponent<SelfDestruct>().After = 30f;
        }
    }

    internal class SelfDestruct : MonoBehaviour
    {
        public float After = 10f;
        private void Start() => Destroy(gameObject, After);
    }

    internal class Drawer : MonoBehaviour, IInteractable
    {
        public float Slide = 0.35f;
        private Vector3 _closed;
        private float _open, _target;
        private AudioSource _src;

        private void Awake()
        {
            _closed = transform.localPosition;
            _src = Sfx.Attach(gameObject, 7f);
        }

        public bool CanInteract(Player p) => true;

        public void Interact(Player p)
        {
            _target = _target > 0.5f ? 0f : 1f;
            Sfx.PlayOn(_src, _target > 0.5f ? "drawer_open" : "drawer_close", 0.8f, Random.Range(0.95f, 1.1f));
            Noise.Make(transform.position, 3.5f, NoiseKind.Door);
        }

        private void Update()
        {
            if (Mathf.Approximately(_open, _target)) return;
            _open = Mathf.MoveTowards(_open, _target, Time.deltaTime * 3f);
            float e = _open * _open * (3f - 2f * _open);
            transform.localPosition = _closed + transform.localRotation * new Vector3(0f, 0f, -Slide * e);
        }
    }

    // ====================================================================== hiding

    internal class HideSpot : MonoBehaviour, IInteractable
    {
        public string Type = "wardrobe";
        /// <summary>Where you stand when you get out (and where a monster stands to drag you out). On the floor.</summary>
        public Vector3 Exit;
        public bool HasExit;
        /// <summary>The exit in the furniture's own space (beds: beside the open side).</summary>
        public Vector3 ExitLocal;
        public bool HasExitLocal;
        public readonly List<Door> Doors = new List<Door>();
        public Transform Furniture;

        public bool IsBed => Type == "bed";

        private void Start()
        {
            Transform parent = transform.parent;
            if (parent != null && parent != Game.I.Level.Root && parent.name != "Static") Furniture = parent;
            if (Furniture != null)
            {
                if (!IsBed)
                    foreach (Door d in Furniture.GetComponentsInChildren<Door>(true))
                    {
                        Doors.Add(d);
                        d.Hide = this;
                    }
                // using the furniture itself (the bed, the wardrobe's sides) works too
                if (Furniture.GetComponent<HideProxy>() == null) Furniture.gameObject.AddComponent<HideProxy>().Spot = this;
            }
            if (HasExitLocal && Furniture != null)
            {
                Exit = Furniture.TransformPoint(ExitLocal);
                HasExit = true;
            }
            if (!HasExit)
            {
                Exit = transform.position + Front * (IsBed ? 0.9f : 0.85f);
                Exit.y = transform.position.y - (IsBed ? 0.16f : 1.55f);
            }
            if (UnityEngine.AI.NavMesh.SamplePosition(Exit, out UnityEngine.AI.NavMeshHit hit, 0.8f, UnityEngine.AI.NavMesh.AllAreas)) Exit = hit.position;
        }

        /// <summary>The way the hidden player looks out (the house's "front" axis).</summary>
        public Vector3 Front => -transform.forward;

        public bool CanInteract(Player p) => p.State == Player.Mode.Normal && p.HiddenIn == null;

        public void Interact(Player p) => p.EnterHide(this);
    }

    /// <summary>Lets the player get in by using the furniture itself (the bed, the wardrobe's body).</summary>
    internal class HideProxy : MonoBehaviour, IInteractable
    {
        public HideSpot Spot;
        public bool CanInteract(Player p) => Spot != null && Spot.CanInteract(p);
        public void Interact(Player p) => p.EnterHide(Spot);
    }

    // ====================================================================== props with life

    internal class FlickerLight : MonoBehaviour
    {
        public Light L;
        public float Base, Flicker;
        public string Kind = "point";
        private float _seed, _off, _nextBlink;
        public bool ForcedOff;

        public static FlickerLight Create(Transform t, Dictionary<string, string> tg)
        {
            var l = t.gameObject.AddComponent<Light>();
            l.type = LightType.Point;
            Vector3 c = Level.Vec(tg, "color", Vector3.one);
            l.color = new Color(c.x, c.y, c.z);
            l.intensity = Level.F(tg, "intensity", 1f) * 1.35f;
            l.range = Level.F(tg, "range", 5f);
            bool shadows = Level.F(tg, "shadows") > 0.5f && Platform.LampShadows;   // phones: no lamp shadows
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.9f;
            l.shadowBias = 0.03f;
            l.shadowNormalBias = 0.3f;
            l.renderMode = shadows ? LightRenderMode.ForcePixel : LightRenderMode.Auto;
            var f = t.gameObject.AddComponent<FlickerLight>();
            f.L = l;
            f.Base = l.intensity;
            f.Flicker = Level.F(tg, "flicker");
            f.Kind = tg.TryGetValue("type", out string k) ? k : "point";
            f._seed = Random.value * 100f;
            return f;
        }

        private void Update()
        {
            if (L == null) return;
            if (ForcedOff)
            {
                L.intensity = 0f;
                return;
            }
            float t = Time.time + _seed;
            float v = 1f;
            switch (Kind)
            {
                case "tv":
                    v = 0.55f + 0.45f * Mathf.PerlinNoise(t * 9f, 0f) * (Random.value > 0.97f ? 0.3f : 1f);
                    L.color = Color.Lerp(new Color(0.5f, 0.6f, 1f), new Color(0.85f, 0.9f, 1f), Mathf.PerlinNoise(0f, t * 3f));
                    break;
                case "tube":
                    if (Time.time >= _nextBlink)
                    {
                        _nextBlink = Time.time + Random.Range(0.4f, 6f);
                        _off = Random.value < 0.6f ? Random.Range(0.04f, 0.35f) : 0f;
                    }
                    if (_off > 0f)
                    {
                        _off -= Time.deltaTime;
                        v = Random.value < 0.5f ? 0.05f : 0.6f;
                    }
                    break;
                default:
                    if (Flicker > 0f)
                    {
                        float n = Mathf.PerlinNoise(t * (Flicker > 0.4f ? 7f : 2.5f), _seed);
                        v = 1f - Flicker * 0.6f + Flicker * 0.6f * n;
                        if (Flicker < 0.4f && Random.value < 0.002f) _off = 0.12f;
                        if (_off > 0f)
                        {
                            _off -= Time.deltaTime;
                            v *= 0.15f;
                        }
                    }
                    break;
            }
            L.intensity = Base * v * Game.LightScale;
        }
    }

    internal class AmbientSound : MonoBehaviour
    {
        public static void Create(Transform t, string kind)
        {
            AudioClip c = Res.Clip("amb_" + kind);
            if (c == null) return;
            var s = t.gameObject.AddComponent<AudioSource>();
            s.clip = c;
            s.loop = true;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 1f;
            s.maxDistance = kind == "clock" ? 14f : kind == "boiler" ? 12f : 8f;
            s.volume = kind == "tv" ? 0.35f : 0.6f;
            s.dopplerLevel = 0f;
            s.time = Random.Range(0f, c.length * 0.9f);
            s.Play();
            t.gameObject.AddComponent<AmbientSound>();
        }
    }

    internal class TvScreen : MonoBehaviour, IInteractable
    {
        private Material _mat;
        private Texture2D _noise;
        private Color32[] _px;
        private float _next;
        public bool On = true;

        private void Start()
        {
            var r = GetComponent<MeshRenderer>();
            if (r == null) return;
            _mat = new Material(r.sharedMaterial);
            r.sharedMaterial = _mat;
            _noise = new Texture2D(96, 72, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            _px = new Color32[96 * 72];
            _mat.EnableKeyword("_EMISSION");
            _mat.SetTexture("_EmissionMap", _noise);
            _mat.SetTexture("_MainTex", _noise);
        }

        private void Update()
        {
            if (_mat == null || Time.time < _next) return;
            _next = Time.time + 1f / 20f;
            if (!On)
            {
                _mat.SetColor("_EmissionColor", Color.black);
                return;
            }
            int roll = Random.Range(0, 72);
            for (int i = 0; i < _px.Length; i++)
            {
                byte v = (byte)Random.Range(20, 230);
                if ((i / 96 + roll) % 72 < 3) v = (byte)Mathf.Min(255, v + 40);
                _px[i] = new Color32(v, v, (byte)Mathf.Min(255, v + 10), 255);
            }
            _noise.SetPixels32(_px);
            _noise.Apply(false);
            _mat.SetColor("_EmissionColor", new Color(0.9f, 0.95f, 1.1f) * Random.Range(0.75f, 1f));
        }

        public bool CanInteract(Player p) => true;

        public void Interact(Player p)
        {
            On = !On;
            Sfx.Play("tv_click", transform.position, 0.7f);
            foreach (FlickerLight f in Game.I.Level.Lights)
                if (f.Kind == "tv") f.ForcedOff = !On;
            foreach (AudioSource s in Compat.FindAll<AudioSource>())
                if (s.clip != null && s.clip.name == "amb_tv") s.mute = !On;
        }
    }

    internal class ClockPart : MonoBehaviour
    {
        public bool Pendulum;
        private Quaternion _base;
        private float _lastTick;

        private void Start() => _base = transform.localRotation;

        private void Update()
        {
            if (Pendulum)
            {
                float a = Mathf.Sin(Time.time * Mathf.PI) * 9f;
                transform.localRotation = _base * Quaternion.Euler(0f, 0f, a);
            }
            else
            {
                // hands: slow sweep (real time is not important; it should just move)
                transform.localRotation = _base * Quaternion.Euler(0f, 0f, -Time.time * 6f);
            }
        }
    }

    /// <summary>The hall chandelier. The brass key hangs from it; hitting it knocks the key down.</summary>
    internal class Chandelier : MonoBehaviour
    {
        private Quaternion _base;
        private Vector2 _swing, _vel;
        private Item _key;
        private Transform _string;

        private void Start()
        {
            _base = transform.localRotation;
            var sc = gameObject.AddComponent<SphereCollider>();
            sc.center = new Vector3(0f, -0.45f, 0f);
            sc.radius = 0.38f;
            gameObject.layer = Layers.Dynamic;
            _key = GetComponentInChildren<Item>(true);
            foreach (Transform c in transform)
                if (c.name.Contains("keystring")) _string = c;
        }

        public void Hit(Vector3 dir, float strength)
        {
            _vel += new Vector2(dir.z, -dir.x) * strength * 30f;
            Sfx.Play("chandelier", transform.position + Vector3.down * 0.4f, 0.9f);
            Noise.Make(transform.position, 9f, NoiseKind.Crash);
            if (_key != null && _key.transform.parent == transform)
            {
                _key.Release(dir * 1.5f);
                if (_string != null) _string.gameObject.SetActive(false);
                _key = null;
            }
        }

        private void OnCollisionEnter(Collision c)
        {
            if (c.relativeVelocity.magnitude > 2f) Hit(c.relativeVelocity.normalized, c.relativeVelocity.magnitude / 8f);
        }

        private void Update()
        {
            _vel += -_swing * 6f * Time.deltaTime;
            _vel *= Mathf.Exp(-0.6f * Time.deltaTime);
            _swing += _vel * Time.deltaTime;
            float idle = Mathf.Sin(Time.time * 0.7f) * 0.6f;
            transform.localRotation = _base * Quaternion.Euler(_swing.x + idle, 0f, _swing.y);
        }
    }

    internal class Rocker : MonoBehaviour
    {
        private Quaternion _base;
        private float _phase, _nextCreak;
        public float Amount = 1f;

        private void Start() => _base = transform.localRotation;

        private void Update()
        {
            _phase += Time.deltaTime * 1.7f;
            float a = Mathf.Sin(_phase) * 6f * Amount;
            transform.localRotation = _base * Quaternion.Euler(a, 0f, 0f);
            if (Time.time >= _nextCreak && Mathf.Abs(Mathf.Sin(_phase)) > 0.98f)
            {
                _nextCreak = Time.time + 1.2f;
                Sfx.Play("rocker_creak", transform.position, 0.35f, Random.Range(0.9f, 1.1f));
            }
        }
    }

    internal class Piano : MonoBehaviour, IInteractable
    {
        public bool CanInteract(Player p) => true;

        public void Interact(Player p)
        {
            Sfx.Play("piano_" + Random.Range(0, 4), transform.position + Vector3.up, 1f);
            Noise.Make(transform.position, 22f, NoiseKind.Music);
        }
    }
}
