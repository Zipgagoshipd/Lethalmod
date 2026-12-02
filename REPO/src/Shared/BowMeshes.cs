using System.Collections.Generic;
using UnityEngine;

namespace JeongmonsterREPO
{
    /// <summary>
    /// 활/화살 메쉬를 코드로 만든다 (단위 = 게임 단위, 플레이어 눈높이 약 2.05).
    ///
    /// 활 (로컬 좌표): 손잡이가 원점, 활대는 위아래(±Y), 화살이 날아가는 쪽이 +Z, 시위는 -Z 쪽(쏘는 사람 쪽).
    ///   서브메쉬 0 = 활대(나무), 1 = 손잡이(가죽)
    /// 화살: +Z 방향으로 놓인 화살 (꼬리 z=-0.45, 촉 끝 z=+0.45)
    ///   서브메쉬 0 = 화살대, 1 = 촉(쇠), 2 = 깃
    /// 시위 한 토막: 반지름 1, 길이 1 인 +Y 방향 원기둥 (위치=시작점, 크기=(굵기, 길이, 굵기), 회전=방향)
    /// </summary>
    internal static class BowMeshes
    {
        public const float HalfLength = 0.62f;   // 활 끝(시위 거는 곳)의 높이
        public const float Depth = 0.16f;        // 손잡이에서 활 끝까지 뒤로 휜 깊이
        public const float Recurve = 0.05f;      // 끝부분이 다시 앞으로 휘는 정도
        public const float ArrowHalf = 0.45f;
        public const float StringRadius = 0.0045f;

        public static Mesh Bow, Arrow, StringSegment;

        /// <summary>시위 위/아래 끝 (활 로컬 좌표)</summary>
        public static Vector3 TopTip => Centerline(1f);
        public static Vector3 BottomTip => Centerline(-1f);
        /// <summary>당기지 않은 시위의 가운데 (화살 꼬리를 거는 곳)</summary>
        public static Vector3 RestNock => new Vector3(0f, 0f, TopTip.z);

        public static void Build()
        {
            if (Bow != null) return;
            Bow = BuildBow();
            Arrow = BuildArrow();
            StringSegment = BuildCylinder(6);
        }

        /// <summary>t = -1(아래 끝) .. 1(위 끝)</summary>
        private static Vector3 Centerline(float t)
        {
            float a = Mathf.Abs(t);
            float z = -Depth * t * t;
            if (a > 0.8f)
            {
                float k = (a - 0.8f) / 0.2f;
                z += Recurve * k * k;
            }
            return new Vector3(0f, t * HalfLength, z);
        }

        private static Mesh BuildBow()
        {
            const int segs = 48, sides = 8;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var wood = new List<int>();
            var grip = new List<int>();
            for (int i = 0; i <= segs; i++)
            {
                float t = -1f + 2f * i / segs;
                float a = Mathf.Abs(t);
                Vector3 c = Centerline(t);
                Vector3 tan = (Centerline(Mathf.Min(1f, t + 0.01f)) - Centerline(Mathf.Max(-1f, t - 0.01f))).normalized;
                Vector3 nrm = new Vector3(0f, -tan.z, tan.y);   // 활이 휘는 면 안에서 접선에 수직
                bool isGrip = a < 0.13f;
                float w = isGrip ? 0.046f : Mathf.Lerp(0.05f, 0.022f, a);   // 좌우 폭
                float th = isGrip ? 0.056f : Mathf.Lerp(0.034f, 0.013f, a); // 두께
                for (int s = 0; s < sides; s++)
                {
                    float ang = s * Mathf.PI * 2f / sides;
                    float cx = Mathf.Cos(ang), sy = Mathf.Sin(ang);
                    v.Add(c + Vector3.right * (w * 0.5f * cx) + nrm * (th * 0.5f * sy));
                    n.Add((Vector3.right * (cx / w) + nrm * (sy / th)).normalized);
                }
                if (i == 0) continue;
                List<int> tri = Mathf.Abs(t - 1f / segs) < 0.13f ? grip : wood;   // 이 토막의 가운데가 손잡이 범위면 가죽
                int r0 = (i - 1) * sides, r1 = i * sides;
                for (int s = 0; s < sides; s++)
                {
                    int s1 = (s + 1) % sides;
                    tri.AddRange(new[] { r0 + s, r1 + s, r1 + s1, r0 + s, r1 + s1, r0 + s1 });
                }
            }
            // 양 끝 막기
            CapRing(v, n, wood, 0, sides, Centerline(-1f), Vector3.down, false);
            CapRing(v, n, wood, segs * sides, sides, Centerline(1f), Vector3.up, true);

            var m = new Mesh { name = "JeongmonsterBow" };
            m.SetVertices(v);
            m.SetNormals(n);
            m.subMeshCount = 2;
            m.SetTriangles(wood, 0);
            m.SetTriangles(grip, 1);
            m.RecalculateBounds();
            return m;
        }

