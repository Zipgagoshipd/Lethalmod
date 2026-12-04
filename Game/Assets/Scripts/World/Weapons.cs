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
        public int Loaded = 2, Reserve;

        private const int Pellets = 9;
        private const float Spread = 3.6f, Range = 32f, PumpLen = 0.34f, InsertTime = 0.55f;
        private static readonly Vector3 Muzzle = new Vector3(0.535f, 0.034f, 0f);

        private Transform _pump;
        private Vector3 _pumpRest;
        private Light _flash;
        private float _nextShot, _lastShot = -99f, _pumpAt = -1f, _pumpT = -1f, _reloadT, _kick, _reloadBlend, _flashUntil;
        private bool _reloading, _needsRack;
        private static readonly RaycastHit[] _hits = new RaycastHit[1];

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
            _reloadBlend = Mathf.MoveTowards(_reloadBlend, _reloading ? 1f : 0f, dt * 5f);
            if (_flash != null && _flash.enabled && now >= _flashUntil) _flash.enabled = false;
            // the pump after a shot
            if (_pumpAt >= 0f && now >= _pumpAt)
            {
                _pumpAt = -1f;
                _pumpT = 0f;
                Sfx.Play2D("shotgun_pump", 0.8f, Random.Range(0.96f, 1.04f));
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
                    _reloadT += dt;
                    if (_reloadT >= InsertTime)
                    {
                        _reloadT = 0f;
                        Loaded++;
                        Reserve--;
                        Sfx.Play2D("shell_insert", 0.75f, Random.Range(0.95f, 1.05f));
                        if (Loaded >= Capacity || Reserve <= 0) StopReload();
                    }
                    return;
                }
            }
            if (fire && now >= _nextShot)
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
            _reloadT = 0.15f;
            _needsRack |= Loaded == 0;
        }

        private void StopReload()
        {
            _reloading = false;
            if (_needsRack && Loaded > 0)
            {
                _needsRack = false;
                _pumpAt = Time.time + 0.05f;
                _nextShot = Time.time + 0.45f;
            }
        }

        private void Shoot(Player p)
        {
            float now = Time.time;
            Loaded--;
            _lastShot = now;
            _nextShot = now + 0.85f;
            _kick = 1f;
            if (Loaded > 0) _pumpAt = now + 0.3f;   // the next shell into the chamber
            else _needsRack = true;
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
                float off = Spread * Mathf.Sqrt(Random.value);
                Vector3 dir = Quaternion.AngleAxis(Random.Range(0f, 360f), cam.forward) * (Quaternion.AngleAxis(off, cam.up) * cam.forward);
                if (Physics.RaycastNonAlloc(cam.position, dir, _hits, Range, mask, QueryTriggerInteraction.Ignore) == 0) continue;
                RaycastHit h = _hits[0];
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
            float s = _pumpT >= 0f ? Mathf.Sin(Mathf.Clamp01(_pumpT / PumpLen) * Mathf.PI) : 0f;
            _pump.localPosition = _pumpRest + new Vector3(-0.075f * s, 0f, 0f);
        }

        /// <summary>The hand's motion on top of its rest pose (camera space): the kick of a shot, the tilt of reloading.</summary>
        public void Pose(out Vector3 dp, out Quaternion dr)
        {
            float k = _kick * _kick, r = Mathf.SmoothStep(0f, 1f, _reloadBlend);
            float pump = _pumpT >= 0f ? Mathf.Sin(Mathf.Clamp01(_pumpT / PumpLen) * Mathf.PI) : 0f;
            dp = new Vector3(-0.04f * r, 0.015f * k - 0.05f * r - 0.01f * pump, -0.07f * k + 0.02f * r - 0.02f * pump);
            dr = Quaternion.AngleAxis(-9f * k + 10f * r + 3f * pump, Vector3.right) * Quaternion.AngleAxis(25f * r, Vector3.forward);
        }

        /// <summary>The flash goes out on its own, whatever happens to the player right after the shot.</summary>
        private void Update()
        {
            if (_flash != null && _flash.enabled && Time.time >= _flashUntil) _flash.enabled = false;
        }

        /// <summary>Let go of (dropped, put down, taken): no flash left burning.</summary>
        private void OnDisable()
        {
            if (_flash != null) _flash.enabled = false;
        }
    }

    /// <summary>A box of shotgun shells. Picked up while holding the shotgun, they go into it.</summary>
    internal class ShellBox : MonoBehaviour
    {
        public int Count = 4;
    }

    /// <summary>
    /// The workshop hammer as a weapon: click to swing it (it is no longer thrown). A hit staggers whatever it lands
    /// on, by the same rules as a thrown hammer: Jeongmonster reels, Yangmonster dies, the others are hurt
    /// (35, more on the head); Jwmonster lets go of your ankle.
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
            target.HitByItem(GetComponent<Item>(), f * 9f, point);
        }

        /// <summary>The swing on top of the hand's rest pose (camera space): back, down through the strike, back up.</summary>
        public void Pose(out Vector3 dp, out Quaternion dr)
        {
            dp = Vector3.zero;
            dr = Quaternion.identity;
            if (_t < 0f) return;
            var back = new Vector3(0.04f, 0.07f, -0.06f);
            var hit = new Vector3(-0.07f, -0.06f, 0.16f);
            float a;
            Vector3 p;
            if (_t < Windup)
            {
                float k = Mathf.SmoothStep(0f, 1f, _t / Windup);
                a = -42f * k;
                p = back * k;
            }
            else if (_t < StrikeAt)
            {
                float k = (_t - Windup) / (StrikeAt - Windup);
                k *= k;   // accelerating into the blow
                a = Mathf.Lerp(-42f, 68f, k);
                p = Vector3.Lerp(back, hit, k);
            }
            else
            {
                float k = Mathf.SmoothStep(0f, 1f, (_t - StrikeAt) / (Length - StrikeAt));
                a = Mathf.Lerp(68f, 0f, k);
                p = Vector3.Lerp(hit, Vector3.zero, k);
            }
            dp = p;
            dr = Quaternion.AngleAxis(a, Vector3.right) * Quaternion.AngleAxis(-a * 0.15f, Vector3.forward);
        }
    }
}
