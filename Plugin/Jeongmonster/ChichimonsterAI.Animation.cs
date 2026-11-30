using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Jeongmonster
{
    /// <summary>
    /// Chichimonster 애니메이션 (코드로 뼈를 움직임, 다른 괴물과 같은 뼈 구조/축 규칙).
    ///  - 두 손: 항복하듯 손바닥을 뒷머리에 (RigIK, 팔꿈치는 양옆으로 활짝)
    ///  - 게다리춤: 무릎을 굽혀 다리를 넓게 벌리고, 박자에 맞춰 두 무릎을 벌렸다 오므리며 엉덩이를 들썩임.
    ///    움직일 때는 옆으로 종종걸음 (앞장선 발이 옆으로 벌어지고 뒷발이 따라붙음)
    ///  - 늘 쳐다보는 대상 쪽으로 몸(모델)을 돌리고 옆걸음으로 다가감. 돌아다닐 때는 게처럼 옆으로 걸음
    ///  - 승리의 춤: 더 깊게 앉아 더 빠르게 무릎을 털고 엉덩이를 돌림
    ///  - 죽음: 옆으로 픽 쓰러짐
    /// </summary>
    public partial class ChichimonsterAI
    {
        private Transform _modelRoot, _hips, _spine, _chest, _neck, _head, _jaw;
        private Transform _upArmL, _upArmR, _loArmL, _loArmR, _handL, _handR;
        private Transform _upLegL, _upLegR, _loLegL, _loLegR, _footL, _footR;
        private Vector3 _hipsBasePos;
        private readonly Dictionary<Transform, Vector3> _pose = new Dictionary<Transform, Vector3>();

        private float _fullScale = 1f;
        private Vector3 _lastPos;
        private Vector3 _vel;
        private float _stepPhase;
        private float _beat0;
        private float _flinch;
        private float _deathTime;
        private float _faceYaw;
        private float _crabSide = 90f;
        private float _nextCrabFlip;
        private PlayerControllerB _visualTarget;
        private float _nextVisualTargetPick;

        private float Scale => _modelRoot != null ? Mathf.Max(0.1f, _modelRoot.localScale.x) : 1f;

        private void FindRig()
        {
            _modelRoot = transform.Find("ModelRoot");
            Transform B(string n) => FindDeep(_modelRoot, n);
            _hips = B("Hips"); _spine = B("Spine"); _chest = B("Chest"); _neck = B("Neck"); _head = B("Head"); _jaw = B("Jaw");
            _upArmL = B("UpperArm.L"); _upArmR = B("UpperArm.R");
            _loArmL = B("LowerArm.L"); _loArmR = B("LowerArm.R");
            _handL = B("Hand.L"); _handR = B("Hand.R");
            _upLegL = B("UpperLeg.L"); _upLegR = B("UpperLeg.R");
            _loLegL = B("LowerLeg.L"); _loLegR = B("LowerLeg.R");
            _footL = B("Foot.L"); _footR = B("Foot.R");
            _hipsBasePos = _hips.localPosition;
            _lastPos = transform.position;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                Transform r = FindDeep(c, name);
                if (r != null) return r;
            }
            return null;
        }

        private void Set(Transform bone, float x, float y = 0f, float z = 0f)
        {
            if (bone != null) _pose[bone] = new Vector3(x, y, z);
        }

        private Quaternion Posed(Transform bone) =>
            bone != null && _pose.TryGetValue(bone, out Vector3 e) ? Quaternion.Euler(e) : Quaternion.identity;

        private static Vector3 PlayerHead(PlayerControllerB p) =>
            p.gameplayCamera != null ? p.gameplayCamera.transform.position : p.transform.position + Vector3.up * 1.9f;

        /// <summary>쳐다볼 대상: 붙잡은 플레이어 > (오너) targetPlayer > 가까운 플레이어 (다른 클라이언트)</summary>
        private PlayerControllerB VisualTarget()
        {
            if (currentBehaviourStateIndex == Dancing && _danceWith != null && !_danceWith.isPlayerDead) return _danceWith;
            if (targetPlayer != null) return targetPlayer;
            if (Time.time >= _nextVisualTargetPick && StartOfRound.Instance != null)
            {
                _nextVisualTargetPick = Time.time + 0.4f;
                _visualTarget = null;
                float best = Cfg.ChichiSightRange.Value;
                foreach (PlayerControllerB p in StartOfRound.Instance.allPlayerScripts)
                {
                    if (p == null || !p.isPlayerControlled || p.isPlayerDead) continue;
                    float dist = Vector3.Distance(p.transform.position, transform.position);
                    if (dist < best)
                    {
                        best = dist;
                        _visualTarget = p;
                    }
                }
            }
            return _visualTarget;
        }

        public void LateUpdate()
        {
            Animate(Time.deltaTime);
        }

        private void Animate(float dt)
        {
            if (_modelRoot == null || dt <= 0f) return;
            float now = Time.time;
            if (_flinch > 0f) _flinch = Mathf.Max(0f, _flinch - dt);

            Vector3 delta = transform.position - _lastPos;
            _lastPos = transform.position;
            delta.y = 0f;
            Vector3 v = delta / dt;
            if (v.magnitude > 40f) v = Vector3.zero;
            _vel = Vector3.Lerp(_vel, v, 1f - Mathf.Exp(-8f * dt));

            _pose.Clear();
            if (isEnemyDead)
            {
                AnimateDeath(dt);
                return;
            }

            int s = currentBehaviourStateIndex;
            bool party = s == Dancing;
            float sc = Scale;

            // ---------------- 몸(모델) 방향: 대상 쪽을 보고 옆걸음. 대상이 없으면 게처럼 옆으로 걸음
            float wantYaw = 0f;
            PlayerControllerB vt = s != Roaming ? VisualTarget() : null;
            if (vt != null)
            {
                Vector3 to = vt.transform.position - transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f)
                    wantYaw = Mathf.Clamp(Vector3.SignedAngle(transform.forward, to, Vector3.up), -120f, 120f);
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
            _modelRoot.localRotation = Quaternion.Slerp(_modelRoot.localRotation, Quaternion.Euler(0f, _faceYaw, 0f),
                                                        1f - Mathf.Exp(-12f * dt));
            _modelRoot.localPosition = Vector3.Lerp(_modelRoot.localPosition, Vector3.zero, 1f - Mathf.Exp(-10f * dt));

            // 모델 기준 속도 (옆 = x, 앞 = z)
            Vector3 vm = _modelRoot.InverseTransformDirection(_vel);       // (회전만 반영, m/s)
            float speed = new Vector2(vm.x, vm.z).magnitude;
            float lateral = vm.x;

            // ---------------- 박자
            float beats = (now + _beat0) * Bps * (party ? 1.35f : 1f);
            float bp = beats - Mathf.Floor(beats);                         // 한 박 안의 위치 0..1
            float bounce = Mathf.Pow(Mathf.Abs(Mathf.Cos(bp * Mathf.PI)), 1.5f);   // 박마다 쿵: 1 -> 0 -> 1
            float flap = Mathf.Sin(beats * Mathf.PI * 2f * (party ? 2f : 1f));      // 무릎 벌림(+) / 오므림(-)
            float sway = Mathf.Sin(beats * Mathf.PI) * (party ? 7f : 4f);           // 엉덩이 좌우 (두 박에 한 번)

            float squat = party ? 1.25f : 1f;
            Vector3 hipsOffset = new Vector3(0f, -(0.06f + 0.035f * bounce) * squat, 0f);

            // ---------------- 게다리: 넓게 벌리고 무릎 굽힘 + 무릎 털기
            float thighX = -(30f + 10f * bounce) * squat;
            float kneeX = (52f + 16f * bounce) * squat;
            float footX = -(20f + 6f * bounce) * squat;
            float open = 0.5f + 0.5f * flap;
            float twist = 6f + 22f * open;                                  // 무릎 바깥쪽 (왼쪽 = -Y, 오른쪽 = +Y)
            float spread = 15f;

            // 옆 종종걸음: 앞장선 발이 들리며 옆으로 벌어지고, 뒷발이 따라와 붙음
            float stepLen = 0.32f;
            _stepPhase += Mathf.Min(speed, 6f) / stepLen * Mathf.PI * dt;
            float step = Mathf.Sin(_stepPhase);
            float moving = Mathf.Clamp01(speed / 0.8f);
            float lead = lateral >= 0f ? 1f : -1f;                         // +1 = 오른쪽(+X)으로 감
            float liftR = Mathf.Max(0f, step) * moving, liftL = Mathf.Max(0f, -step) * moving;
            float outR = (lead > 0 ? liftR * 10f : -liftR * 4f), outL = (lead < 0 ? liftL * 10f : -liftL * 4f);

            Set(_upLegL, thighX - 14f * liftL, -twist, -spread - outL);
            Set(_upLegR, thighX - 14f * liftR, twist, spread + outR);
            Set(_loLegL, kneeX + 22f * liftL);
            Set(_loLegR, kneeX + 22f * liftR);
            Set(_footL, footX - 6f * liftL, 0f, 6f);
            Set(_footR, footX - 6f * liftR, 0f, -6f);
            Set(_hips, 6f * squat, (party ? Mathf.Sin(beats * Mathf.PI) * 12f : 0f), sway);

            // 상체: 살짝 뒤로 젖히고 박자에 맞춰 흔들흔들 (손은 뒷머리)
            Set(_spine, -6f + 3f * bounce, Mathf.Sin(beats * Mathf.PI * 2f) * 4f, -sway * 0.6f);
            Set(_chest, -4f, Mathf.Sin(beats * Mathf.PI * 2f) * 3f, -sway * 0.3f);
            Set(_jaw, party ? 6f + 5f * bounce : 1.5f);

            Vector3 headRot = new Vector3(6f * bounce - 2f, 0f, sway * 0.8f);
            if (vt != null)
            {
                Vector2 la = LookAngles(PlayerHead(vt));
                headRot.x += la.y * 0.7f;
                headRot.y = la.x;
            }
            if (party) headRot.x += 8f * bounce;                          // 신나게 끄덕끄덕

            if (_flinch > 0f)
            {
                headRot.x -= 22f * (_flinch / 0.3f);
                if (_pose.TryGetValue(_spine, out Vector3 sp)) _pose[_spine] = sp + new Vector3(-10f * (_flinch / 0.3f), 0f, 0f);
            }
            float rate = party ? 22f : 16f;
            bool stunned = stunNormalizedTimer > 0f;
            if (stunned)
            {
                headRot += new Vector3(Random.Range(-4f, 4f), Random.Range(-4f, 4f), Random.Range(-6f, 6f));
                rate = 40f;
            }

            Set(_neck, headRot.x * 0.35f, headRot.y * 0.4f, headRot.z * 0.3f);
            Set(_head, headRot.x * 0.65f, headRot.y * 0.6f, headRot.z * 0.7f);

            float k2 = 1f - Mathf.Exp(-rate * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
            {
                if (IsArmBone(kv.Key)) continue;
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), k2);
            }
            _hips.localPosition = Vector3.Lerp(_hips.localPosition, _hipsBasePos + hipsOffset, k2);

            // ---------------- 팔: 항복하듯 손바닥을 뒷머리에 (IK), 팔꿈치는 양옆으로
            // 머리 뼈 로컬 좌표 (모델 단위): 뒤통수 양쪽
            Vector3 tL = _head.TransformPoint(HandOnHead(-1f));
            Vector3 tR = _head.TransformPoint(HandOnHead(1f));
            Vector3 right = _modelRoot.right, up = _modelRoot.up, fwd = _modelRoot.forward;
            Vector3 poleL = _upArmL.position - right * (0.5f * sc) + up * (0.15f * sc) + fwd * (0.1f * sc);
            Vector3 poleR = _upArmR.position + right * (0.5f * sc) + up * (0.15f * sc) + fwd * (0.1f * sc);
            RigIK.Solve(_upArmL, _loArmL, _handL, tL, poleL, out Quaternion aL, out Quaternion bL);
            RigIK.Solve(_upArmR, _loArmR, _handR, tR, poleR, out Quaternion aR, out Quaternion bR);
            float ka = 1f - Mathf.Exp(-18f * dt);
            Apply(_upArmL, aL, ka); Apply(_loArmL, bL, ka); Apply(_handL, Quaternion.Euler(0f, 0f, -20f), ka);
            Apply(_upArmR, aR, ka); Apply(_loArmR, bR, ka); Apply(_handR, Quaternion.Euler(0f, 0f, 20f), ka);
        }

        /// <summary>손바닥을 대는 뒤통수 자리 (머리 뼈 로컬, 모델 단위). side: -1 = 왼손, +1 = 오른손</summary>
        internal static Vector3 HandOnHead(float side) => new Vector3(0.06f * side, 0.08f, -0.095f);

        private bool IsArmBone(Transform t) =>
            t == _upArmL || t == _loArmL || t == _handL || t == _upArmR || t == _loArmR || t == _handR;

        private static void Apply(Transform bone, Quaternion target, float k)
        {
            if (bone != null) bone.localRotation = Quaternion.Slerp(bone.localRotation, target, k);
        }

        /// <summary>대상 쪽을 보도록 목/머리 각도 (모델 기준 yaw, pitch[+ = 아래])</summary>
        private Vector2 LookAngles(Vector3 worldTarget)
        {
            Vector3 from = _head.position + _head.up * 0.08f * Scale;
            Vector3 d = _modelRoot.InverseTransformDirection(worldTarget - from);
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            return new Vector2(Mathf.Clamp(yaw, -70f, 70f), Mathf.Clamp(pitch, -40f, 50f));
        }

        /// <summary>옆으로 픽 쓰러짐 (손은 머리에서 떨어져 바닥으로)</summary>
        private void AnimateDeath(float dt)
        {
            _deathTime += dt;
            float k = Mathf.Clamp01(_deathTime / 0.6f);
            k = k * k;
            Quaternion face = Quaternion.Euler(0f, _faceYaw, 0f);
            _modelRoot.localRotation = face * Quaternion.Euler(0f, 0f, 84f * k);
            _modelRoot.localPosition = face * new Vector3(-0.25f * k * Scale, 0.12f * k * Scale, 0f);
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
            _hips.localPosition = Vector3.Lerp(_hips.localPosition, _hipsBasePos, 1f - Mathf.Exp(-10f * dt));
            float r = 1f - Mathf.Exp(-10f * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), r);
        }
    }
}
