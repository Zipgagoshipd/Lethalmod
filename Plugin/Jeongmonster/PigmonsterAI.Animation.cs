using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Jeongmonster
{
    /// <summary>
    /// Pigmonster 애니메이션 (코드로 뼈를 움직임, 다른 괴물과 같은 뼈 구조/축 규칙).
    ///  - 걷기: 보폭이 짧고, 디딘 발 쪽으로 몸이 크게 기우는 뒤뚱 걸음
    ///  - 돌진 예고: 몸을 뒤로 젖히고 두 팔을 벌려 든 채 오른발로 바닥을 긁음 (콧김 소리)
    ///  - 돌진: 상체를 앞으로 숙이고 팔을 뒤로 젖혀 뛰어옴
    ///  - 헐떡임: 무릎을 손으로 짚고 숨을 몰아쉼 (손은 RigIK 로 무릎에)
    ///  - 먹기: 허리를 숙여 바닥의 폐품을 집고(손 IK), 일어서서 입에 넣고 우적우적 씹음
    ///  - 죽음: 뒤로 쿵 쓰러짐
    /// </summary>
    public partial class PigmonsterAI
    {
        private Transform _modelRoot, _hips, _spine, _chest, _neck, _head, _jaw;
        private Transform _upArmL, _upArmR, _loArmL, _loArmR, _handL, _handR;
        private Transform _upLegL, _upLegR, _loLegL, _loLegR, _footL, _footR;
        private Transform _itemHold;
        private Vector3 _hipsBasePos;
        private readonly Dictionary<Transform, Vector3> _pose = new Dictionary<Transform, Vector3>();

        private float _baseScale = 1f, _sizeK = 1f;
        private Vector3 _lastPos;
        private float _speed, _phase;
        private float _flinch;
        private float _deathTime;
        private float _burpAt = -100f;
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
            _itemHold = B("ItemHold");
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

        /// <summary>쳐다볼 대상. 오너는 실제 targetPlayer, 다른 클라이언트는 앞쪽의 가장 가까운 플레이어로 대신.</summary>
        private PlayerControllerB VisualTarget()
        {
            if (targetPlayer != null) return targetPlayer;
            if (Time.time >= _nextVisualTargetPick && StartOfRound.Instance != null)
            {
                _nextVisualTargetPick = Time.time + 0.4f;
                _visualTarget = null;
                float best = Cfg.PigSightRange.Value;
                foreach (PlayerControllerB p in StartOfRound.Instance.allPlayerScripts)
                {
                    if (p == null || !p.isPlayerControlled || p.isPlayerDead) continue;
                    Vector3 d = p.transform.position - transform.position;
                    float dist = d.magnitude;
                    if (dist < best && dist > 0.01f && Vector3.Dot(transform.forward, d / dist) > 0.3f)
                    {
                        best = dist;
                        _visualTarget = p;
                    }
                }
            }
            return _visualTarget;
        }

        /// <summary>입 앞 (손에 든 폐품을 가져다 대는 곳)</summary>
        private Vector3 MouthPoint() => _head.TransformPoint(new Vector3(0f, -0.045f, 0.11f));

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
            float vs = _speed / Scale;

            _pose.Clear();
            if (isEnemyDead)
            {
                AnimateDeath(dt);
                return;
            }
            _modelRoot.localRotation = Quaternion.Slerp(_modelRoot.localRotation, Quaternion.identity, 1f - Mathf.Exp(-10f * dt));
            _modelRoot.localPosition = Vector3.Lerp(_modelRoot.localPosition, Vector3.zero, 1f - Mathf.Exp(-10f * dt));

            int s = currentBehaviourStateIndex;
            float st = now - _stateChangedAt;
            bool windup = s == Charging && st < Windup;
            bool rushing = s == Charging && !windup;
            float rate = 12f;
            Vector3 hipsOffset = Vector3.zero;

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
            float sway = sn * (rushing ? 4f : 8f) * walk;         // 디딘 발 쪽으로 몸이 기울어짐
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
            bool talking = creatureVoice != null && creatureVoice.isPlaying;
            Set(_jaw, 3f + (talking ? Mathf.Abs(Mathf.Sin(now * 8f)) * 7f : 0f));

            Vector3 headRot = new Vector3(3f + Mathf.Sin(now * 0.7f) * 3f, Mathf.Sin(now * 0.45f) * 15f, sway * 0.4f);
            PlayerControllerB vt = s == Chasing || s == Charging || s == Recovering ? VisualTarget() : null;
            if (vt != null)
            {
                Vector2 la = LookAngles(PlayerHead(vt));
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
                headRot.x += 12f * k;                 // 고개를 숙이고 노려봄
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
                tL = _loLegL.position + transform.forward * (0.07f * sc) + Vector3.up * (0.04f * sc);
                tR = _loLegR.position + transform.forward * (0.07f * sc) + Vector3.up * (0.04f * sc);
                rate = 10f;
            }
            else if (_eatItem != null || s == Eating)
            {
                float t = _eatItem != null ? now - _eatStart : st;
                ikR = true;
                if (t < PickupAt + 0.25f)
                {
                    // 허리를 숙이고 오른손을 바닥의 폐품으로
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
                    Vector3 itemPos = _eatItem != null && !_eatAttached
                        ? _eatItem.transform.position
                        : transform.position + transform.forward * (0.45f * sc);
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
                    tR = MouthPoint() + transform.forward * (0.06f * sc) - Vector3.up * (0.05f * sc) +
                         Vector3.up * (Mathf.Sin(now * 9f) * 0.012f * sc);
                    ikK = Mathf.Lerp(0.1f, 1f, Mathf.Clamp01((t - PickupAt - 0.25f) / 0.35f));
                    ikL = true;
                    tL = _spine.position + transform.forward * (0.26f * sc) + Vector3.up * (0.05f * sc) - transform.right * (0.06f * sc);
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
                if (_pose.TryGetValue(_spine, out Vector3 sp)) _pose[_spine] = sp + new Vector3(-10f * (_flinch / 0.35f), 0f, 0f);
            }

            // 기절: 그대로 굳어서 덜덜 떨림
            if (stunNormalizedTimer > 0f)
            {
                headRot += new Vector3(Random.Range(-4f, 4f), Random.Range(-4f, 4f), Random.Range(-6f, 6f));
                rate = 40f;
                ikL = ikR = false;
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

            // ---------------- 팔: 정해 둔 자세 + (필요하면) 손 위치 IK
            Quaternion ulL = Posed(_upArmL), llL = Posed(_loArmL), ulR = Posed(_upArmR), llR = Posed(_loArmR);
            if (ikK > 0.001f)
            {
                Vector3 back = -transform.forward * (0.35f * sc), down = Vector3.down * (0.2f * sc);
                if (ikL)
                {
                    Vector3 pole = _upArmL.position - transform.right * (0.45f * sc) + back + down;
                    RigIK.Solve(_upArmL, _loArmL, _handL, tL, pole, out Quaternion a, out Quaternion b);
                    ulL = Quaternion.Slerp(ulL, a, ikK);
                    llL = Quaternion.Slerp(llL, b, ikK);
                }
                if (ikR)
                {
                    Vector3 pole = _upArmR.position + transform.right * (0.45f * sc) + back + down;
                    RigIK.Solve(_upArmR, _loArmR, _handR, tR, pole, out Quaternion a, out Quaternion b);
                    ulR = Quaternion.Slerp(ulR, a, ikK);
                    llR = Quaternion.Slerp(llR, b, ikK);
                }
            }
            float ka = 1f - Mathf.Exp(-(ikK > 0.001f ? 16f : rate) * dt);
            Apply(_upArmL, ulL, ka); Apply(_loArmL, llL, ka); Apply(_handL, Posed(_handL), ka);
            Apply(_upArmR, ulR, ka); Apply(_loArmR, llR, ka); Apply(_handR, Posed(_handR), ka);
        }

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
            return new Vector2(Mathf.Clamp(yaw, -80f, 80f), Mathf.Clamp(pitch, -40f, 55f));
        }

        /// <summary>뒤로 쿵 쓰러짐 (무거워서 처음엔 천천히, 마지막에 빠르게)</summary>
        private void AnimateDeath(float dt)
        {
            _deathTime += dt;
            float k = Mathf.Clamp01(_deathTime / 0.8f);
            k = k * k * k;
            _modelRoot.localRotation = Quaternion.Euler(-82f * k, 0f, 0f);
            _modelRoot.localPosition = new Vector3(0f, 0.2f * k * Scale, 0f);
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
            float r = 1f - Mathf.Exp(-10f * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), r);
        }
    }
}
