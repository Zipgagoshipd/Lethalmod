using UnityEngine;

namespace JeongHouse
{
    /// <summary>
    /// Anything the player can pick up. Only one item can be held at a time.
    /// Key items (brass key, padlock key, hammer, bow) are never lost for good: monsters that take them give them back.
    /// </summary>
    internal class Item : MonoBehaviour
    {
        public string Kind = "book";
        public Rigidbody Rb;
        public bool Hanging, Held, InStomach, Broken;
        public Vector3 HomePos;
        public Quaternion HomeRot;
        public Transform HomeParent;
        private float _lastImpact, _thrownAt = -99f;
        private bool _thrown;

        public bool IsKey => Kind == "brasskey" || Kind == "padkey" || Kind == "hammer" || Kind == "bow" || Kind == "shotgun";
        public bool Breakable => Kind == "vase" || Kind == "bottle" || Kind == "plate";
        public bool Loose => !Held && !Hanging && !InStomach && !Broken && gameObject.activeInHierarchy;
        public bool Food => Kind == "meat";

        public float ThrowDamage
        {
            get
            {
                switch (Kind)
                {
                    case "hammer": return 35f;
                    case "vase": return 18f;
                    case "book": return 12f;
                    case "bottle": return 14f;
                    case "plate": return 10f;
                    default: return 6f;
                }
            }
        }

