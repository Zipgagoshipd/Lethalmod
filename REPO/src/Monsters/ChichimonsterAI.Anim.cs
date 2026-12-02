using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongmonsterREPO
{
    /// <summary>
    /// Chichimonster 애니메이션 (리썰 판과 같음): 손바닥은 뒷머리(IK), 팔꿈치는 양옆.
    /// 게다리춤: 다리를 넓게 벌리고 무릎을 굽힌 채 박자에 맞춰 무릎을 벌렸다 오므리고, 쿵쿵 위아래로 튀며 옆으로 종종걸음.
    /// 몸은 늘 대상 쪽을 보고(옆걸음), 대상이 없으면 게처럼 옆으로 걸음. 승리의 춤은 더 크게/빠르게.
    /// </summary>
    internal partial class ChichimonsterAI
    {
        private float _beat0, _faceYaw, _stepPhase, _nextCrabFlip, _crabSide = 90f, _deathTime;
        private Vector3 _vel, _lastPosA;

        /// <summary>손바닥을 대는 뒤통수 자리 (머리 뼈 로컬, 모델 단위). side: -1 = 왼손, +1 = 오른손</summary>
        internal static Vector3 HandOnHead(float side) => new Vector3(0.06f * side, 0.08f, -0.095f);

        protected override void Animate(float dt)
        {
            float now = Time.time;
            MeasureSpeed(dt);
            Vector3 wp = ModelRoot.parent != null ? ModelRoot.parent.position : ModelRoot.position;
            Vector3 v = (wp - _lastPosA) / Mathf.Max(1e-4f, dt);
            _lastPosA = wp;
            v.y = 0f;
            if (v.magnitude > 30f) v = Vector3.zero;
            _vel = Vector3.Lerp(_vel, v, 1f - Mathf.Exp(-8f * dt));
            _pose.Clear();
            if (Dead)
            {
                AnimateDeath(dt);
                return;
            }
            _deathTime = 0f;

            int s = State;
            bool party = s == Dancing;
            float sc = Scale;
            Transform body = ModelRoot.parent != null ? ModelRoot.parent : ModelRoot;

            // ---------------- 몸(모델) 방향: 대상 쪽을 보고 옆걸음. 대상이 없으면 게처럼 옆으로 걸음
            float wantYaw = 0f;
            PlayerAvatar vt = s != Roaming ? VisualTarget() : null;
            if (vt != null)
            {
                Vector3 to = vt.transform.position - body.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f) wantYaw = Mathf.Clamp(Vector3.SignedAngle(body.forward, to, Vector3.up), -120f, 120f);
            }
            else if (_vel.magnitude > 0.3f)
            {
                if (now >= _nextCrabFlip)
                {
                    _nextCrabFlip = now + Random.Range(4f, 9f);
                    _crabSide = Random.value < 0.5f ? 90f : -90f;
                }
                wantYaw = _crabSide;
            }
            _faceYaw = Mathf.LerpAngle(_faceYaw, wantYaw, 1f - Mathf.Exp(-6f * dt));
            ModelRoot.localRotation = Quaternion.Slerp(ModelRoot.localRotation, Quaternion.Euler(0f, _faceYaw, 0f), 1f - Mathf.Exp(-12f * dt));
            ModelRoot.localPosition = Vector3.Lerp(ModelRoot.localPosition, _rootBasePos, 1f - Mathf.Exp(-10f * dt));

            // 모델 기준 속도 (옆 = x, 앞 = z)
            Vector3 vm = ModelRoot.InverseTransformDirection(_vel) * sc;   // InverseTransformDirection 은 크기를 안 바꾸므로 m/s 그대로
            float speed = new Vector2(vm.x, vm.z).magnitude / sc;
            float lateral = vm.x;

            // ---------------- 박자
            float beats = (now + _beat0) * Bps * (party ? 1.35f : 1f);
            float bp = beats - Mathf.Floor(beats);
            float bounce = Mathf.Pow(Mathf.Abs(Mathf.Cos(bp * Mathf.PI)), 1.5f);   // 박마다 쿵: 1 -> 0 -> 1
            float flap = Mathf.Sin(beats * Mathf.PI * 2f * (party ? 2f : 1f));       // 무릎 벌림(+) / 오므림(-)
            float sway = Mathf.Sin(beats * Mathf.PI) * (party ? 7f : 4f);            // 엉덩이 좌우 (두 박에 한 번)
            float squat = party ? 1.25f : 1f;
            Vector3 hipsOffset = new Vector3(0f, -(0.06f + 0.035f * bounce) * squat, 0f);

            // ---------------- 게다리: 넓게 벌리고 무릎 굽힘 + 무릎 털기
            float thighX = -(30f + 10f * bounce) * squat;
            float kneeX = (52f + 16f * bounce) * squat;
            float footX = -(20f + 6f * bounce) * squat;
            float open = 0.5f + 0.5f * flap;
            float twist = 6f + 22f * open;
            float spread = 15f;
            float stepLen = 0.32f;
            _stepPhase += Mathf.Min(speed, 6f) / stepLen * Mathf.PI * dt;
            float step = Mathf.Sin(_stepPhase);
            float moving = Mathf.Clamp01(speed / 0.8f);
            float lead = lateral >= 0f ? 1f : -1f;
            float liftR = Mathf.Max(0f, step) * moving, liftL = Mathf.Max(0f, -step) * moving;
            float outR = lead > 0 ? liftR * 10f : -liftR * 4f, outL = lead < 0 ? liftL * 10f : -liftL * 4f;
            Set(_upLegL, thighX - 14f * liftL, -twist, -spread - outL);
            Set(_upLegR, thighX - 14f * liftR, twist, spread + outR);
            Set(_loLegL, kneeX + 22f * liftL);
            Set(_loLegR, kneeX + 22f * liftR);
            Set(_footL, footX - 6f * liftL, 0f, 6f);
            Set(_footR, footX - 6f * liftR, 0f, -6f);
            Set(_hips, 6f * squat, party ? Mathf.Sin(beats * Mathf.PI) * 12f : 0f, sway);
            Set(_spine, -6f + 3f * bounce, Mathf.Sin(beats * Mathf.PI * 2f) * 4f, -sway * 0.6f);
            Set(_chest, -4f, Mathf.Sin(beats * Mathf.PI * 2f) * 3f, -sway * 0.3f);
            Set(_jaw, party ? 6f + 5f * bounce : 1.5f);

            Vector3 headRot = new Vector3(6f * bounce - 2f, 0f, sway * 0.8f);
            if (vt != null)
            {
                Vector2 la = LookAngles(PlayerHead(vt), 0f);
                headRot.x += la.y * 0.7f;
                headRot.y = Mathf.Clamp(la.x, -70f, 70f);
            }
            if (party) headRot.x += 8f * bounce;   // 신나게 끄덕끄덕
            if (_flinch > 0f)
            {
                headRot.x -= 22f * (_flinch / 0.35f);
                Add(_spine, -10f * (_flinch / 0.35f));
            }
            float rate = party ? 22f : 16f;
            AddStunGrab(ref headRot, ref rate, now);
            SetHead(headRot);
            bool grabbed = Grabbed;

            float k2 = 1f - Mathf.Exp(-rate * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
            {
                if (IsArmBone(kv.Key) && !grabbed) continue;
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), k2);
            }
            _hips.localPosition = Vector3.Lerp(_hips.localPosition, _hipsBasePos + hipsOffset, k2);
            if (grabbed) return;

            // ---------------- 팔: 항복하듯 손바닥을 뒷머리에 (IK), 팔꿈치는 양옆으로
            Vector3 tL = _head.TransformPoint(HandOnHead(-1f));
            Vector3 tR = _head.TransformPoint(HandOnHead(1f));
            Vector3 right = ModelRoot.right, up = ModelRoot.up, fwd = ModelRoot.forward;
            Vector3 poleL = _upArmL.position - right * (0.5f * sc) + up * (0.15f * sc) + fwd * (0.1f * sc);
            Vector3 poleR = _upArmR.position + right * (0.5f * sc) + up * (0.15f * sc) + fwd * (0.1f * sc);
            RigIK.Solve(_upArmL, _loArmL, _handL, tL, poleL, out Quaternion aL, out Quaternion bL);
            RigIK.Solve(_upArmR, _loArmR, _handR, tR, poleR, out Quaternion aR, out Quaternion bR);
            float ka = 1f - Mathf.Exp(-18f * dt);
            Rot(_upArmL, aL, ka); Rot(_loArmL, bL, ka); Rot(_handL, Quaternion.Euler(0f, 0f, -20f), ka);
            Rot(_upArmR, aR, ka); Rot(_loArmR, bR, ka); Rot(_handR, Quaternion.Euler(0f, 0f, 20f), ka);
        }

        private bool IsArmBone(Transform t) =>
            t == _upArmL || t == _loArmL || t == _handL || t == _upArmR || t == _loArmR || t == _handR;

        private static void Rot(Transform bone, Quaternion target, float k)
        {
            if (bone != null) bone.localRotation = Quaternion.Slerp(bone.localRotation, target, k);
        }

        /// <summary>옆으로 픽 쓰러짐 (손은 머리에서 떨어져 바닥으로)</summary>
        private void AnimateDeath(float dt)
        {
            _deathTime += dt;
            float k = Mathf.Clamp01(_deathTime / 0.6f);
            k = k * k;
            Quaternion face = Quaternion.Euler(0f, _faceYaw, 0f);
            ModelRoot.localRotation = face * Quaternion.Euler(0f, 0f, 84f * k);
            ModelRoot.localPosition = _rootBasePos + face * new Vector3(-0.25f * k * Scale, 0.12f * k * Scale, 0f);
            Set(_upArmL, -40f, 0f, -70f);
            Set(_upArmR, -60f, 0f, 85f);
            Set(_loArmL, -30f);
            Set(_loArmR, -50f);
            Set(_upLegL, -35f, 0f, -10f);
            Set(_upLegR, -10f, 0f, 8f);
            Set(_loLegL, 50f);
            Set(_loLegR, 20f);
            Set(_hips, 0f);
            Set(_spine, 8f);
            Set(_chest, 4f);
            Set(_neck, 10f, 0f, -12f);
            Set(_head, 8f, 15f, -10f);
            Set(_jaw, 14f);
            ApplyPose(10f, Vector3.zero, dt);
        }
    }
}
