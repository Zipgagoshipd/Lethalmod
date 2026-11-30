using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Jeongmonster
{
    /// <summary>
    /// Jwmonster 애니메이션: 거미처럼 기어 옴 (코드로 뼈를 움직임, 다른 괴물과 같은 뼈 구조/축 규칙).
    /// 사용자 요청 (1.4.1): "거미처럼 무섭게 기어오는 것".
    ///  - 엉덩이 뼈를 앞으로 눕혀 몸통을 바닥 가까이 수평으로 띄우고, 손발 네 개로 몸을 받친다.
    ///    팔꿈치와 무릎은 양옆 위로 꺾여 솟아 거미 다리처럼 보이고, 발은 까치발로 디딘다 (팔 + 다리 모두 RigIK).
    ///  - 걸음: 대각선 손발(왼손+오른발, 오른손+왼발)을 번갈아 높이 들어 옮기는 빠른 종종걸음.
    ///    오너가 속도를 끊었다 놓았다 해서 멈칫 -> 확 튀어나옴 (JwmonsterAI.UpdateSkitter).
    ///  - 경련: 불규칙하게 고개를 홱 꺾고(기울임/돌림), 다리 하나를 툭 들었다 놓음. 입이 벌어짐.
    ///  - 발목 잡기: 앞몸을 쳐들고 두 손으로 플레이어 다리를 움켜쥐고, 물 때마다 고개를 처박음
    ///  - 죽음: 뒤집혀서 팔다리를 오그림 (죽은 거미)
    /// </summary>
    public partial class JwmonsterAI
    {
        private Transform _modelRoot, _hips, _spine, _chest, _neck, _head, _jaw;
        private Transform _upArmL, _upArmR, _loArmL, _loArmR, _handL, _handR;
        private Transform _upLegL, _upLegR, _loLegL, _loLegR, _footL, _footR;
        private Vector3 _hipsBasePos;
        private readonly Dictionary<Transform, Vector3> _pose = new Dictionary<Transform, Vector3>();

        /// <summary>거미 자세의 엉덩이 뼈 위치 (모델 단위): 몸통이 바닥에서 조금 뜨고, 몸이 길찾기 위치 가운데에 오도록 뒤로</summary>
        internal static readonly Vector3 SpiderHips = new Vector3(0f, 0.16f, -0.22f);
        internal static readonly Vector3 DeadHips = new Vector3(0f, 0.13f, 0.1f);

        /// <summary>걸음 한 주기에 몸이 나아가는 거리 (모델 단위) / 손발이 바닥을 짚고 있는 비율</summary>
        internal const float Stride = 0.5f, Stance = 0.55f;
        /// <summary>손: 어깨에서 바깥으로 / 짚기 시작할 때 어깨보다 앞. 발: 엉덩이 관절에서 바깥으로 / 짚기 시작할 때 z</summary>
        internal const float HandSide = 0.24f, HandFwd = 0.16f, FootSide = 0.34f, FootFwd = -0.06f;
        internal const float HandLift = 0.12f, FootLift = 0.1f;

        private float _fullScale = 1f;
        private Vector3 _lastPos;
        private float _speed, _phase;
        private float _flinch;
        private float _deathTime;
        private bool _snapPose;
        private PlayerControllerB _visualTarget;
        private float _nextVisualTargetPick;

        // 경련 (모든 클라이언트가 각자 무작위로: 연출만)
        private float _twStart = -10f, _twEnd = -10f, _nextTwitch;
        private Vector3 _twHead;
        private float _twJaw;
        private int _twLimb = -1;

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
            _nextTwitch = Time.time + Random.Range(0.5f, 2f);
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

        /// <summary>경련 고르기: 1~3초마다 고개를 홱 꺾거나(기울임/돌림), 다리 하나를 툭 들었다 놓음</summary>
        private void UpdateTwitch(float now)
        {
            if (now < _nextTwitch) return;
            _nextTwitch = now + Random.Range(0.9f, 3.2f);
            _twStart = now;
            _twEnd = now + Random.Range(0.25f, 0.75f);
            float side = Random.value < 0.5f ? -1f : 1f;
            _twHead = new Vector3(Random.Range(-14f, 10f), Random.Range(-25f, 25f), side * Random.Range(25f, 55f));
            _twJaw = Random.Range(4f, 18f);
            _twLimb = Random.value < 0.45f ? Random.Range(0, 4) : -1;
        }

        /// <summary>경련 세기 0..1: 순식간에 꺾였다가(0.06초) 잠시 뒤 풀림</summary>
        private float TwitchK(float now)
        {
            if (now < _twStart || now > _twEnd) return 0f;
            return Mathf.Clamp01(Mathf.Min((now - _twStart) / 0.06f, (_twEnd - now) / 0.15f));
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
            _speed = Mathf.Lerp(_speed, v, 1f - Mathf.Exp(-14f * dt));   // 멈칫하는 순간이 잘 보이게 빨리 따라감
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
            bool stunned = stunNormalizedTimer > 0f;
            if (!stunned) UpdateTwitch(now);
            float tw = stunned ? 0f : TwitchK(now);

            // ---------------- 걸음 주기 (몸이 나아간 거리만큼)
            _phase += vs / Stride * Mathf.PI * 2f * dt;
            float moving = grabbing ? 0f : Mathf.Clamp01(vs / 0.4f);
            float fast = Mathf.Clamp01((vs - 2f) / 3f);
            float sn = Mathf.Sin(_phase);
            float roll = sn * (5f + 5f * fast) * moving;
            float breath = Mathf.Sin(now * Mathf.PI * 2f * 0.45f) * (1f - moving);

            // 몸통: 바닥 가까이 수평 (가슴이 바닥 쪽), 걸음마다 좌우로 비틀림
            Set(_hips, 88f, sn * 5f * moving, roll);
            Set(_spine, -2f - 2f * breath, -sn * 4f * moving, -roll * 0.5f);
            Set(_chest, -2f, -sn * 5f * moving, -roll * 0.3f);
            Vector3 hipsPos = SpiderHips + new Vector3(0f, Mathf.Abs(Mathf.Cos(_phase)) * 0.02f * moving + breath * 0.006f, 0f);

            // 고개: 들어서 대상을 봄 + 경련 (홱 꺾임)
            Vector3 headRot = new Vector3(-75f, 0f, -roll * 0.4f);
            PlayerControllerB vt = s != Roaming ? VisualTarget() : null;
            if (vt != null)
            {
                Vector3 to = _modelRoot.InverseTransformDirection(PlayerHead(vt) - _head.position);
                headRot.y = Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -60f, 60f);
                headRot.x -= Mathf.Clamp(Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -10f, 40f) * 0.5f;
            }
            headRot += _twHead * tw;
            Set(_jaw, 4f + _twJaw * tw);

            float sinceBite = now - _biteAt;
            float chomp = grabbing && sinceBite >= 0f && sinceBite < 0.35f ? Mathf.Sin(sinceBite / 0.35f * Mathf.PI) : 0f;
            if (grabbing)
            {
                // 앞몸을 쳐들고 다리를 움켜쥠, 물 때마다 고개를 처박음
                Set(_spine, -16f);
                Set(_chest, -12f + 6f * chomp);
                hipsPos.y += 0.03f;
                headRot.x = Mathf.Lerp(headRot.x, -25f, chomp);
                Set(_jaw, 10f + 22f * chomp + 6f * Mathf.Abs(Mathf.Sin(now * 7f)));
            }
            else if (s == Retreating && now - _stateChangedAt < 0.4f)
            {
                headRot.x -= 10f;                                     // 놓고 움찔 물러남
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
            float kHead = _snapPose ? 1f : 1f - Mathf.Exp(-(tw > 0f ? 35f : rate) * dt);   // 경련은 순식간에
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
            {
                if (IsLimbBone(kv.Key)) continue;
                float k = kv.Key == _neck || kv.Key == _head || kv.Key == _jaw ? kHead : k2;
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), k);
            }
            _hips.localPosition = Vector3.Lerp(_hips.localPosition, hipsPos, k2);

            // ---------------- 손발 디딜 곳 (거미 다리): 대각선 손발이 같이 움직임
            Vector3 fwd = _modelRoot.forward, right = _modelRoot.right, up = Vector3.up;
            float floor = transform.position.y;
            float travel = Stride * Stance * sc;
            float liftK = 0.7f + 0.6f * fast;

            Vector3 Plant(Transform joint, float side, float sideOff, float z0, float lift, float height, float ph, int limb)
            {
                float u = Mathf.Repeat(ph / (Mathf.PI * 2f), 1f);
                float z, l = 0f;
                if (moving < 0.05f)
                {
                    z = z0 * sc - travel * 0.5f;                       // 서 있을 때: 디딤 구간 가운데
                }
                else if (u < Stance)
                {
                    z = z0 * sc - travel * (u / Stance);              // 디딘 채로 (바닥에 고정된 것처럼) 뒤로
                }
                else
                {
                    float w = (u - Stance) / (1f - Stance);
                    z = z0 * sc - travel + travel * Mathf.SmoothStep(0f, 1f, w);
                    l = Mathf.Sin(w * Mathf.PI) * lift * sc * liftK; // 높이 들어 앞으로
                }
                if (limb == _twLimb) l += 0.15f * sc * tw;            // 경련: 다리 하나를 툭
                Vector3 b = joint.position;
                Vector3 p = new Vector3(b.x, 0f, b.z) + fwd * z + right * (side * sideOff * sc);
                p.y = floor + height * sc + l;
                return p;
            }

            float phA = _phase, phB = _phase + Mathf.PI;               // A: 왼손+오른발, B: 오른손+왼발
            Vector3 hL = Plant(_upArmL, -1f, HandSide, HandFwd, HandLift, 0.035f, phA, 0);
            Vector3 hR = Plant(_upArmR, 1f, HandSide, HandFwd, HandLift, 0.035f, phB, 1);
            Vector3 fL = Plant(_upLegL, -1f, FootSide, FootFwd, FootLift, 0.07f, phB, 2);
            Vector3 fR = Plant(_upLegR, 1f, FootSide, FootFwd, FootLift, 0.07f, phA, 3);

            if (grabbing)
            {
                PlayerControllerB g = _grabbed;
                Vector3 toMe = transform.position - g.transform.position;
                toMe.y = 0f;
                toMe = toMe.sqrMagnitude > 0.001f ? toMe.normalized : -fwd;
                Vector3 side = Vector3.Cross(Vector3.up, toMe);
                hR = g.transform.position + up * (0.1f * sc) + toMe * (0.07f * sc) + side * (0.04f * sc);   // 발목
                hL = g.transform.position + up * (0.32f * sc) + toMe * (0.09f * sc) - side * (0.05f * sc);  // 종아리
            }

            // 팔꿈치/무릎은 바깥 위로 (거미 다리)
            Vector3 poleArmL = _upArmL.position - right * (0.35f * sc) + up * (0.65f * sc) - fwd * (0.05f * sc);
            Vector3 poleArmR = _upArmR.position + right * (0.35f * sc) + up * (0.65f * sc) - fwd * (0.05f * sc);
            Vector3 poleLegL = _upLegL.position - right * (0.45f * sc) + up * (0.55f * sc) + fwd * (0.1f * sc);
            Vector3 poleLegR = _upLegR.position + right * (0.45f * sc) + up * (0.55f * sc) + fwd * (0.1f * sc);
            RigIK.Solve(_upArmL, _loArmL, _handL, hL, poleArmL, out Quaternion aL, out Quaternion bL);
            RigIK.Solve(_upArmR, _loArmR, _handR, hR, poleArmR, out Quaternion aR, out Quaternion bR);
            RigIK.Solve(_upLegL, _loLegL, _footL, fL, poleLegL, RigIK.RestKnee, out Quaternion cL, out Quaternion dL);
            RigIK.Solve(_upLegR, _loLegR, _footR, fR, poleLegR, RigIK.RestKnee, out Quaternion cR, out Quaternion dR);
            float ka = _snapPose ? 1f : 1f - Mathf.Exp(-(grabbing ? 24f : 20f + 10f * fast) * dt);
            Apply(_upArmL, aL, ka); Apply(_loArmL, bL, ka); Apply(_handL, Quaternion.Euler(HandRot(-1f)), ka);
            Apply(_upArmR, aR, ka); Apply(_loArmR, bR, ka); Apply(_handR, Quaternion.Euler(HandRot(1f)), ka);
            Apply(_upLegL, cL, ka); Apply(_loLegL, dL, ka); Apply(_footL, Quaternion.Euler(FootRot), ka);
            Apply(_upLegR, cR, ka); Apply(_loLegR, dR, ka); Apply(_footR, Quaternion.Euler(FootRot), ka);
            _snapPose = false;
        }

        /// <summary>손목: 손바닥이 바닥을 짚고 손가락이 앞/바깥을 향하게</summary>
        internal static Vector3 HandRot(float side) => new Vector3(-65f, 0f, side * 15f);
        /// <summary>발: 까치발 (발끝으로 디딤)</summary>
        internal static readonly Vector3 FootRot = new Vector3(50f, 0f, 0f);

        private bool IsLimbBone(Transform t) =>
            t == _upArmL || t == _loArmL || t == _handL || t == _upArmR || t == _loArmR || t == _handR ||
            t == _upLegL || t == _loLegL || t == _footL || t == _upLegR || t == _loLegR || t == _footR;

        private static void Apply(Transform bone, Quaternion target, float k)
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
