using UnityEngine;

namespace JeongmonsterREPO
{
    /// <summary>활/화살 모양 오브젝트 (리썰 판 BowMeshes 메쉬를 R.E.P.O. 크기로 줄여서 씀)</summary>
    internal static class BowVisuals
    {
        /// <summary>리썰 판 메쉬(게임 단위) -> m. 리썰 플레이어 키 약 2.24 단위 = 사람 1.8 m</summary>
        public const float UnitScale = 0.8f;

        public static GameObject CreateBow(Transform parent, bool drawable)
        {
            int layer = parent != null ? parent.gameObject.layer : 0;
            var model = new GameObject("Model") { layer = layer };
            model.transform.SetParent(parent, false);
            model.AddComponent<MeshFilter>().sharedMesh = BowMeshes.Bow;
            model.AddComponent<MeshRenderer>();
            if (drawable)
            {
                NewSegment(model.transform, "StringTop", layer);
                NewSegment(model.transform, "StringBottom", layer);
            }
            else
            {
                Transform s = NewSegment(model.transform, "String", layer);
                PlaceSegmentLocal(s, BowMeshes.BottomTip, BowMeshes.TopTip);
            }
            return model;
        }

        public static GameObject CreateArrow(Transform parent)
        {
            int layer = parent != null ? parent.gameObject.layer : 0;
            var model = new GameObject("Model") { layer = layer };
            model.transform.SetParent(parent, false);
            model.AddComponent<MeshFilter>().sharedMesh = BowMeshes.Arrow;
            model.AddComponent<MeshRenderer>();
            return model;
        }

        public static void PlaceSegmentLocal(Transform seg, Vector3 a, Vector3 b, float radius = BowMeshes.StringRadius)
        {
            if (seg == null) return;
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f)
            {
                seg.localScale = Vector3.zero;
                return;
            }
            seg.localPosition = a;
            seg.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
            seg.localScale = new Vector3(radius, len, radius);
        }

        private static Transform NewSegment(Transform parent, string name, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = BowMeshes.StringSegment;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        private static Material _wood, _leather, _string, _shaft, _steel, _feather;

        private static Material M(ref Material m, string name, Color c, float smooth, float metal = 0f) =>
            m != null ? m : (m = MonsterAssets.NewMaterial(name, null, c, smooth, metal));

        /// <summary>활/화살 모양의 MeshRenderer 에 머티리얼 (메쉬 종류로 구분)</summary>
        public static void ApplyMaterials(GameObject root)
        {
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter f = r.GetComponent<MeshFilter>();
                if (f == null) continue;
                if (f.sharedMesh == BowMeshes.Bow)
                    r.sharedMaterials = new[] { M(ref _wood, "BowWood", new Color(0.30f, 0.17f, 0.08f), 0.38f), M(ref _leather, "BowGrip", new Color(0.06f, 0.05f, 0.05f), 0.22f) };
                else if (f.sharedMesh == BowMeshes.Arrow)
                    r.sharedMaterials = new[]
                    {
                        M(ref _shaft, "ArrowShaft", new Color(0.62f, 0.47f, 0.28f), 0.3f),
                        M(ref _steel, "ArrowHead", new Color(0.55f, 0.57f, 0.6f), 0.65f, 0.9f),
                        M(ref _feather, "ArrowFletch", new Color(0.72f, 0.07f, 0.05f), 0.15f),
                    };
                else if (f.sharedMesh == BowMeshes.StringSegment)
                    r.sharedMaterial = M(ref _string, "BowString", new Color(0.86f, 0.83f, 0.74f), 0.1f);
            }
        }
    }
}
