using UnityEngine;

namespace JeongHouse
{
    /// <summary>Small props built from primitives and hung on a monster's bones (sizes in metres).</summary>
    internal static class Props
    {
        public static Transform Part(Transform parent, PrimitiveType type, Vector3 localPosM, Vector3 euler, Vector3 sizeM, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.layer = parent.gameObject.layer;
            float s = Mathf.Max(1e-4f, parent.lossyScale.x);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosM / s;
            go.transform.localRotation = Quaternion.Euler(euler);
            Vector3 k = type == PrimitiveType.Cylinder || type == PrimitiveType.Capsule ? new Vector3(sizeM.x, sizeM.y * 0.5f, sizeM.z) : sizeM;
            go.transform.localScale = k / s;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return go.transform;
        }

        private static Material _leather, _strap, _shaft, _fletch, _bone, _meat;

        /// <summary>A leather quiver on the back with a handful of arrows sticking out over the right shoulder.</summary>
        public static Transform Quiver(Transform chest)
        {
            if (_leather == null)
            {
                _leather = Mats.Plain("quiver_leather", new Color(0.22f, 0.12f, 0.06f), 0.35f);
                _strap = Mats.Plain("quiver_strap", new Color(0.08f, 0.06f, 0.05f), 0.25f);
                _shaft = Mats.Plain("quiver_shaft", new Color(0.62f, 0.47f, 0.28f), 0.3f);
                _fletch = Mats.Plain("quiver_fletch", new Color(0.72f, 0.07f, 0.05f), 0.15f);
            }
            var holder = new GameObject("Quiver").transform;
            holder.SetParent(chest, false);
            float s = Mathf.Max(1e-4f, chest.lossyScale.x);
            holder.localPosition = new Vector3(0.05f, 0.03f, -0.13f) / s;   // just off the back (measured on the model)
            holder.localRotation = Quaternion.Euler(-12f, 0f, -22f);
            holder.localScale = Vector3.one / s;
            holder.gameObject.layer = chest.gameObject.layer;
            Part(holder, PrimitiveType.Cylinder, Vector3.zero, Vector3.zero, new Vector3(0.085f, 0.56f, 0.085f), _leather);
            Part(holder, PrimitiveType.Cylinder, new Vector3(0f, 0.27f, 0f), Vector3.zero, new Vector3(0.095f, 0.03f, 0.095f), _strap);
            Part(holder, PrimitiveType.Cylinder, new Vector3(0f, -0.27f, 0f), Vector3.zero, new Vector3(0.09f, 0.03f, 0.09f), _strap);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f * Mathf.Deg2Rad;
                var p = new Vector3(Mathf.Cos(a) * 0.022f, 0.32f + (i % 3) * 0.015f, Mathf.Sin(a) * 0.022f);
                Part(holder, PrimitiveType.Cylinder, p, new Vector3(Mathf.Sin(a) * 4f, 0f, Mathf.Cos(a) * 4f), new Vector3(0.008f, 0.2f, 0.008f), _shaft);
                for (int k = 0; k < 3; k++)
                    Part(holder, PrimitiveType.Cube, p + new Vector3(0f, 0.07f, 0f), new Vector3(0f, k * 120f, 0f), new Vector3(0.002f, 0.07f, 0.03f), _fletch);
            }
            return holder;
        }

        /// <summary>A gnawed bone with a bit of meat still on it (Pigmonster is always eating).</summary>
        public static Transform GnawedBone(Transform hand)
        {
            if (_bone == null)
            {
                _bone = Mats.Plain("bone", new Color(0.82f, 0.76f, 0.62f), 0.35f);
                _meat = Mats.Plain("meat_scrap", new Color(0.45f, 0.08f, 0.07f), 0.55f);
            }
            var holder = new GameObject("GnawedBone").transform;
            holder.SetParent(hand, false);
            float s = Mathf.Max(1e-4f, hand.lossyScale.x);
            holder.localPosition = Vector3.zero;
            holder.localRotation = Quaternion.Euler(0f, 0f, 90f);
            holder.localScale = Vector3.one / s;
            holder.gameObject.layer = hand.gameObject.layer;
            Part(holder, PrimitiveType.Cylinder, Vector3.zero, Vector3.zero, new Vector3(0.03f, 0.24f, 0.03f), _bone);
            foreach (float y in new[] { -0.12f, 0.12f })
            {
                Part(holder, PrimitiveType.Sphere, new Vector3(0.012f, y, 0f), Vector3.zero, new Vector3(0.045f, 0.04f, 0.04f), _bone);
                Part(holder, PrimitiveType.Sphere, new Vector3(-0.012f, y, 0f), Vector3.zero, new Vector3(0.045f, 0.04f, 0.04f), _bone);
            }
            Part(holder, PrimitiveType.Sphere, new Vector3(0.0f, 0.04f, 0.0f), new Vector3(0f, 0f, 10f), new Vector3(0.06f, 0.09f, 0.05f), _meat);
            return holder;
        }
    }
}
