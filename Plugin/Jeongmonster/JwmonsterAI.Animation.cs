using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Jeongmonster
{
    /// <summary>
    /// Jwmonster 애니메이션 (코드로 뼈를 움직임, 다른 괴물과 같은 뼈 구조/축 규칙).
    /// 엉덩이 뼈를 앞으로 90도 눕혀 온몸을 바닥에 엎드리게 하고(가슴이 바닥 쪽), 고개만 들어 앞을 본다.
    ///  - 포복: 두 팔을 번갈아 앞으로 뻗어 바닥을 짚고(손 위치 IK) 끌어당기며, 다리는 개구리처럼 번갈아 옆으로 차올림.
    ///    빨리 기어 올 때는 팔다리가 더 크고 빠르게, 몸통이 좌우로 비틀림
    ///  - 발목 잡기: 오른손으로 플레이어 발목을 붙잡고 왼손은 바닥, 물 때마다 고개를 내리찍음
    ///  - 죽음: 바닥에 납작 엎어져 팔다리를 벌림
    /// </summary>
    public partial class JwmonsterAI
    {
        private Transform _modelRoot, _hips, _spine, _chest, _neck, _head, _jaw;
        private Transform _upArmL, _upArmR, _loArmL, _loArmR, _handL, _handR;
        private Transform _upLegL, _upLegR, _loLegL, _loLegR, _footL, _footR;
        private Vector3 _hipsBasePos;
        private readonly Dictionary<Transform, Vector3> _pose = new Dictionary<Transform, Vector3>();

        /// <summary>엎드렸을 때 엉덩이 뼈 위치 (모델 단위): 바닥에서 조금 위, 몸이 길찾기 위치 가운데에 오도록 뒤로</summary>
        internal static readonly Vector3 ProneHips = new Vector3(0f, 0.13f, -0.3f);

        private float _fullScale = 1f;
        private Vector3 _lastPos;
        private float _speed, _phase;
        private float _flinch;
        private float _deathTime;
        private bool _snapPose;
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

        private static Vector3 PlayerHead(PlayerControllerB p) =>
            p.gameplayCamera != null ? p.gameplayCamera.transform.position : p.transform.position + Vector3.up * 1.9f;

        private PlayerControllerB VisualTarget()
        {
            if (_grabbed != null) return _grabbed;
            if (targetPlayer != null) return targetPlayer;
            if (Time.time >= _nextVisualTargetPick && StartOfRound.Instance != null)
            {
                _nextVisualTargetPick = Time.time + 0.4f;
                _visualTarget = null;
                float best = Cfg.JwSightRange.Value;
                foreach (PlayerControllerB p in StartOfRound.Instance.allPlayerScripts)
                {
                    if (p == null || !p.isPlayerControlled || p.isPlayerDead) continue;
                    Vector3 d = p.transform.position - transform.position;
                    float dist = d.magnitude;
                    if (dist < best && dist > 0.01f && Vector3.Dot(transform.forward, d / dist) > 0.2f)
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
            float v = delta.magnitude / dt;
            if (v > 40f) v = 0f;
            _speed = Mathf.Lerp(_speed, v, 1f - Mathf.Exp(-8f * dt));
            float sc = Scale;
            float vs = _speed / sc;                                   // 모델 단위 속도

            _pose.Clear();
            _modelRoot.localRotation = Quaternion.Slerp(_modelRoot.localRotation, Quaternion.identity, 1f - Mathf.Exp(-10f * dt));
            _modelRoot.localPosition = Vector3.Lerp(_modelRoot.localPosition, Vector3.zero, 1f - Mathf.Exp(-10f * dt));
            if (isEnemyDead)
            {
                AnimateDeath(dt);
                return;
            }

            int s = currentBehaviourStateIndex;
            bool grabbing = _grabbed != null;
            float now2 = now - _stateChangedAt;

            // ---------------- 포복 주기 (몸이 나아간 거리만큼)
            float stride = 0.42f;                                    // 한 주기에 나아가는 거리 (모델 단위)
            _phase += vs / stride * Mathf.PI * 2f * dt;
            float moving = Mathf.Clamp01(vs / 0.5f);
            float fast = Mathf.Clamp01((vs - 2f) / 3f);              // 빠르게 기어 올 때 (안 볼 때 / 도망)
            float sn = Mathf.Sin(_phase);
            float roll = sn * (4f + 6f * fast) * moving;             // 몸통 비틀림

            // 엎드림: 엉덩이를 앞으로 90도 (상체는 앞으로 눕고 다리는 뒤로), 상체는 팔꿈치로 살짝 들림
            Set(_hips, 88f, sn * 4f * moving, roll);
            Set(_spine, -7f - 3f * fast, -sn * 4f * moving, -roll * 0.5f);
            Set(_chest, -9f - 4f * fast, -sn * 5f * moving, -roll * 0.3f);
            Vector3 hipsPos = ProneHips + new Vector3(0f, Mathf.Abs(Mathf.Cos(_phase)) * 0.015f * moving, 0f);

            // 다리: 개구리처럼 번갈아 무릎을 옆으로 끌어올렸다 뻗음 (발은 위로 들림)
            float kickL = 0.5f + 0.5f * Mathf.Sin(_phase + Mathf.PI) * moving;
            float kickR = 0.5f + 0.5f * Mathf.Sin(_phase) * moving;
            Set(_upLegL, -6f, 0f, -(10f + 26f * kickL));
            Set(_upLegR, -6f, 0f, 10f + 26f * kickR);
            Set(_loLegL, 25f + 55f * kickL);
            Set(_loLegR, 25f + 55f * kickR);
            Set(_footL, 20f);
            Set(_footR, 20f);

            // 고개: 들어서 앞(대상)을 봄
            Vector3 headRot = new Vector3(-36f, 0f, -roll * 0.6f);
            PlayerControllerB vt = s != Roaming ? VisualTarget() : null;
            if (vt != null)
            {
                Vector3 to = _modelRoot.InverseTransformDirection(PlayerHead(vt) - _head.position);
                float yaw = Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -60f, 60f);
                float up = Mathf.Clamp(Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -10f, 45f);
                headRot.x -= up * 0.5f;
                headRot.y = yaw;
            }
            Set(_jaw, 2f);

            // 손 위치 (IK): 어깨 앞 바닥을 번갈아 짚고 당김
            Vector3 fwd = _modelRoot.forward, right = _modelRoot.right;
            float floor = transform.position.y + 0.035f * sc;
            Vector3 HandPlant(Transform shoulder, float side, float ph)
            {
                float u = Mathf.Repeat(ph / (Mathf.PI * 2f), 1f);
                float reachF = (0.3f + 0.1f * fast) * sc, reachB = 0.02f * sc;
                float z, lift = 0f;
                if (moving < 0.05f)
                {
                    z = 0.2f * sc;                                    // 멈춰 있을 때: 팔꿈치를 짚고 엎드림
                }
                else if (u < 0.6f)
                {
                    z = Mathf.Lerp(reachF, reachB, u / 0.6f);        // 짚고 당기는 중 (손은 바닥에 고정된 것처럼)
                }
                else
                {
                    float w = (u - 0.6f) / 0.4f;
                    z = Mathf.Lerp(reachB, reachF, w);
                    lift = Mathf.Sin(w * Mathf.PI) * 0.07f * sc;     // 들어서 앞으로 뻗음
                }
                Vector3 b = shoulder.position;
                Vector3 p = new Vector3(b.x, 0f, b.z) + fwd * z + right * (side * 0.1f * sc);
                p.y = floor + lift;
                return p;
            }
            Vector3 tL = HandPlant(_upArmL, -1f, _phase);
            Vector3 tR = HandPlant(_upArmR, 1f, _phase + Mathf.PI);

            float rate = 12f + 6f * fast;
            if (grabbing)
            {
                // 오른손으로 발목을 움켜쥠, 왼손은 바닥, 물 때마다 고개를 내리찍음
                PlayerControllerB g = _grabbed;
                Vector3 toMe = transform.position - g.transform.position;
                toMe.y = 0f;
                toMe = toMe.sqrMagnitude > 0.001f ? toMe.normalized : -fwd;
                tR = g.transform.position + Vector3.up * (0.1f * sc) + toMe * (0.08f * sc);
                tL = transform.position + fwd * (0.25f * sc) - right * (0.18f * sc);
                tL.y = floor;
                float sinceBite = now - _biteAt;
                float chomp = sinceBite >= 0f && sinceBite < 0.35f ? Mathf.Sin(sinceBite / 0.35f * Mathf.PI) : 0f;
                headRot.x = Mathf.Lerp(headRot.x, 10f, chomp);
                Set(_jaw, 8f + 22f * chomp + 6f * Mathf.Abs(Mathf.Sin(now * 7f)));
                Set(_spine, -12f, 0f, 0f);
                Set(_chest, -12f + 6f * chomp, 0f, 0f);
                rate = 20f;
            }
            else if (s == Retreating && now2 < 0.4f)
            {
                headRot.x -= 10f;                                     // 놓고 움찔 물러남
            }

            if (_flinch > 0f) headRot.x -= 25f * (_flinch / 0.35f);
            if (stunNormalizedTimer > 0f)
            {
                headRot += new Vector3(Random.Range(-4f, 4f), Random.Range(-4f, 4f), Random.Range(-6f, 6f));
                rate = 40f;
            }
            Set(_neck, headRot.x * 0.55f, headRot.y * 0.45f, headRot.z * 0.4f);
            Set(_head, headRot.x * 0.45f, headRot.y * 0.55f, headRot.z * 0.6f);

            float k2 = _snapPose ? 1f : 1f - Mathf.Exp(-rate * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
            {
                if (IsArmBone(kv.Key)) continue;
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), k2);
            }
            _hips.localPosition = Vector3.Lerp(_hips.localPosition, hipsPos, k2);

            // ---------------- 팔 IK (팔꿈치는 바깥쪽 위로)
            Vector3 upW = Vector3.up;
            Vector3 poleL = _upArmL.position - right * (0.4f * sc) + upW * (0.3f * sc) - fwd * (0.1f * sc);
            Vector3 poleR = _upArmR.position + right * (0.4f * sc) + upW * (0.3f * sc) - fwd * (0.1f * sc);
            RigIK.Solve(_upArmL, _loArmL, _handL, tL, poleL, out Quaternion aL, out Quaternion bL);
            RigIK.Solve(_upArmR, _loArmR, _handR, tR, poleR, out Quaternion aR, out Quaternion bR);
            float ka = _snapPose ? 1f : 1f - Mathf.Exp(-(grabbing ? 22f : 16f) * dt);
            Apply(_upArmL, aL, ka); Apply(_loArmL, bL, ka); Apply(_handL, Quaternion.Euler(-20f, 0f, 0f), ka);
            Apply(_upArmR, aR, ka); Apply(_loArmR, bR, ka); Apply(_handR, Quaternion.Euler(-20f, 0f, 0f), ka);
            _snapPose = false;
        }

        private bool IsArmBone(Transform t) =>
            t == _upArmL || t == _loArmL || t == _handL || t == _upArmR || t == _loArmR || t == _handR;

        private static void Apply(Transform bone, Quaternion target, float k)
        {
            if (bone != null) bone.localRotation = Quaternion.Slerp(bone.localRotation, target, k);
        }

        /// <summary>바닥에 납작 엎어짐: 고개를 떨구고 팔다리를 벌림</summary>
        private void AnimateDeath(float dt)
        {
            _deathTime += dt;
            Set(_hips, 90f, 0f, 0f);
            Set(_spine, 0f);
            Set(_chest, 0f);
            Set(_neck, 0f, 25f, 0f);
            Set(_head, 4f, 30f, 0f);
            Set(_jaw, 12f);
            Set(_upArmL, -150f, 0f, -35f);
            Set(_upArmR, -60f, 0f, 70f);
            Set(_loArmL, -20f);
            Set(_loArmR, -40f);
            Set(_handL, 0f);
            Set(_handR, 0f);
            Set(_upLegL, -4f, 0f, -18f);
            Set(_upLegR, -4f, 0f, 12f);
            Set(_loLegL, 15f);
            Set(_loLegR, 35f);
            Set(_footL, 30f);
            Set(_footR, 30f);
            float r = 1f - Mathf.Exp(-8f * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), r);
            _hips.localPosition = Vector3.Lerp(_hips.localPosition, ProneHips - new Vector3(0f, 0.03f, 0f), r);
        }
    }
}