        private static void CapRing(List<Vector3> v, List<Vector3> n, List<int> tri, int ring, int sides, Vector3 center, Vector3 normal, bool flip)
        {
            int c = v.Count;
            v.Add(center);
            n.Add(normal);
            for (int s = 0; s < sides; s++)
            {
                int a = ring + s, b = ring + (s + 1) % sides;
                if (flip) tri.AddRange(new[] { c, b, a });
                else tri.AddRange(new[] { c, a, b });
            }
        }

        private static Mesh BuildArrow()
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var shaft = new List<int>();
            var head = new List<int>();
            var fletch = new List<int>();
            const int sides = 8;
            const float r = 0.0095f;
            float tail = -ArrowHalf, headBase = ArrowHalf - 0.1f, tip = ArrowHalf;

            // 화살대
            for (int ring = 0; ring < 2; ring++)
            {
                float z = ring == 0 ? tail : headBase;
                for (int s = 0; s < sides; s++)
                {
                    float ang = s * Mathf.PI * 2f / sides;
                    var d = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f);
                    v.Add(d * r + Vector3.forward * z);
                    n.Add(d);
                }
            }
            for (int s = 0; s < sides; s++)
            {
                int s1 = (s + 1) % sides;
                shaft.AddRange(new[] { s, s1, sides + s1, s, sides + s1, sides + s });
            }
            CapRing(v, n, shaft, 0, sides, Vector3.forward * tail, Vector3.back, true);

            // 촉 (원뿔)
            const float hr = 0.026f;
            int baseIdx = v.Count;
            for (int s = 0; s < sides; s++)
            {
                float ang = s * Mathf.PI * 2f / sides;
                var d = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f);
                v.Add(d * hr + Vector3.forward * headBase);
                n.Add((d + Vector3.forward * (hr / (tip - headBase))).normalized);
            }
            int tipIdx = v.Count;
            v.Add(Vector3.forward * tip);
            n.Add(Vector3.forward);
            for (int s = 0; s < sides; s++)
                head.AddRange(new[] { baseIdx + s, baseIdx + (s + 1) % sides, tipIdx });
            CapRing(v, n, head, baseIdx, sides, Vector3.forward * headBase, Vector3.back, true);

            // 깃 3장 (양면)
            for (int k = 0; k < 3; k++)
            {
                float ang = Mathf.PI * 0.5f + k * Mathf.PI * 2f / 3f;
                var d = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f);
                var side = new Vector3(-d.y, d.x, 0f);
                Vector3 p0 = d * r + Vector3.forward * (tail + 0.02f);
                Vector3 p1 = d * 0.042f + Vector3.forward * (tail + 0.035f);
                Vector3 p2 = d * 0.04f + Vector3.forward * (tail + 0.12f);
                Vector3 p3 = d * r + Vector3.forward * (tail + 0.19f);
                foreach (float sign in new[] { 1f, -1f })
                {
                    int b = v.Count;
                    v.AddRange(new[] { p0, p1, p2, p3 });
                    for (int j = 0; j < 4; j++) n.Add(side * sign);
                    if (sign > 0f) fletch.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
                    else fletch.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 });
                }
            }

            var m = new Mesh { name = "JeongmonsterArrow" };
            m.SetVertices(v);
            m.SetNormals(n);
            m.subMeshCount = 3;
            m.SetTriangles(shaft, 0);
            m.SetTriangles(head, 1);
            m.SetTriangles(fletch, 2);
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildCylinder(int sides)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            for (int ring = 0; ring < 2; ring++)
            {
                for (int s = 0; s < sides; s++)
                {
                    float ang = s * Mathf.PI * 2f / sides;
                    var d = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    v.Add(d + Vector3.up * ring);
                    n.Add(d);
                }
            }
            for (int s = 0; s < sides; s++)
            {
                int s1 = (s + 1) % sides;
                t.AddRange(new[] { s, sides + s1, s1, s, sides + s, sides + s1 });
            }
            var m = new Mesh { name = "JeongmonsterBowString" };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>시위 한 토막(StringSegment 메쉬를 쓴 Transform)을 a 에서 b 까지 걸친다 (월드 좌표)</summary>
        public static void PlaceSegment(Transform seg, Vector3 a, Vector3 b, float radius = StringRadius)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-4f)
            {
                seg.localScale = Vector3.zero;
                return;
            }
            seg.position = a;
            seg.rotation = Quaternion.FromToRotation(Vector3.up, d / len);
            Vector3 parentScale = seg.parent != null ? seg.parent.lossyScale : Vector3.one;
            float ps = Mathf.Max(1e-4f, parentScale.x);
            seg.localScale = new Vector3(radius / ps, len / ps, radius / ps);
        }
    }
}
