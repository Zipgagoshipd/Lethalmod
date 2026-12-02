using System.Collections.Generic;
using UnityEngine;

namespace JeongmonsterREPO
{
    /// <summary>귀중품(돈 되는 물건) 도우미: 누가 들고 있는지, 바닥에 놓인 것, 괴물 손에 붙잡아 두기</summary>
    internal static class Valuables
    {
        public static bool IsValuable(PhysGrabObject o) =>
            o != null && o.isActiveAndEnabled && !o.dead && (o.isValuable || o.GetComponent<ValuableObject>() != null);

        /// <summary>플레이어가 지금 (물리 빔으로) 들고 있는 귀중품</summary>
        public static PhysGrabObject Held(PlayerAvatar p)
        {
            if (p == null) return null;
            PhysGrabber g = p.physGrabber;
            if (g != null && g.grabbed && IsValuable(g.grabbedPhysGrabObject)) return g.grabbedPhysGrabObject;
            // 다른 사람의 grabbedPhysGrabObject 가 이 게임에 안 맞춰져 있을 수 있어서, 근처 귀중품을 누가 잡고 있는지로도 확인
            List<PhysGrabObject> near = SemiFunc.PhysGrabObjectAllValuablesWithinRange(5f, p.transform.position);
            if (near == null) return null;
            foreach (PhysGrabObject o in near)
            {
                if (!IsValuable(o) || o.playerGrabbing == null) continue;
                foreach (PhysGrabber pg in o.playerGrabbing)
                    if (pg != null && pg.playerAvatar == p) return o;
            }
            return null;
        }

        /// <summary>아무도 안 들고 있는, 바닥에 놓인 귀중품 중 가장 가까운 것</summary>
        public static PhysGrabObject NearestLoose(Vector3 from, float range, HashSet<PhysGrabObject> skip = null)
        {
            List<PhysGrabObject> list = SemiFunc.PhysGrabObjectAllValuablesWithinRange(range, from);
            if (list == null) return null;
            PhysGrabObject best = null;
            float bd = range;
            foreach (PhysGrabObject o in list)
            {
                if (!IsValuable(o) || o.grabbed || (skip != null && skip.Contains(o))) continue;
                if (o.GetComponentInParent<PhysGrabCart>() != null) continue;
                float d = Vector3.Distance(from, o.transform.position);
                if (d < bd)
                {
                    bd = d;
                    best = o;
                }
            }
            return best;
        }

        /// <summary>(호스트) 물건을 목표 위치로 끌어다 붙잡아 둠 (매 프레임 호출). 플레이어는 그동안 못 집음.</summary>
        public static void HoldAt(PhysGrabObject o, Vector3 pos, Quaternion rot)
        {
            if (o == null || o.rb == null) return;
            o.OverrideZeroGravity(0.2f);
            o.OverrideGrabDisable(0.2f);
            o.OverrideIndestructible(0.2f);
            Rigidbody rb = o.rb;
            if (rb.isKinematic) return;
            Vector3 to = pos - rb.position;
            rb.velocity = to.magnitude > 3f ? to.normalized * 18f : to * 14f;
            rb.angularVelocity *= 0.5f;
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, rot, 0.15f));
        }
    }
}
