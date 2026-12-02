using UnityEngine;

namespace JeongmonsterREPO
{
    /// <summary>
    /// 두 뼈 IK (팔: 위팔-아래팔-손, 다리: 허벅지-정강이-발). 끝이 목표 위치에 닿도록 두 뼈의 로컬 회전을 계산한다.
    /// 이 모델은 모든 뼈의 기본(바인드) 회전이 0 이라서, 뼈 로컬 좌표에서 "자식 쪽 방향"이 곧 그 뼈의 방향이다.
    /// 기본 자세에서 팔은 아래로 늘어져 있고 팔꿈치는 뒤(-Z)를 향한다.
    /// </summary>
    internal static class RigIK
    {
        private static readonly Vector3 RestElbow = Vector3.back;

        /// <summary>다리 IK 용: 기본 자세에서 무릎은 앞(+Z)을 향한다</summary>
        public static readonly Vector3 RestKnee = Vector3.forward;

        /// <param name="pole">팔꿈치가 향할 쪽의 월드 위치</param>
        public static void Solve(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole,
                                 out Quaternion upperLocal, out Quaternion lowerLocal) =>
            Solve(upper, lower, end, target, pole, RestElbow, out upperLocal, out lowerLocal);

        /// <param name="restBend">기본 자세에서 관절(팔꿈치/무릎)이 향하는 쪽 (뼈 로컬). 팔 = 뒤, 다리 = 앞(RestKnee)</param>
        public static void Solve(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole, Vector3 restBend,
                                 out Quaternion upperLocal, out Quaternion lowerLocal)
        {
            Vector3 s = upper.position;
            float la = Vector3.Distance(s, lower.position);
            float lb = Vector3.Distance(lower.position, end.position);
            Vector3 toT = target - s;
            float d = Mathf.Clamp(toT.magnitude, Mathf.Abs(la - lb) + 1e-3f, (la + lb) * 0.999f);
            Vector3 dir = toT.sqrMagnitude > 1e-8f ? toT.normalized : upper.forward;
            Vector3 bend = Vector3.ProjectOnPlane(pole - s, dir);
            if (bend.sqrMagnitude < 1e-8f) bend = Vector3.ProjectOnPlane(-upper.forward, dir);
            bend.Normalize();

            float cosA = Mathf.Clamp((la * la + d * d - lb * lb) / (2f * la * d), -1f, 1f);
            float sinA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));
            Vector3 elbow = s + la * (dir * cosA + bend * sinA);
            Vector3 hand = s + dir * d;

            Vector3 a0 = lower.localPosition.normalized; // 위팔 방향 (위팔 로컬)
            Vector3 b0 = end.localPosition.normalized;   // 아래팔 방향 (아래팔 로컬)
            Quaternion upperWorld = Frame(elbow - s, bend) * Quaternion.Inverse(Frame(a0, restBend));
            Quaternion lowerWorld = Frame(hand - elbow, bend) * Quaternion.Inverse(Frame(b0, restBend));
            upperLocal = Quaternion.Inverse(upper.parent.rotation) * upperWorld;
            lowerLocal = Quaternion.Inverse(upperWorld) * lowerWorld;
        }

        private static Quaternion Frame(Vector3 fwd, Vector3 up)
        {
            if (fwd.sqrMagnitude < 1e-10f) fwd = Vector3.forward;
            Vector3 u = Vector3.ProjectOnPlane(up, fwd);
            if (u.sqrMagnitude < 1e-10f) u = Vector3.ProjectOnPlane(Vector3.up, fwd);
            if (u.sqrMagnitude < 1e-10f) u = Vector3.ProjectOnPlane(Vector3.right, fwd);
            return Quaternion.LookRotation(fwd, u);
        }
    }
}
