using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongmonsterREPO
{
    /// <summary>
    /// Pigmonster 애니메이션 (리썰 판과 같음): 뒤뚱 걸음, 돌진 예고(몸을 젖히고 팔 벌리고 발로 바닥 긁기),
    /// 배 돌진, 무릎 짚고 숨 몰아쉬기, 허리 숙여 주워 먹기(팔 IK), 트림.
    /// </summary>
    internal partial class PigmonsterAI
    {
        private float _deathTime;

        private Quaternion Posed(Transform bone) =>
            bone != null && _pose.TryGetValue(bone, out Vector3 e) ? Quaternion.Euler(e) : Quaternion.identity;

        private Vector3 MouthPoint() => _head.TransformPoint(new Vector3(0f, -0.045f, 0.11f));

        protected override void Animate(float dt)
        {
            float now = Time.time;
            float vs = MeasureSpeed(dt);
            _pose.Clear();
            if (Dead)
            {
                AnimateDeath(dt);
                return;
            }
            _deathTime = 0f;
            float k0 = 1f - Mathf.Exp(-10f * dt);
            ModelRoot.localRotation = Quaternion.Slerp(ModelRoot.localRotation, Quaternion.identity, k0);
            ModelRoot.localPosition = Vector3.Lerp(ModelRoot.localPosition, _rootBasePos, k0);

            int s = State;
            float st = StateTime;
            bool windup = s == Charging && st < Windup;
            bool rushing = s == Charging && !windup;
            float rate = 12f;
            Vector3 hipsOffset = Vector3.zero;
            Vector3 fwd = Forward, right = ModelRoot.right;

            // ---------------- 뒤뚱 걸음
            float stride = rushing ? 1.6f : 0.85f;
            _phase += vs / stride * Mathf.PI * 2f * dt;
            float walk = Mathf.Clamp01(vs / (rushing ? 4f : 0.9f));
            float sn = Mathf.Sin(_phase), cs = Mathf.Cos(_phase);
            float legAmp = (rushing ? 42f : 20f) * walk;
            float kneeAmp = (rushing ? 62f : 28f) * walk;
            Set(_upLegL, -sn * legAmp, 0f, -3f);
            Set(_upLegR, sn * legAmp, 0f, 3f);
            Set(_loLegL, kneeAmp * Mathf.Max(0f, Mathf.Sin(_phase + 1.25f)));
            Set(_loLegR, kneeAmp * Mathf.Max(0f, Mathf.Sin(_phase + Mathf.PI + 1.25f)));
            Set(_footL, sn * 8f * walk);
            Set(_footR, -sn * 8f * walk);
            float sway = sn * (rushing ? 4f : 8f) * walk;   // 디딘 발 쪽으로 몸이 기울어짐
            Set(_hips, 0f, sn * 4f * walk, sway);
            hipsOffset.y = -Mathf.Abs(cs) * (rushing ? 0.05f : 0.03f) * walk;
            float lean = rushing ? 22f : 2f + 2f * walk;
            Set(_spine, lean * 0.5f, -sn * 3f * walk, -sway * 0.6f);
            Set(_chest, lean * 0.5f, -sn * 4f * walk, -sway * 0.3f);
            float armAmp = (rushing ? 40f : 18f) * walk;
            float armBack = rushing ? 28f : 0f;
            Set(_upArmL, sn * armAmp + armBack, 0f, -6f - 4f * walk);
            Set(_upArmR, -sn * armAmp + armBack, 0f, 6f + 4f * walk);
            Set(_loArmL, -(rushing ? 50f : 16f) - 8f * walk);
            Set(_loArmR, -(rushing ? 50f : 16f) - 8f * walk);
            Set(_handL, 0f);
            Set(_handR, 0f);
            bool talking = Voice != null && Voice.isPlaying;
            Set(_jaw, 3f + (talking ? Mathf.Abs(Mathf.Sin(now * 8f)) * 7f : 0f));

            Vector3 headRot = new Vector3(3f + Mathf.Sin(now * 0.7f) * 3f, Mathf.Sin(now * 0.45f) * 15f, sway * 0.4f);
            PlayerAvatar vt = s == Chasing || s == Charging || s == Recovering ? VisualTarget() : null;
            if (vt != null)
            {
                Vector2 la = LookAngles(PlayerHead(vt), 0f);
                headRot.x = Mathf.Lerp(headRot.x, la.y, 0.8f);
                headRot.y = la.x;
            }

            bool ikL = false, ikR = false;
            Vector3 tL = Vector3.zero, tR = Vector3.zero;
            float ikK = 0f;
            float sc = Scale;
            if (windup)
            {
                // 몸을 뒤로 젖히고 두 팔을 벌려 들고, 오른발로 바닥을 긁음
                float k = Mathf.Clamp01(st / 0.35f);
                float paw = Mathf.Sin(now * 14f);
                Set(_spine, -14f * k);
                Set(_chest, -10f * k);
                Set(_upArmL, -25f * k, 0f, -55f * k);
                Set(_upArmR, -25f * k, 0f, 55f * k);
                Set(_loArmL, -35f * k);
                Set(_loArmR, -35f * k);
                Set(_upLegL, -5f * k, 0f, -6f);
                Set(_loLegL, 14f * k);
                Set(_footL, -8f * k);
                Set(_upLegR, (15f + paw * 18f) * k, 0f, 6f);
                Set(_loLegR, (20f + Mathf.Max(0f, paw) * 25f) * k);
                Set(_footR, 0f);
                hipsOffset.y = -0.04f * k;
                headRot.x += 12f * k;   // 고개를 숙이고 노려봄
                Set(_jaw, 10f + Mathf.Abs(Mathf.Sin(now * 11f)) * 8f);
                rate = 16f;
            }
            else if (rushing)
            {
                headRot.x -= 8f;
                Set(_jaw, 18f);
                rate = 18f;
            }
            else if (s == Recovering)
            {
                // 무릎을 짚고 숨을 몰아쉼
                float breath = Mathf.Sin(now * 2f * Mathf.PI * 1.6f);
                Set(_spine, 32f + breath * 3f);
                Set(_chest, 14f + breath * 4f);
                Set(_upLegL, -24f, 0f, -8f);
                Set(_upLegR, -24f, 0f, 8f);
                Set(_loLegL, 38f);
                Set(_loLegR, 38f);
                Set(_footL, -14f);
                Set(_footR, -14f);
                hipsOffset.y = -0.06f;
                headRot = new Vector3(-30f + breath * 6f, headRot.y * 0.3f, 0f);
                Set(_jaw, 16f + breath * 6f);
                ikL = ikR = true;
                ikK = Mathf.Clamp01(st / 0.35f);
                tL = _loLegL.position + fwd * (0.07f * sc) + Vector3.up * (0.04f * sc);
                tR = _loLegR.position + fwd * (0.07f * sc) + Vector3.up * (0.04f * sc);
                rate = 10f;
            }
            else if (s == Eating)
            {
                float t = st;
                ikR = true;
                if (t < PickupAt + 0.25f)
                {
                    // 허리를 숙이고 오른손을 바닥의 귀중품으로
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / PickupAt));
                    float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - PickupAt) / 0.25f));
                    float bend = k * (1f - rise * 0.5f);
                    Set(_spine, 42f * bend);
                    Set(_chest, 22f * bend);
                    Set(_upLegL, -30f * bend, 0f, -6f);
                    Set(_upLegR, -30f * bend, 0f, 6f);
                    Set(_loLegL, 48f * bend);
                    Set(_loLegR, 48f * bend);
                    Set(_footL, -18f * bend);
                    Set(_footR, -18f * bend);
                    hipsOffset.y = -0.09f * bend;
                    headRot = new Vector3(28f * bend, 0f, 0f);
                    Vector3 itemPos = _eatItem != null && t < PickupAt ? _eatItem.transform.position : Feet + fwd * (0.45f * sc);
                    tR = itemPos + Vector3.up * (0.06f * sc);
                    ikK = k;
                }
                else
                {
                    // 일어서서 오른손으로 입에 넣고 씹음, 왼손은 배 위
                    float chew = Mathf.Max(0f, Mathf.Sin(now * 9f));
                    Set(_spine, 4f);
                    Set(_chest, 2f);
                    Set(_jaw, 6f + chew * 18f);
                    headRot = new Vector3(6f + chew * 3f, 0f, 6f);
                    tR = MouthPoint() + fwd * (0.06f * sc) - Vector3.up * (0.05f * sc) + Vector3.up * (Mathf.Sin(now * 9f) * 0.012f * sc);
                    ikK = Mathf.Lerp(0.1f, 1f, Mathf.Clamp01((t - PickupAt - 0.25f) / 0.35f));
                    ikL = true;
                    tL = _spine.position + fwd * (0.26f * sc) + Vector3.up * (0.05f * sc) - right * (0.06f * sc);
                }
                rate = 14f;
            }

            // 다 먹고 나서 트림
            float sinceBurp = now - _burpAt;
            if (sinceBurp >= 0f && sinceBurp < 0.6f)
            {
                headRot.x -= 22f;
                Set(_jaw, 26f);
            }
            if (_flinch > 0f)
            {
                headRot.x -= 25f * (_flinch / 0.35f);
                Add(_spine, -10f * (_flinch / 0.35f));
            }
            if (Stunned) ikL = ikR = false;
            AddStunGrab(ref headRot, ref rate, now);
            if (Grabbed) ikL = ikR = false;
            SetHead(headRot);

            float k2 = 1f - Mathf.Exp(-rate * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
            {
                if (IsArmBone(kv.Key)) continue;
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), k2);
            }
            _hips.localPosition = Vector3.Lerp(_hips.localPosition, _hipsBasePos + hipsOffset, k2);

            // ---------------- 팔: 정해 둔 자세 + (필요하면) 손 위치 IK
            Quaternion ulL = Posed(_upArmL), llL = Posed(_loArmL), ulR = Posed(_upArmR), llR = Posed(_loArmR);
            if (ikK > 0.001f && (ikL || ikR))
            {
                Vector3 back = -fwd * (0.35f * sc), down = Vector3.down * (0.2f * sc);
                if (ikL)
                {
                    Vector3 pole = _upArmL.position - right * (0.45f * sc) + back + down;
                    RigIK.Solve(_upArmL, _loArmL, _handL, tL, pole, out Quaternion a, out Quaternion b);
                    ulL = Quaternion.Slerp(ulL, a, ikK);
                    llL = Quaternion.Slerp(llL, b, ikK);
                }
                if (ikR)
                {
                    Vector3 pole = _upArmR.position + right * (0.45f * sc) + back + down;
                    RigIK.Solve(_upArmR, _loArmR, _handR, tR, pole, out Quaternion a, out Quaternion b);
                    ulR = Quaternion.Slerp(ulR, a, ikK);
                    llR = Quaternion.Slerp(llR, b, ikK);
                }
            }
            float ka = 1f - Mathf.Exp(-(ikK > 0.001f ? 16f : rate) * dt);
            Rot(_upArmL, ulL, ka); Rot(_loArmL, llL, ka); Rot(_handL, Posed(_handL), ka);
            Rot(_upArmR, ulR, ka); Rot(_loArmR, llR, ka); Rot(_handR, Posed(_handR), ka);
        }

        private bool IsArmBone(Transform t) =>
            t == _upArmL || t == _loArmL || t == _handL || t == _upArmR || t == _loArmR || t == _handR;

        private static void Rot(Transform bone, Quaternion target, float k)
        {
            if (bone != null) bone.localRotation = Quaternion.Slerp(bone.localRotation, target, k);
        }

        private void AnimateDeath(float dt)
        {
            _deathTime += dt;
            float k = Mathf.Clamp01(_deathTime / 0.8f);
            k = k * k * k;
            ModelRoot.localRotation = Quaternion.Euler(-82f * k, 0f, 0f);
            ModelRoot.localPosition = _rootBasePos + new Vector3(0f, 0.2f * k * Scale, 0f);
            Set(_upArmL, -30f, 0f, -75f);
            Set(_upArmR, -25f, 0f, 80f);
            Set(_loArmL, -20f);
            Set(_loArmR, -35f);
            Set(_upLegL, -25f, 0f, -12f);
            Set(_upLegR, -15f, 0f, 14f);
            Set(_loLegL, 30f);
            Set(_loLegR, 20f);
            Set(_hips, 0f);
            Set(_spine, 0f);
            Set(_chest, 0f);
            Set(_neck, -10f, 0f, 8f);
            Set(_head, -12f, 20f, 15f);
            Set(_jaw, 24f);
            ApplyPose(10f, Vector3.zero, dt);
        }
    }
}
