using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongHouse
{
    /// <summary>
    /// The pump shotgun on the rack in the basement storage room. Click to fire: nine pellets, deadly up close and
    /// weak far away, and the whole house hears it. It pumps itself after each shot; with shells to spare it reloads
    /// one shell at a time whenever it is empty or you leave it alone for a moment (a click fires again at once,
    /// if there is a shell in it). Holds four.
    /// What a blast does: Yangmonster dies; Chichimonster and Jwmonster die to one shot up close; Pigmonster to two;
    /// Jeongmonster cannot die, it is thrown back and goes down for a good while.
    /// </summary>
    internal class Shotgun : MonoBehaviour
    {
        public const int Capacity = 4;
        /// <summary>Half-angle of the pellet cone (degrees): the crosshair draws it.</summary>
        public const float SpreadDeg = 3.6f;
        public int Loaded = 2, Reserve;

        private const int Pellets = 9;
        private const float Range = 32f, PumpLen = 0.34f, InsertTime = 0.62f, PushAt = 0.34f, TiltIn = 0.24f;
        private static readonly Vector3 Muzzle = new Vector3(0.535f, 0.034f, 0f);
        // the gun's own space: x along the barrel, y up, z its left side (the ejection port is on the right, -z)
        private static readonly Vector3 PortBelow = new Vector3(-0.005f, -0.08f, 0.03f), Port = new Vector3(0.0f, -0.017f, 0f),
            InTube = new Vector3(0.095f, 0.006f, 0f), Ejection = new Vector3(-0.03f, 0.03f, -0.022f);

        private Transform _pump, _shell;
        private Vector3 _pumpRest;
        private Light _flash;
        private float _nextShot, _lastShot = -99f, _pumpAt = -1f, _pumpT = -1f, _insertT, _kick, _reloadBlend, _flashUntil;
        private bool _reloading, _needsRack, _inserted, _spent;
        private static Material _hullMat, _brassMat;

        /// <summary>Ready to fire this instant (not pumping, not loading, a shell in it).</summary>
        public bool Ready => !_reloading && Time.time >= _nextShot && _pumpAt < 0f && Loaded > 0;
        /// <summary>The kick of the last shot, 1 right after it, back to 0 in a moment (the crosshair opens with it).</summary>
        public float Bloom => _kick;

        private void Awake()
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t != transform && t.name.EndsWith("_pump"))
                {
                    _pump = t;
                    _pumpRest = t.localPosition;
                }
        }

        public void AddShells(int n)
        {
            Reserve += Mathf.Max(0, n);
            Sfx.Play2D("shell_insert", 0.55f, 1.1f);
        }

        /// <summary>Every frame while held. <paramref name="fire"/>: the click this frame.</summary>
        public void Tick(bool fire, Player p)
        {
            float now = Time.time, dt = Time.deltaTime;
            _kick = Mathf.MoveTowards(_kick, 0f, dt * 6f);
            _reloadBlend = Mathf.MoveTowards(_reloadBlend, _reloading ? 1f : 0f, dt / (_reloading ? TiltIn : 0.18f));
            // the pump: after a shot, or to chamber a shell after loading an empty gun; out flies the spent shell
            if (_pumpAt >= 0f && now >= _pumpAt)
            {
                _pumpAt = -1f;
                _pumpT = 0f;
                Sfx.Play2D("shotgun_pump", 0.8f, Random.Range(0.96f, 1.04f));
                if (_spent)
                {
                    _spent = false;
                    Eject(p);
                }
            }
            if (_pumpT >= 0f)
            {
                _pumpT += dt;
                if (_pumpT >= PumpLen) _pumpT = -1f;
            }
            UpdatePump();

            if (_reloading)
            {
                if (fire && Loaded > 0) StopReload();   // a click fires at once
                else
                {
                    if (fire) Sfx.Play2D("shotgun_empty", 0.5f, 0.9f);
                    _insertT += dt;
                    if (!_inserted && _insertT >= PushAt)
                    {
                        // pushed home into the tube
                        _inserted = true;
                        Loaded++;
                        Reserve--;
                        Sfx.Play2D("shell_insert", 0.75f, Random.Range(0.95f, 1.05f));
                    }
                    if (_insertT >= InsertTime)
                    {
                        if (Loaded >= Capacity || Reserve <= 0) StopReload();
                        else
                        {
                            _insertT = 0f;
                            _inserted = false;
                        }
                    }
                    UpdateShell();
                    return;
                }
            }
            UpdateShell();
            if (fire && now >= _nextShot && _pumpAt < 0f)
            {
                if (Loaded > 0) Shoot(p);
                else
                {
                    Sfx.Play2D("shotgun_empty", 0.7f, Random.Range(0.95f, 1.05f));
                    _nextShot = now + 0.3f;
                    if (Reserve > 0) StartReload();
                }
                return;
            }
            // top it up when it is empty, or when nothing has happened for a moment
            if (Loaded < Capacity && Reserve > 0 && now >= _nextShot && _pumpT < 0f && _pumpAt < 0f && (Loaded == 0 || now - _lastShot > 2f))
                StartReload();
        }

        private void StartReload()
        {
            _reloading = true;
            _insertT = -TiltIn;   // the gun turns over first, then the first shell
            _inserted = false;
            _needsRack |= Loaded == 0;
        }

        private void StopReload()
        {
            _reloading = false;
            UpdateShell();
            if (_needsRack && Loaded > 0)
            {
                _needsRack = false;
                _pumpAt = Time.time + 0.22f;   // once it is level again
                _nextShot = Time.time + 0.6f;
            }
        }

        private void Shoot(Player p)
        {
            float now = Time.time;
            Loaded--;
            _lastShot = now;
            _nextShot = now + 0.85f;
            _kick = 1f;
            _spent = true;
            if (Loaded > 0) _pumpAt = now + 0.3f;   // rack: the spent shell out, the next one in
            else _needsRack = true;                  // the spent shell stays in until it is loaded and racked
            Transform cam = p.Cam.transform;
            Sfx.Play2D("shotgun_fire", 1f, Random.Range(0.97f, 1.03f));
            Noise.Make(cam.position, 30f, NoiseKind.Crash);
            Flash();
            p.Recoil(3.5f);
            Blast(cam, p);
        }

        /// <summary>The nine pellets: what each hits first. Monsters take the whole blast at once.</summary>
        private static void Blast(Transform cam, Player p)
        {
            int mask = Layers.Shot & ~(1 << Layers.Player);
            var struck = new Dictionary<Monster, Vector3>();   // pellets, head pellets, damage
            int walls = 0;
            bool chandelier = false;
            for (int i = 0; i < Pellets; i++)
            {
                float off = SpreadDeg * Mathf.Sqrt(Random.value);
                Vector3 dir = Quaternion.AngleAxis(Random.Range(0f, 360f), cam.forward) * (Quaternion.AngleAxis(off, cam.up) * cam.forward);
                // the nearest thing on the pellet's line (a buffer of one from RaycastNonAlloc is just any hit, not the
                // nearest: it gave the wall behind the monster, so nothing was ever hurt)
                if (!Physics.Raycast(cam.position, dir, out RaycastHit h, Range, mask, QueryTriggerInteraction.Ignore)) continue;
                Monster m = h.collider.GetComponentInParent<Monster>();
                if (m != null)
                {
                    if (m.Dead) continue;
                    bool head = m.IsHeadHit(h.point);
                    float dmg = Mathf.Lerp(17f, 5f, Mathf.InverseLerp(4f, 22f, h.distance)) * (head ? 1.6f : 1f);
                    struck.TryGetValue(m, out Vector3 s);
                    struck[m] = s + new Vector3(1f, head ? 1f : 0f, dmg);
                    continue;
                }
                Chandelier ch = h.collider.GetComponentInParent<Chandelier>();
                if (ch != null)
                {
                    if (!chandelier) ch.Hit(dir, 1.5f);
                    chandelier = true;
                    continue;
                }
                Item it = h.collider.GetComponentInParent<Item>();
                if (it != null && it.Rb != null && !it.Rb.isKinematic && !it.Held)
                {
                    it.Rb.AddForceAtPosition(dir * 2.2f, h.point, ForceMode.Impulse);
                    if (it.Breakable) it.Break(h.point);
                    continue;
                }
                if (walls++ < 2) Shards.Spawn(h.point + h.normal * 0.02f, new Color(0.42f, 0.36f, 0.28f));
            }
            foreach (KeyValuePair<Monster, Vector3> kv in struck)
                kv.Key.HitByBlast((int)kv.Value.x, (int)kv.Value.y, kv.Value.z, cam.forward);
        }

        private void Flash()
        {
            if (_flash == null)
            {
                var go = new GameObject("MuzzleFlash");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = Muzzle + new Vector3(0.05f, 0f, 0f);
                _flash = go.AddComponent<Light>();
                _flash.type = LightType.Point;
                _flash.color = new Color(1f, 0.72f, 0.38f);
                _flash.range = 9f;
                _flash.intensity = 5f;
                _flash.shadows = LightShadows.None;
            }
            _flash.enabled = true;
            _flashUntil = Time.time + 0.06f;
        }

        private void UpdatePump()
        {
            if (_pump == null) return;
            _pump.localPosition = _pumpRest + new Vector3(-0.075f * PumpCurve, 0f, 0f);
        }

        private float PumpCurve => _pumpT >= 0f ? Mathf.Sin(Mathf.Clamp01(_pumpT / PumpLen) * Mathf.PI) : 0f;

        // ---------------------------------------------------------------- shells

        /// <summary>A 12 gauge shell: red hull, brass head, along +x (the head at -x).</summary>
        private static GameObject MakeShell(string name, int layer)
        {
            if (_hullMat == null) _hullMat = Mats.Plain("shell_hull", new Color(0.52f, 0.06f, 0.05f), 0.35f);
            if (_brassMat == null) _brassMat = Mats.Plain("shell_brass", new Color(0.8f, 0.62f, 0.28f), 0.7f, 0.9f);
            var root = new GameObject(name) { layer = layer };
            Part(root.transform, new Vector3(0.007f, 0f, 0f), 0.0185f, 0.052f, _hullMat, layer);
            Part(root.transform, new Vector3(-0.025f, 0f, 0f), 0.0198f, 0.014f, _brassMat, layer);
            return root;
        }

        private static void Part(Transform parent, Vector3 pos, float diameter, float length, Material mat, int layer)
        {
            GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(c.GetComponent<Collider>());
            c.layer = layer;
            c.transform.SetParent(parent, false);
            c.transform.localPosition = pos;
            c.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);   // the cylinder's axis (y) along x
            c.transform.localScale = new Vector3(diameter, length * 0.5f, diameter);
            var mr = c.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>The shell being loaded: up from under the gun to the loading port, then pushed home into the tube.</summary>
        private void UpdateShell()
        {
            bool show = _reloading && _insertT > 0.04f && _insertT < PushAt + 0.05f;
            if (!show)
            {
                if (_shell != null && _shell.gameObject.activeSelf) _shell.gameObject.SetActive(false);
                return;
            }
            if (_shell == null)
            {
                _shell = MakeShell("LoadingShell", Layers.Held).transform;
                _shell.SetParent(transform, false);
            }
            if (!_shell.gameObject.activeSelf) _shell.gameObject.SetActive(true);
            float up = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_insertT - 0.04f) / 0.2f));
            float push = Mathf.Clamp01((_insertT - 0.24f) / (PushAt + 0.05f - 0.24f));
            push *= push;
            _shell.localPosition = Vector3.Lerp(Vector3.Lerp(PortBelow, Port, up), InTube, push);
            _shell.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(35f, 0f, up));   // tipped nose-up as it comes, then flat
        }

        /// <summary>The spent shell flies out of the ejection port on the right and rattles on the floor.</summary>
        private void Eject(Player p)
        {
            GameObject go = MakeShell("SpentShell", Layers.Item);
            go.transform.SetPositionAndRotation(transform.TransformPoint(Ejection), transform.rotation * Quaternion.Euler(0f, Random.Range(-20f, 20f), 0f));
            var col = go.AddComponent<CapsuleCollider>();
            col.direction = 0;
            col.radius = 0.0095f;
            col.height = 0.066f;
            if (p != null && p.CC != null) Physics.IgnoreCollision(col, p.CC);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.02f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Vector3 v = transform.TransformDirection(new Vector3(-0.4f, 1.1f, -2.3f)) * Random.Range(0.8f, 1.1f);
            if (p != null && p.CC != null) v += p.CC.velocity;
            Compat.SetVelocity(rb, v);
            rb.angularVelocity = Random.insideUnitSphere * 18f;
            go.AddComponent<ShellCasing>();
            Object.Destroy(go, 40f);
        }

        /// <summary>
        /// The hand's motion on top of its rest pose (camera space): the kick of a shot, the jerk of the pump, and the
        /// reload - the gun raised and turned over to the left so the loading port shows, a bump as each shell goes home.
        /// </summary>
        public void Pose(out Vector3 dp, out Quaternion dr)
        {
            float k = _kick * _kick, r = Mathf.SmoothStep(0f, 1f, _reloadBlend), pump = PumpCurve;
            float bump = _reloading && _insertT > PushAt - 0.04f ? Mathf.Max(0f, Mathf.Sin(Mathf.Clamp01((_insertT - (PushAt - 0.04f)) / 0.16f) * Mathf.PI)) : 0f;
            dp = new Vector3(-0.06f * r, 0.06f * r + 0.015f * k - 0.012f * pump - 0.006f * bump,
                             0.02f * r - 0.07f * k - 0.03f * pump + 0.008f * bump);
            dr = Quaternion.AngleAxis(-9f * k - 12f * r + 4f * pump + 2f * bump, Vector3.right) *
                 Quaternion.AngleAxis(-55f * r, Vector3.forward) * Quaternion.AngleAxis(-8f * r, Vector3.up);
        }

        /// <summary>The flash goes out on its own, whatever happens to the player right after the shot.</summary>
        private void Update()
        {
            if (_flash != null && _flash.enabled && Time.time >= _flashUntil) _flash.enabled = false;
        }

        /// <summary>Let go of (dropped, put down, taken): no flash left burning, no shell left in the air.</summary>
        private void OnDisable()
        {
            if (_flash != null) _flash.enabled = false;
            if (_shell != null) _shell.gameObject.SetActive(false);
        }
    }

    /// <summary>A spent shotgun shell: a light plastic-and-brass tick when it lands (twice at most).</summary>
    internal class ShellCasing : MonoBehaviour
    {
        private int _hits;

        private void OnCollisionEnter(Collision c)
        {
            if (_hits >= 2 || c.relativeVelocity.magnitude < 0.6f) return;
            _hits++;
            Sfx.Play("key_drop", transform.position, _hits == 1 ? 0.35f : 0.2f, Random.Range(1.3f, 1.5f));
        }
    }

    /// <summary>A box of shotgun shells. Picked up while holding the shotgun, they go into it.</summary>
    internal class ShellBox : MonoBehaviour
    {
        public int Count = 4;
    }

    /// <summary>
    /// The workshop hammer as a weapon: click to swing it (it is no longer thrown). Whatever it lands on reels back:
    /// Jeongmonster staggers (it cannot die), Yangmonster dies, the others lose a quarter of their health per blow
    /// (half on the head) - four blows kill the pig, Chichi or Jw, two on the head; Jwmonster lets go of your ankle.
    /// </summary>
    internal class Hammer : MonoBehaviour
    {
        private const float Windup = 0.12f, StrikeAt = 0.2f, Length = 0.58f, Reach = 1.75f;
        private float _t = -1f;
        private bool _struck;
        private static readonly Collider[] _cols = new Collider[8];

        public bool Swinging => _t >= 0f;

        public void Tick(bool fire, Player p)
        {
            if (_t >= 0f)
            {
                _t += Time.deltaTime;
                if (!_struck && _t >= StrikeAt)
                {
                    _struck = true;
                    Strike(p);
                }
                if (_t >= Length) _t = -1f;
            }
            if (fire && _t < 0f)
            {
                _t = 0f;
                _struck = false;
                Sfx.Play2D("swing", 0.6f, Random.Range(0.95f, 1.08f));
            }
        }

        private void Strike(Player p)
        {
            Transform cam = p.Cam.transform;
            Vector3 o = cam.position, f = cam.forward;
            Monster target = null;
            Vector3 point = Vector3.zero;
            // one right in your face (a cast would start inside it and miss it)
            Vector3 near = o + f * 0.55f;
            int n = Physics.OverlapSphereNonAlloc(near, 0.45f, _cols, 1 << Layers.Monster, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Monster m = _cols[i].GetComponentInParent<Monster>();
                if (m == null || m.Dead) continue;
                Vector3 c = _cols[i].ClosestPoint(near);
                float d = (c - o).sqrMagnitude;
                if (d < best && !Physics.Linecast(o, c, Layers.Solid, QueryTriggerInteraction.Ignore))
                {
                    best = d;
                    target = m;
                    point = c;
                }
            }
            if (target == null &&
                Physics.SphereCast(o, 0.2f, f, out RaycastHit h, Reach, Layers.Solid | (1 << Layers.Monster), QueryTriggerInteraction.Ignore))
            {
                Monster m = h.collider.GetComponentInParent<Monster>();
                if (m != null && !m.Dead)
                {
                    target = m;
                    point = h.point;
                }
                else if (m == null)
                {
                    // the wall, a door, the furniture
                    Sfx.Play("hammer_wall", h.point, 0.85f, Random.Range(0.92f, 1.06f));
                    Noise.Make(h.point, 7f, NoiseKind.Crash);
                    p.Shake(0.12f, 0.08f);
                    return;
                }
            }
            if (target == null) return;
            Sfx.Play("hammer_hit", point, 1f, Random.Range(0.92f, 1.05f));
            Noise.Make(point, 8f, NoiseKind.Crash);
            p.Shake(0.22f, 0.1f);
            // on the head: the blow was aimed at it (the view's line passes close by its head, within reach)
            Vector3 toHead = target.HeadPos - o;
            float along = Vector3.Dot(toHead, f);
            bool head = along > 0.1f && along < Reach + 0.35f && (toHead - f * along).magnitude < 0.24f;
            target.HitByMelee(f, head);
        }

        /// <summary>The swing on top of the hand's rest pose (camera space): back, down through the strike, back up.</summary>
        public void Pose(out Vector3 dp, out Quaternion dr)
        {
            dp = Vector3.zero;
            dr = Quaternion.identity;
            if (_t < 0f) return;
            // pitch (head back -, forward +), yaw towards the middle, a little roll; the hand moves with it
            var back = new Vector3(0.05f, 0.06f, -0.05f);
            var hit = new Vector3(-0.08f, 0.04f, 0.16f);
            const float A0 = -35f, A1 = 40f;
            float a, yaw, k;
            Vector3 p;
            if (_t < Windup)
            {
                k = Mathf.SmoothStep(0f, 1f, _t / Windup);
                a = A0 * k;
                yaw = 0f;
                p = back * k;
            }
            else if (_t < StrikeAt)
            {
                k = (_t - Windup) / (StrikeAt - Windup);
                k *= k;   // accelerating into the blow
                a = Mathf.Lerp(A0, A1, k);
                yaw = -12f * k;
                p = Vector3.Lerp(back, hit, k);
            }
            else
            {
                k = Mathf.SmoothStep(0f, 1f, (_t - StrikeAt) / (Length - StrikeAt));
                a = Mathf.Lerp(A1, 0f, k);
                yaw = Mathf.Lerp(-12f, 0f, k);
                p = Vector3.Lerp(hit, Vector3.zero, k);
            }
            dp = p;
            dr = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(a, Vector3.right) * Quaternion.AngleAxis(-a * 0.2f, Vector3.forward);
        }
    }
}