        public void Setup(string kind, bool hanging)
        {
            Kind = kind;
            Hanging = hanging;
            Level.SetLayer(transform, Layers.Item);
            if (GetComponentInChildren<Collider>() == null)
            {
                var bc = gameObject.AddComponent<BoxCollider>();
                bc.size = Vector3.one * 0.15f;
            }
            Rb = gameObject.AddComponent<Rigidbody>();
            Rb.mass = Mass(kind);
            Compat.SetDamping(Rb, 0.05f, 0.2f);
            Rb.interpolation = RigidbodyInterpolation.Interpolate;
            Rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Rb.isKinematic = hanging;
            Rb.sleepThreshold = 0.05f;
            HomePos = transform.position;
            HomeRot = transform.rotation;
            HomeParent = transform.parent;
            foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        private static float Mass(string kind)
        {
            switch (kind)
            {
                case "hammer": return 1.2f;
                case "shotgun": return 3.2f;
                case "shells": return 0.35f;
                case "vase": return 1.0f;
                case "book": return 0.6f;
                case "bottle": return 0.6f;
                case "plate": return 0.5f;
                case "meat": return 0.8f;
                case "bow": return 0.8f;
                case "teddy": return 0.3f;
                default: return 0.15f;
            }
        }

        /// <summary>Let go of a hanging / stuck item so physics takes over.</summary>
        public void Release(Vector3 velocity)
        {
            Hanging = false;
            transform.SetParent(Game.I.Level.Root, true);
            Rb.isKinematic = false;
            Compat.SetVelocity(Rb, velocity);
            _thrownAt = Time.time;
        }

        public void PickUp(Transform hand)
        {
            Held = true;
            Hanging = false;
            InStomach = false;
            Rb.isKinematic = true;
            Rb.interpolation = RigidbodyInterpolation.None;
            foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;
            Level.SetLayer(transform, Layers.Held);
            transform.SetParent(hand, false);
            gameObject.SetActive(true);
            foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public void Drop(Vector3 pos, Quaternion rot, Vector3 velocity, bool thrown)
        {
            Held = false;
            transform.SetParent(Game.I.Level.Root, true);
            transform.SetPositionAndRotation(pos, rot);
            Level.SetLayer(transform, Layers.Item);
            foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = true;
            foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            gameObject.SetActive(true);
            Rb.isKinematic = false;
            Rb.interpolation = RigidbodyInterpolation.Interpolate;
            Compat.SetVelocity(Rb, velocity);
            Rb.angularVelocity = thrown ? Random.insideUnitSphere * 6f : Vector3.zero;
            _thrown = thrown;
            _thrownAt = Time.time;
        }

        /// <summary>Hidden inside a monster (eaten) until it is given back.</summary>
        public void Swallow()
        {
            Held = false;
            InStomach = true;
            Rb.isKinematic = true;
            transform.SetParent(Game.I.Level.Root, true);
            gameObject.SetActive(false);
        }

        public void SpitOut(Vector3 pos, Vector3 velocity)
        {
            InStomach = false;
            Drop(pos, Random.rotation, velocity, false);
        }

        public void ResetHome()
        {
            Held = InStomach = false;
            gameObject.SetActive(true);
            transform.SetParent(HomeParent, true);
            transform.SetPositionAndRotation(HomePos, HomeRot);
            Rb.isKinematic = Hanging;
            Level.SetLayer(transform, Layers.Item);
            foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = true;
        }

        private void OnCollisionEnter(Collision c)
        {
            float v = c.relativeVelocity.magnitude;
            if (v < 0.6f || Time.time - _lastImpact < 0.08f) return;
            _lastImpact = Time.time;
            bool fresh = Time.time - _thrownAt < 3f;
            Vector3 p = c.contacts.Length > 0 ? c.contacts[0].point : transform.position;

            // hit a monster?
            Monster m = c.collider.GetComponentInParent<Monster>();
            if (m != null && fresh && v > 3f)
            {
                m.HitByItem(this, c.relativeVelocity, p);
                _thrownAt = -99f;
            }

            if (Breakable && v > 4.2f && fresh)
            {
                Break(p);
                return;
            }
            string clip = Kind == "brasskey" || Kind == "padkey" ? "key_drop" :
                Kind == "hammer" || Kind == "shotgun" ? "metal_drop" :
                Kind == "shells" ? "soft_drop" :
                Kind == "meat" ? "splat" :
                Kind == "teddy" ? "soft_drop" :
                Breakable ? "ceramic_knock" : "wood_drop";
            float vol = Mathf.Clamp01(v / 6f);
            Sfx.Play(clip, p, 0.3f + vol * 0.7f, Random.Range(0.92f, 1.08f));
            if (Kind == "teddy" && v > 2f) Sfx.Play("squeak", p, 0.8f);
            float radius = Mathf.Lerp(3f, Kind == "hammer" ? 14f : 10f, vol);
            Noise.Make(p, radius, Food ? NoiseKind.Food : NoiseKind.Drop);
        }

        public void Break(Vector3 p)
        {
            Broken = true;
            Sfx.Play(Kind == "plate" || Kind == "vase" ? "ceramic_break" : "glass_break", p, 1f, Random.Range(0.9f, 1.08f));
            Noise.Make(p, 18f, NoiseKind.Crash);
            Shards.Spawn(p, Kind == "bottle" ? new Color(0.1f, 0.25f, 0.12f) : new Color(0.85f, 0.85f, 0.82f));
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!Held && !InStomach && transform.position.y < -12f && IsKey) ResetHome();
        }
    }

    /// <summary>Small physics shards when something breaks.</summary>
    internal static class Shards
    {
        private static Mesh _mesh;
        private static Material _mat;

        public static void Spawn(Vector3 p, Color c)
        {
            if (_mesh == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(tmp);
            }
            if (_mat == null) _mat = Mats.Plain("shard", Color.white, 0.85f);
            for (int i = 0; i < 9; i++)
            {
                var go = new GameObject("shard");
                go.layer = Layers.Item;
                go.transform.position = p + Random.insideUnitSphere * 0.05f;
                go.transform.rotation = Random.rotation;
                go.transform.localScale = new Vector3(Random.Range(0.02f, 0.06f), 0.006f, Random.Range(0.02f, 0.05f));
                go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _mat;
                var mpb = new MaterialPropertyBlock();
                mpb.SetColor("_Color", c);
                mr.SetPropertyBlock(mpb);
                go.AddComponent<BoxCollider>();
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 0.02f;
                Compat.SetVelocity(rb, Random.insideUnitSphere * 2f + Vector3.up * 1.5f);
                Object.Destroy(go, 25f);
            }
        }
    }
}
