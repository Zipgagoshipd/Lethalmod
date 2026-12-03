using System.Collections.Generic;
using UnityEngine;

namespace JeongHouse
{
    /// <summary>
    /// Arrows in flight (shot by Yangmonster or by the player). Same rules for everyone:
    /// a head hit kills (player: faints at once), a body hit takes half of the maximum health.
    /// Arrows that hit a wall stay stuck and can be picked up again.
    /// </summary>
    internal static class Arrows
    {
        private class Flight
        {
            public Transform T;
            public Vector3 Pos, Vel;
            public float Life;
            public Component Shooter;
        }

        private static readonly List<Flight> _flying = new List<Flight>();
        private const float Gravity = 5f;

        public static void Fire(Vector3 origin, Vector3 dir, float speed, Component shooter)
        {
            var go = new GameObject("Arrow");
            go.transform.position = origin;
            go.transform.rotation = Quaternion.LookRotation(dir);
            go.transform.localScale = Vector3.one * BowVisuals.UnitScale;
            BowVisuals.CreateArrow(go.transform);
            BowVisuals.ApplyMaterials(go);
            _flying.Add(new Flight { T = go.transform, Pos = origin, Vel = dir.normalized * speed, Shooter = shooter });
            Sfx.Play("bow_twang", origin, 0.9f);
        }

        public static void Clear()
        {
            foreach (Flight f in _flying)
                if (f.T != null) Object.Destroy(f.T.gameObject);
            _flying.Clear();
        }

        public static void Tick(float dt)
        {
            for (int i = _flying.Count - 1; i >= 0; i--)
            {
                Flight f = _flying[i];
                if (f.T == null)
                {
                    _flying.RemoveAt(i);
                    continue;
                }
                f.Life += dt;
                Vector3 next = f.Pos + f.Vel * dt;
                f.Vel += Vector3.down * Gravity * dt;
                Vector3 d = next - f.Pos;
                RaycastHit[] hits = Physics.RaycastAll(f.Pos, d.normalized, d.magnitude + 0.05f, Layers.Shot, QueryTriggerInteraction.Ignore);
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                bool done = false;
                foreach (RaycastHit h in hits)
                {
                    if (f.Shooter != null && h.collider.transform.IsChildOf(f.Shooter.transform)) continue;
                    if (h.collider.gameObject.layer == Layers.Held) continue;
                    done = Impact(f, h);
                    if (done) break;
                }
                if (done || f.Life > 6f)
                {
                    if (!done && f.T != null) Object.Destroy(f.T.gameObject);
                    _flying.RemoveAt(i);
                    continue;
                }
                f.Pos = next;
                f.T.position = next;
                f.T.rotation = Quaternion.LookRotation(f.Vel);
            }
        }

        private static bool Impact(Flight f, RaycastHit h)
        {
            Vector3 dir = f.Vel.normalized;
            Player p = h.collider.GetComponentInParent<Player>();
            if (p != null)
            {
                if (p.Hidden) return false;
                bool head = h.point.y > p.transform.position.y + p.CC.height - 0.32f;
                Sfx.Play("arrow_flesh", h.point, 1f);
                // "from" a little way back along the flight, so the hit pushes the right way
                p.Hurt(head ? 999f : 50f, f.Pos - dir * 2f, "arrow", f.Shooter as Monster);
                Object.Destroy(f.T.gameObject);
                return true;
            }
            Monster m = h.collider.GetComponentInParent<Monster>();
            if (m != null)
            {
                if (m.Dead) return false;
                m.HitByArrow(h.point, dir);
                Sfx.Play("arrow_flesh", h.point, 1f);
                Stick(f, h, m.transform, false);
                return true;
            }
            Chandelier ch = h.collider.GetComponentInParent<Chandelier>();
            if (ch != null)
            {
                ch.Hit(dir, 1.2f);
                Object.Destroy(f.T.gameObject);
                return true;
            }
            Item it = h.collider.GetComponentInParent<Item>();
            if (it != null && it.Rb != null && !it.Rb.isKinematic)
            {
                it.Rb.AddForceAtPosition(dir * 3f, h.point, ForceMode.Impulse);
                if (it.Breakable) it.Break(h.point);
                Object.Destroy(f.T.gameObject);
                return true;
            }
            Sfx.Play("arrow_hit", h.point, 1f, Random.Range(0.9f, 1.1f));
            Noise.Make(h.point, 7f, NoiseKind.Drop, f.Shooter is Monster);
            Stick(f, h, h.collider.transform, true);
            return true;
        }

