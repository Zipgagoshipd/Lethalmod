using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongmonsterREPO
{
    /// <summary>
    /// Jwmonster 애니메이션 (리썰 판과 같음): 거미처럼 기어 옴.
    ///  - 엉덩이 뼈를 앞으로 눕혀 몸통을 바닥 가까이 수평으로 띄우고, 손발 네 개로 받침.
    ///    팔꿈치와 무릎은 양옆 위로 꺾여 솟고, 발은 까치발 (팔 + 다리 모두 RigIK).
    ///  - 걸음: 대각선 손발을 번갈아 높이 들어 옮기는 빠른 종종걸음 (호스트가 속도를 끊었다 놓았다 -> 멈칫/확).
    ///  - 경련: 불규칙하게 고개를 홱 꺾고 다리 하나를 툭. 발목 잡기: 앞몸을 쳐들고 두 손으로 다리를 움켜쥐고 물 때마다 고개를 처박음.
    ///  - 죽음: 뒤집혀서 팔다리를 오그림 (죽은 거미)
    /// </summary>
    internal partial class JwmonsterAI
    {
        internal static readonly Vector3 SpiderHips = new Vector3(0f, 0.16f, -0.22f);
        internal static readonly Vector3 DeadHips = new Vector3(0f, 0.13f, 0.1f);
        internal const float Stride = 0.5f, Stance = 0.55f;
        internal const float HandSide = 0.24f, HandFwd = 0.16f, FootSide = 0.34f, FootFwd = -0.06f;
        internal const float HandLift = 0.12f, FootLift = 0.1f;

        private bool _snapPose = true;
        private float _deathTime, _biteAt = -100f;
        private float _twStart = -10f, _twEnd = -10f, _nextTwitchJw;
        private Vector3 _twHead;
        private float _twJaw;
        private int _twLimb = -1;

        internal static Vector3 HandRot(float side) => new Vector3(-65f, 0f, side * 15f);
        internal static readonly Vector3 FootRot = new Vector3(50f, 0f, 0f);

        private void UpdateTwitch(float now)
        {
            if (now < _nextTwitchJw) return;
            _nextTwitchJw = now + Random.Range(0.9f, 3.2f);
            _twStart = now;
            _twEnd = now + Random.Range(0.25f, 0.75f);
            float side = Random.value < 0.5f ? -1f : 1f;
            _twHead = new Vector3(Random.Range(-14f, 10f), Random.Range(-25f, 25f), side * Random.Range(25f, 55f));
            _twJaw = Random.Range(4f, 18f);
            _twLimb = Random.value < 0.45f ? Random.Range(0, 4) : -1;
        }

        private float TwitchK(float now)
        {
            if (now < _twStart || now > _twEnd) return 0f;
            return Mathf.Clamp01(Mathf.Min((now - _twStart) / 0.06f, (_twEnd - now) / 0.15f));
        }

        protected override void Animate(float dt)
        {
            float now = Time.time;
            float vs = MeasureSpeed(dt);
            float sc = Scale;
            _pose.Clear();
            SettleRoot(dt);
            if (Dead)
            {
                AnimateDeath(dt);
                return;
            }
            _deathTime = 0f;

            int s = State;
            bool grabbing = s == Grabbing && Alive(Target);
            bool stunned = Stunned;
            if (!stunned) UpdateTwitch(now);
            float tw = stunned ? 0f : TwitchK(now);

            // ---------------- 걸음 주기 (몸이 나아간 거리만큼)
            _phase += vs / Stride * Mathf.PI * 2f * dt;
            float moving = grabbing ? 0f : Mathf.Clamp01(vs / 0.4f);
            float fast = Mathf.Clamp01((vs - 2f) / 3f);
            float sn = Mathf.Sin(_phase);
            float roll = sn * (5f + 5f * fast) * moving;
            float breath = Mathf.Sin(now * Mathf.PI * 2f * 0.45f) * (1f - moving);
            Set(_hips, 88f, sn * 5f * moving, roll);
            Set(_spine, -2f - 2f * breath, -sn * 4f * moving, -roll * 0.5f);
            Set(_chest, -2f, -sn * 5f * moving, -roll * 0.3f);
            Vector3 hipsPos = SpiderHips + new Vector3(0f, Mathf.Abs(Mathf.Cos(_phase)) * 0.02f * moving + breath * 0.006f, 0f);

            // 고개: 들어서 대상을 봄 + 경련
            Vector3 headRot = new Vector3(-75f, 0f, -roll * 0.4f);
            PlayerAvatar vt = s != Roaming ? VisualTarget() : null;
            if (vt != null)
            {
                Vector3 to = ModelRoot.InverseTransformDirection(PlayerHead(vt) - _head.position);
                headRot.y = Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -60f, 60f);
                headRot.x -= Mathf.Clamp(Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -10f, 40f) * 0.5f;
            }
            headRot += _twHead * tw;
            Set(_jaw, 4f + _twJaw * tw);
            float sinceBite = now - _biteAt;
            float chomp = grabbing && sinceBite >= 0f && sinceBite < 0.35f ? Mathf.Sin(sinceBite / 0.35f * Mathf.PI) : 0f;
            if (grabbing)
            {
                Set(_spine, -16f);
                Set(_chest, -12f + 6f * chomp);
                hipsPos.y += 0.03f;
                headRot.x = Mathf.Lerp(headRot.x, -25f, chomp);
                Set(_jaw, 10f + 22f * chomp + 6f * Mathf.Abs(Mathf.Sin(now * 7f)));
            }
            else if (s == Retreating && StateTime < 0.4f)
            {
                headRot.x -= 10f;
            }
            float rate = 14f + 8f * fast;
            if (_flinch > 0f) headRot.x -= 25f * (_flinch / 0.35f);
            if (stunned)
            {
                headRot += new Vector3(Random.Range(-4f, 4f), Random.Range(-4f, 4f), Random.Range(-6f, 6f));
                rate = 40f;
            }
            Set(_neck, headRot.x * 0.55f, headRot.y * 0.45f, headRot.z * 0.4f);
            Set(_head, headRot.x * 0.45f, headRot.y * 0.55f, headRot.z * 0.6f);
            float k2 = _snapPose ? 1f : 1f - Mathf.Exp(-rate * dt);
            float kHead = _snapPose ? 1f : 1f - Mathf.Exp(-(tw > 0f ? 35f : rate) * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
            {
                if (IsLimbBone(kv.Key)) continue;
                float k = kv.Key == _neck || kv.Key == _head || kv.Key == _jaw ? kHead : k2;
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), k);
            }
            _hips.localPosition = Vector3.Lerp(_hips.localPosition, hipsPos, k2);

            // ---------------- 손발 디딜 곳 (거미 다리): 대각선 손발이 같이 움직임
            Vector3 fwd = ModelRoot.forward, right = ModelRoot.right, up = Vector3.up;
            float floor = Feet.y;
            float travel = Stride * Stance * sc;
            float liftK = 0.7f + 0.6f * fast;

            Vector3 Plant(Transform joint, float side, float sideOff, float z0, float lift, float height, float ph, int limb)
            {
                float u = Mathf.Repeat(ph / (Mathf.PI * 2f), 1f);
                float z, l = 0f;
                if (moving < 0.05f) z = z0 * sc - travel * 0.5f;
                else if (u < Stance) z = z0 * sc - travel * (u / Stance);
                else
                {
                    float w = (u - Stance) / (1f - Stance);
                    z = z0 * sc - travel + travel * Mathf.SmoothStep(0f, 1f, w);
                    l = Mathf.Sin(w * Mathf.PI) * lift * sc * liftK;
                }
                if (limb == _twLimb) l += 0.15f * sc * tw;
                Vector3 b = joint.position;
                Vector3 p = new Vector3(b.x, 0f, b.z) + fwd * z + right * (side * sideOff * sc);
                p.y = floor + height * sc + l;
                return p;
            }

            float phA = _phase, phB = _phase + Mathf.PI;   // A: 왼손+오른발, B: 오른손+왼발
            Vector3 hL = Plant(_upArmL, -1f, HandSide, HandFwd, HandLift, 0.035f, phA, 0);
            Vector3 hR = Plant(_upArmR, 1f, HandSide, HandFwd, HandLift, 0.035f, phB, 1);
            Vector3 fL = Plant(_upLegL, -1f, FootSide, FootFwd, FootLift, 0.07f, phB, 2);
            Vector3 fR = Plant(_upLegR, 1f, FootSide, FootFwd, FootLift, 0.07f, phA, 3);
            if (grabbing)
            {
                Vector3 gp = Target.transform.position;
                Vector3 toMe = Feet - gp;
                toMe.y = 0f;
                toMe = toMe.sqrMagnitude > 0.001f ? toMe.normalized : -fwd;
                Vector3 side = Vector3.Cross(Vector3.up, toMe);
                hR = gp + up * (0.1f * sc) + toMe * (0.07f * sc) + side * (0.04f * sc);   // 발목
                hL = gp + up * (0.32f * sc) + toMe * (0.09f * sc) - side * (0.05f * sc);  // 종아리
            }
            Vector3 poleArmL = _upArmL.position - right * (0.35f * sc) + up * (0.65f * sc) - fwd * (0.05f * sc);
            Vector3 poleArmR = _upArmR.position + right * (0.35f * sc) + up * (0.65f * sc) - fwd * (0.05f * sc);
            Vector3 poleLegL = _upLegL.position - right * (0.45f * sc) + up * (0.55f * sc) + fwd * (0.1f * sc);
            Vector3 poleLegR = _upLegR.position + right * (0.45f * sc) + up * (0.55f * sc) + fwd * (0.1f * sc);
            RigIK.Solve(_upArmL, _loArmL, _handL, hL, poleArmL, out Quaternion aL, out Quaternion bL);
            RigIK.Solve(_upArmR, _loArmR, _handR, hR, poleArmR, out Quaternion aR, out Quaternion bR);
            RigIK.Solve(_upLegL, _loLegL, _footL, fL, poleLegL, RigIK.RestKnee, out Quaternion cL, out Quaternion dL);
            RigIK.Solve(_upLegR, _loLegR, _footR, fR, poleLegR, RigIK.RestKnee, out Quaternion cR, out Quaternion dR);
            float ka = _snapPose ? 1f : 1f - Mathf.Exp(-(grabbing ? 24f : 20f + 10f * fast) * dt);
            Rot(_upArmL, aL, ka); Rot(_loArmL, bL, ka); Rot(_handL, Quaternion.Euler(HandRot(-1f)), ka);
            Rot(_upArmR, aR, ka); Rot(_loArmR, bR, ka); Rot(_handR, Quaternion.Euler(HandRot(1f)), ka);
            Rot(_upLegL, cL, ka); Rot(_loLegL, dL, ka); Rot(_footL, Quaternion.Euler(FootRot), ka);
            Rot(_upLegR, cR, ka); Rot(_loLegR, dR, ka); Rot(_footR, Quaternion.Euler(FootRot), ka);
            _snapPose = false;
        }

        private bool IsLimbBone(Transform t) =>
            t == _upArmL || t == _loArmL || t == _handL || t == _upArmR || t == _loArmR || t == _handR ||
            t == _upLegL || t == _loLegL || t == _footL || t == _upLegR || t == _loLegR || t == _footR;

        private static void Rot(Transform bone, Quaternion target, float k)
        {
            if (bone != null) bone.localRotation = Quaternion.Slerp(bone.localRotation, target, k);
        }

        /// <summary>죽은 거미: 뒤집혀서 팔다리를 하늘로 오그림 (마지막에 몇 번 움찔)</summary>
        private void AnimateDeath(float dt)
        {
            _deathTime += dt;
            float jerk = _deathTime < 1.6f ? Mathf.Max(0f, Mathf.Sin(_deathTime * 19f)) * (1f - _deathTime / 1.6f) * 14f : 0f;
            Set(_hips, -84f, 0f, 0f);
            Set(_spine, 12f);
            Set(_chest, 12f);
            Set(_neck, 20f, 0f, 10f);
            Set(_head, 14f, 25f, 10f);
            Set(_jaw, 16f);
            Set(_upArmL, -140f + jerk, 0f, -30f);
            Set(_upArmR, -140f - jerk, 0f, 30f);
            Set(_loArmL, -105f);
            Set(_loArmR, -105f);
            Set(_handL, -40f);
            Set(_handR, -40f);
            Set(_upLegL, -95f - jerk, 0f, -25f);
            Set(_upLegR, -95f + jerk, 0f, 25f);
            Set(_loLegL, 120f);
            Set(_loLegR, 120f);
            Set(_footL, 40f);
            Set(_footR, 40f);
            float r = 1f - Mathf.Exp(-9f * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), r);
            _hips.localPosition = Vector3.Lerp(_hips.localPosition, DeadHips, r);
        }
    }
}