        /// <summary>The arrow stays where it hit; in walls and furniture it becomes an item the player can take.</summary>
        private static void Stick(Flight f, RaycastHit h, Transform into, bool pickable)
        {
            Transform t = f.T;
            t.position = h.point - f.Vel.normalized * 0.12f;
            t.rotation = Quaternion.LookRotation(f.Vel);
            if (!pickable)
            {
                t.SetParent(into, true);
                Object.Destroy(t.gameObject, 20f);
                return;
            }
            Level.SetLayer(t, Layers.Item);
            var bc = t.gameObject.AddComponent<BoxCollider>();
            bc.size = new Vector3(0.05f, 0.05f, 0.8f) / BowVisuals.UnitScale;
            var it = t.gameObject.AddComponent<Item>();
            it.Setup("arrow", true);
            Game.I.Level.Items.Add(it);
        }
    }

    /// <summary>The bow a dead Yangmonster drops. Hold the left button to draw, let go to shoot.</summary>
    internal class Bow : MonoBehaviour
    {
        public int ArrowCount = 3;
        public float Draw;
        private Transform _model, _top, _bottom, _nock;
        private bool _wasHolding;

        public static Item Create(Vector3 pos, int arrows)
        {
            var go = new GameObject("Bow");
            go.transform.position = pos;
            var bow = go.AddComponent<Bow>();
            bow.ArrowCount = arrows;
            GameObject model = BowVisuals.CreateBow(go.transform, true);
            model.transform.localScale = Vector3.one * BowVisuals.UnitScale;
            bow._model = model.transform;
            bow._top = model.transform.Find("StringTop");
            bow._bottom = model.transform.Find("StringBottom");
            GameObject nock = BowVisuals.CreateArrow(model.transform);
            bow._nock = nock.transform;
            BowVisuals.ApplyMaterials(go);
            var bc = go.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, 0f, 0.05f);
            bc.size = new Vector3(0.08f, 1.0f, 0.2f);
            var it = go.AddComponent<Item>();
            it.Setup("bow", false);
            bow.UpdateVisual();
            return it;
        }

        public void AddArrow()
        {
            ArrowCount++;
            UpdateVisual();
        }

        public void Tick(bool holding, Player p)
        {
            float dt = Time.deltaTime;
            if (holding && ArrowCount > 0)
            {
                if (!_wasHolding) Sfx.Play2D("bow_draw", 0.7f);
                Draw = Mathf.MoveTowards(Draw, 1f, dt / 0.8f);
            }
            else if (_wasHolding && Draw > 0.3f && ArrowCount > 0)
            {
                Transform cam = p.Cam.transform;
                Vector3 dir = Quaternion.AngleAxis(Random.Range(-1f, 1f) * (1f - Draw) * 2.5f, cam.up) * cam.forward;
                Arrows.Fire(cam.position + cam.forward * 0.5f, dir, Mathf.Lerp(16f, 44f, Draw), p);
                Noise.Make(cam.position, 5f, NoiseKind.Drop);
                ArrowCount--;
                Draw = 0f;
            }
            else
            {
                if (_wasHolding && ArrowCount == 0) Sfx.Play2D("arrow_nock", 0.4f, 0.7f);
                Draw = Mathf.MoveTowards(Draw, 0f, dt * 4f);
            }
            _wasHolding = holding;
            UpdateVisual();
        }

        private void UpdateVisual()
        {
            if (_model == null) return;
            Vector3 nock = BowMeshes.RestNock + new Vector3(0f, 0f, -0.32f * Draw);
            BowVisuals.PlaceSegmentLocal(_top, nock, BowMeshes.TopTip);
            BowVisuals.PlaceSegmentLocal(_bottom, nock, BowMeshes.BottomTip);
            if (_nock != null)
            {
                _nock.gameObject.SetActive(ArrowCount > 0);
                _nock.localPosition = nock + new Vector3(0f, 0f, BowMeshes.ArrowHalf);
                _nock.localRotation = Quaternion.identity;
            }
        }
    }
}
