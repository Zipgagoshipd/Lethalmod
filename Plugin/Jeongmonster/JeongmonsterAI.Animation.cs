using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Jeongmonster
{
    /// <summary>
    /// 코드로 뼈를 움직이는 애니메이션 (Animator 컨트롤러 없이).
    /// 모든 뼈의 기본 회전이 0 이라서 각도는 모델 축 기준:
    ///   X 회전 + : 위로 뻗은 뼈(척추/머리)는 앞으로 숙임, 아래로 뻗은 뼈(팔/다리)는 뒤로 감
    ///   Y 회전 + : 오른쪽으로 돌림
    ///   Z 회전 + : 아래로 뻗은 뼈의 끝이 오른쪽(+X)으로
    /// 왼쪽(.L) 팔다리는 -X 쪽에 있다.
    /// </summary>
    public partial class JeongmonsterAI
    {
        private Transform _modelRoot, _hips, _spine, _chest, _neck, _head, _jaw;
        private Transform _clavL, _clavR, _upArmL, _upArmR, _loArmL, _loArmR, _handL, _handR;
        private Transform _upLegL, _upLegR, _loLegL, _loLegR, _footL, _footR;
        private Transform _itemHold, _carryPoint;
        private Vector3 _hipsBasePos;
        private readonly Dictionary<Transform, Vector3> _pose = new Dictionary<Transform, Vector3>();

        private Vector3 _lastPos;
        private float _speed, _phase;
        private float _flinch;
        private float _deathTime;
        private float _twitchUntil, _nextTwitch;
        private Vector3 _twitch;

        private float Scale => _modelRoot != null ? Mathf.Max(0.1f, _modelRoot.localScale.x) : 1f;

        private void FindRig()
        {
            _modelRoot = transform.Find("ModelRoot");
            Transform B(string n) => FindDeep(_modelRoot, n);
            _hips = B("Hips"); _spine = B("Spine"); _chest = B("Chest"); _neck = B("Neck"); _head = B("Head"); _jaw = B("Jaw");
            _clavL = B("Clavicle.L"); _clavR = B("Clavicle.R");
            _upArmL = B("UpperArm.L"); _upArmR = B("UpperArm.R");
            _loArmL = B("LowerArm.L"); _loArmR = B("LowerArm.R");
            _handL = B("Hand.L"); _handR = B("Hand.R");
            _upLegL = B("UpperLeg.L"); _upLegR = B("UpperLeg.R");
            _loLegL = B("LowerLeg.L"); _loLegR = B("LowerLeg.R");
            _footL = B("Foot.L"); _footR = B("Foot.R");
            _itemHold = B("ItemHold");
            _carryPoint = B("CarryPoint");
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

        /// <summary>대상 쪽을 보도록 목/머리 각도 계산 (모델 기준 yaw, pitch[+ = 아래])</summary>
        private Vector2 LookAngles(Vector3 worldTarget, float bodyLean)
        {
            Vector3 from = _head.position + _head.up * 0.08f * Scale;
            Vector3 d = _modelRoot.InverseTransformDirection(worldTarget - from);
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg - bodyLean;
            return new Vector2(Mathf.Clamp(yaw, -85f, 85f), Mathf.Clamp(pitch, -45f, 75f));
        }

        private PlayerControllerB _visualTarget;
        private float _nextVisualTargetPick;

        /// <summary>
        /// 고개를 돌릴 대상. 호스트는 실제 targetPlayer 를 알지만 다른 클라이언트는 모르므로
        /// 앞쪽에서 가장 가까운 플레이어로 대신한다 (몸 방향은 호스트에서 동기화되므로 거의 같다).
        /// </summary>
        private PlayerControllerB VisualTarget()
        {
            if (targetPlayer != null) return targetPlayer;
            if (Time.time >= _nextVisualTargetPick && StartOfRound.Instance != null)
            {
                _nextVisualTargetPick = Time.time + 0.5f;
                _visualTarget = null;
                float best = 30f;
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

        private static Vector3 PlayerHead(PlayerControllerB p) =>
            p.gameplayCamera != null ? p.gameplayCamera.transform.position : p.transform.position + Vector3.up * 1.8f;

        private void Animate(float dt)
        {
            if (_modelRoot == null || dt <= 0f) return;
            float now = Time.time;

            // 이동 속도 (네트워크 보간 포함, 모든 클라이언트에서 위치 변화로 계산)
            Vector3 delta = transform.position - _lastPos;
            _lastPos = transform.position;
            delta.y = 0f;
            float v = delta.magnitude / dt;
            if (v > 40f) v = 0f; // 순간이동
            _speed = Mathf.Lerp(_speed, v, 1f - Mathf.Exp(-8f * dt));
            float vs = _speed / Scale;
            if (_flinch > 0f) _flinch -= dt;

            _pose.Clear();
            Vector3 hipsOffset = Vector3.zero;
            float rate = 14f;

            if (isEnemyDead)
            {
                AnimateDeath(dt);
                return;
            }
            _modelRoot.localRotation = Quaternion.Slerp(_modelRoot.localRotation, Quaternion.identity, 1f - Mathf.Exp(-10f * dt));
            _modelRoot.localPosition = Vector3.Lerp(_modelRoot.localPosition, Vector3.zero, 1f - Mathf.Exp(-10f * dt));

            int s = currentBehaviourStateIndex;
            bool running = s == Rushing || s == Hunting;
            bool carrying = _carryActive;
            bool eating = _eatItem != null || s == EatingScrap || s == EatingMonster || _eatPrey != null;

            // ---------------- 걷기/뛰기 사이클
            float stride = running ? 1.9f : 1.15f;
            _phase += vs / stride * Mathf.PI * 2f * dt;
            float walk = Mathf.Clamp01(vs / (running ? 3f : 1.2f));
            float sn = Mathf.Sin(_phase), cs = Mathf.Cos(_phase);
            float legAmp = (running ? 48f : 26f) * walk;
            float kneeAmp = (running ? 75f : 38f) * walk;
            Set(_upLegL, -sn * legAmp);
            Set(_upLegR, sn * legAmp);
            Set(_loLegL, kneeAmp * Mathf.Max(0f, Mathf.Sin(_phase + 1.25f)));
            Set(_loLegR, kneeAmp * Mathf.Max(0f, Mathf.Sin(_phase + Mathf.PI + 1.25f)));
            Set(_footL, sn * 10f * walk);
            Set(_footR, -sn * 10f * walk);
            hipsOffset.y = -Mathf.Abs(cs) * (running ? 0.05f : 0.025f) * walk;

            float armAmp = (running ? 55f : 22f) * walk;
            float lean = running ? 20f : 3f + 3f * walk;
            Set(_upArmL, sn * armAmp, 0f, -5f);
            Set(_upArmR, -sn * armAmp, 0f, 5f);
            Set(_loArmL, -(running ? 70f : 14f) - 10f * walk);
            Set(_loArmR, -(running ? 70f : 14f) - 10f * walk);
            Set(_spine, lean * 0.5f, sn * 4f * walk);
            Set(_chest, lean * 0.5f, -sn * 6f * walk);
            Set(_jaw, 0f);

            // 고개: 기본은 갸웃 + 두리번 + 가끔 경련
            if (now >= _nextTwitch)
            {
                _twitch = new Vector3(Random.Range(-15f, 15f), Random.Range(-45f, 45f), Random.Range(-25f, 25f));
                _twitchUntil = now + Random.Range(0.12f, 0.3f);
                _nextTwitch = now + Random.Range(1.5f, 5f);
            }
            Vector3 headRot = new Vector3(4f + Mathf.Sin(now * 0.9f) * 5f, Mathf.Sin(now * 0.55f) * 25f, 14f + Mathf.Sin(now * 0.7f) * 6f);
            if (now < _twitchUntil) headRot += _twitch;

            Vector3? lookPos = null;
            if (s == Staring || s == Stalking || s == Rushing)
            {
                PlayerControllerB vt = VisualTarget();
                if (vt != null) lookPos = PlayerHead(vt);
            }
            else if (s == Hunting)
            {
                EnemyAI vp = VisualPrey();
                if (vp != null) lookPos = vp.transform.position + Vector3.up * 0.7f;
            }

            if (s == Staring)
            {
                // 그 자리에 멈춰서 고개를 크게 꺾고 빤히 쳐다봄, 손끝이 떨림
                headRot = new Vector3(0f, 0f, 28f);
                Set(_jaw, 6f + Mathf.Sin(now * 2f) * 2f);
                Set(_upArmL, Mathf.Sin(now * 31f) * 2f, 0f, -6f);
                Set(_upArmR, Mathf.Sin(now * 27f) * 2f, 0f, 6f);
                Set(_spine, 5f);
                Set(_chest, 4f);
                rate = 6f;
            }
            else if (s == Stalking)
            {
                // 천천히 걸어오며 두 팔을 앞으로 뻗음
                Set(_upArmL, -62f + sn * 6f * walk, 0f, 8f);
                Set(_upArmR, -62f - sn * 6f * walk, 0f, -8f);
                Set(_loArmL, -12f);
                Set(_loArmR, -12f);
                Set(_handL, 10f);
                Set(_handR, 10f);
                headRot = new Vector3(0f, 0f, 18f + Mathf.Sin(now * 1.3f) * 4f);
                Set(_jaw, 4f);
            }
            else if (s == Rushing || s == Hunting)
            {
                // 비명을 지르며 고개를 마구 흔들고 달려옴
                headRot = new Vector3(Mathf.Sin(now * 29f) * 10f, Mathf.Sin(now * 37f) * 14f, Mathf.Sin(now * 23f) * 18f);
                Set(_jaw, 22f + Mathf.Sin(now * 19f) * 6f);
                rate = 22f;
            }

            if (lookPos.HasValue)
            {
                Vector2 la = LookAngles(lookPos.Value, lean);
                headRot.x += la.y;
                headRot.y = headRot.y * 0.2f + la.x;
            }

            if (eating) AnimateEatScrap(now, ref headRot, ref rate);
            if (carrying) AnimateCarry(now, ref headRot, ref hipsOffset, ref rate);
            if (s == GivingBirth) AnimateBirth(now, ref headRot, ref hipsOffset, ref rate);
            if (s == Newborn) AnimateNewborn(now, ref headRot, ref rate);

            if (_flinch > 0f)
            {
                headRot.x -= 25f * (_flinch / 0.35f);
                if (_pose.TryGetValue(_spine, out Vector3 sp)) _pose[_spine] = sp + new Vector3(-12f * (_flinch / 0.35f), 0f, 0f);
            }

            // 기절: 그대로 굳어서 덜덜 떨림
            if (stunNormalizedTimer > 0f)
            {
                headRot += new Vector3(Random.Range(-4f, 4f), Random.Range(-4f, 4f), Random.Range(-6f, 6f));
                rate = 40f;
            }

            Set(_neck, headRot.x * 0.35f, headRot.y * 0.4f, headRot.z * 0.3f);
            Set(_head, headRot.x * 0.65f, headRot.y * 0.6f, headRot.z * 0.7f);

            float k = 1f - Mathf.Exp(-rate * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), k);
            _hips.localPosition = Vector3.Lerp(_hips.localPosition, _hipsBasePos + hipsOffset, k);
        }

        /// <summary>
        /// 출산: 똥 싸듯 깊게 쪼그려 앉아 손을 무릎에 얹고 힘을 줌(점점 심하게 떨림) → 뿅 하고 새끼가 나옴 → 일어섬.
        /// 쪼그림 각도는 발이 바닥에 붙어 있도록 다리 길이로 계산한 값 (허벅지 -80, 무릎 133.6, 발목 -53.6, 골반 -0.437).
        /// </summary>
        private void AnimateBirth(float now, ref Vector3 headRot, ref Vector3 hipsOffset, ref float rate)
        {
            float t = now - _birthStart;
            float down = Mathf.Clamp01(t / 0.6f);
            float up = Mathf.Clamp01((t - (BirthPop + 0.35f)) / (BirthEnd - BirthPop - 0.35f));
            float sq = Mathf.SmoothStep(0f, 1f, down) * (1f - Mathf.SmoothStep(0f, 1f, up));
            float strain = t < BirthPop ? Mathf.Clamp01(t / BirthPop) : Mathf.Max(0f, 1f - (t - BirthPop) * 3f);
            float shake = strain * strain;
            Set(_upLegL, -80f * sq, 0f, -12f * sq);
            Set(_upLegR, -80f * sq, 0f, 12f * sq);
            Set(_loLegL, 133.6f * sq);
            Set(_loLegR, 133.6f * sq);
            Set(_footL, -53.6f * sq);
            Set(_footR, -53.6f * sq);
            bool pop = t >= BirthPop && t < BirthPop + 0.18f;
            hipsOffset = new Vector3(0f, -0.437f * sq + (pop ? 0.04f : 0f), 0f);
            float tremble = Random.Range(-1f, 1f) * 5f * shake;
            Set(_spine, 26f * sq + tremble, 0f, Random.Range(-1f, 1f) * 3f * shake);
            Set(_chest, 12f * sq - (pop ? 10f : 0f));
            Set(_upArmL, -28f * sq, 0f, 14f * sq);
            Set(_upArmR, -28f * sq, 0f, -14f * sq);
            Set(_loArmL, -25f * sq);
            Set(_loArmR, -25f * sq);
            Set(_handL, 0f);
            Set(_handR, 0f);
            headRot = new Vector3(-14f * sq + Random.Range(-1f, 1f) * 6f * shake, Random.Range(-1f, 1f) * 8f * shake,
                                  10f + Random.Range(-1f, 1f) * 8f * shake);
            Set(_jaw, pop || (t > BirthPop && t < BirthPop + 0.6f) ? 28f : 0f); // 힘줄 땐 이를 악물고, 나올 때 입을 쩍
            rate = 14f;
        }

        /// <summary>새끼: 자라는 동안 경련하듯 팔다리와 고개를 마구 떨고 울부짖음 (자랄수록 잦아듦)</summary>
        private void AnimateNewborn(float now, ref Vector3 headRot, ref float rate)
        {
            float amp = 1f - 0.6f * GrowK;
            if (now >= _nextTwitch)
            {
                _twitch = new Vector3(Random.Range(-25f, 25f), Random.Range(-50f, 50f), Random.Range(-35f, 35f)) * amp;
                _twitchUntil = now + 0.2f;
                _nextTwitch = now + Random.Range(0.08f, 0.2f);
            }
            headRot = _twitch;
            Set(_upArmL, Mathf.Sin(now * 17f) * 35f * amp - 20f, 0f, -20f * amp);
            Set(_upArmR, Mathf.Sin(now * 19f + 1f) * 35f * amp - 20f, 0f, 20f * amp);
            Set(_loArmL, -40f * amp);
            Set(_loArmR, -40f * amp);
            Set(_upLegL, -15f * amp);
            Set(_upLegR, -10f * amp);
            Set(_loLegL, 25f * amp);
            Set(_loLegR, 20f * amp);
            Set(_spine, Mathf.Sin(now * 13f) * 8f * amp);
            Set(_jaw, 8f + Mathf.Abs(Mathf.Sin(now * 11f)) * 20f * amp);
            rate = 25f;
        }

        private void AnimateEatScrap(float now, ref Vector3 headRot, ref float rate)
        {
            // 두 손으로 폐품을 입에 가져가 우적우적 씹으면서, 빼앗긴 플레이어를 빤히 쳐다봄
            // (팔 각도는 손목이 입 앞에 오도록 계산한 값)
            float chew = Mathf.Max(0f, Mathf.Sin(now * 9f));
            float bob = Mathf.Sin(now * 9f) * 4f;
            Set(_upArmL, -50.7f + bob, 19.2f, -15.5f);
            Set(_upArmR, -55.1f + bob, -17.8f, 15.3f);
            Set(_loArmL, -108.8f, 39.4f, 0f);
            Set(_loArmR, -108.1f, -40.9f, 0f);
            Set(_handL, -10f);
            Set(_handR, -10f);
            Set(_spine, 6f);
            Set(_chest, 4f);
            Set(_jaw, 6f + chew * 18f);
            Set(_upLegL, 0f); Set(_upLegR, 0f); Set(_loLegL, 0f); Set(_loLegR, 0f);
            headRot = new Vector3(8f + chew * 4f, 0f, 10f);
            if (_eatVictim != null)
            {
                Vector2 la = LookAngles(PlayerHead(_eatVictim), 10f);
                headRot.x = Mathf.Lerp(headRot.x, la.y, 0.35f);
                headRot.y = la.x * 0.6f;
            }
            rate = 16f;
        }

        private void AnimateCarry(float now, ref Vector3 headRot, ref Vector3 hipsOffset, ref float rate)
        {
            float t = now - _carryStart;
            // 팔로 받쳐 안기 (팔뚝이 앞으로 수평이 되게 계산한 값). 허리를 숙이면 그만큼 팔을 들어 수평 유지.
            float lean = CarryLean(t);
            float comp = -(lean + 6f);
            Set(_upArmL, -45f + comp, -1.2f, -2.5f);
            Set(_upArmR, -42.2f + comp, 1.5f, 2.3f);
            Set(_loArmL, -16.5f, -5.5f, 0f);
            Set(_loArmR, -18.2f, 5.3f, 0f);
            Set(_handL, -20f);
            Set(_handR, -20f);
            Set(_upLegL, -6f); Set(_upLegR, 4f); Set(_loLegL, 12f); Set(_loLegR, 8f);
            Set(_spine, lean * 0.45f);
            Set(_chest, lean * 0.55f);
            hipsOffset.y = -0.03f;

            Vector3 target = carriedPlayer != null ? PlayerHead(carriedPlayer) : _carryPoint.position;
            Vector2 la = LookAngles(target, lean);

            if (t < CarryScream)
            {
                // 위에서 내려다보며 천천히 얼굴을 가까이 + 고개를 꺾음
                float k = Mathf.Clamp01(t / CarryScream);
                headRot = new Vector3(la.y + 8f * k, la.x, 22f + 10f * k);
                Set(_jaw, 4f + 8f * k);
                rate = 5f;
            }
            else if (t < CarryBite1 - 0.3f)
            {
                // 얼굴 앞에서 비명: 입을 크게 벌리고 고개를 마구 흔듦
                headRot = new Vector3(la.y + 4f + Mathf.Sin(now * 33f) * 8f, la.x + Mathf.Sin(now * 41f) * 10f, 15f + Mathf.Sin(now * 27f) * 14f);
                Set(_jaw, 30f + Mathf.Sin(now * 21f) * 5f);
                rate = 25f;
            }
            else if (t < CarryKill)
            {
                // 물어뜯기: 머리를 들이밀며 턱을 크게 벌렸다 닫음
                float bt = (t - CarryBite1) / CarryBiteGap;
                float snap = Mathf.Abs(Mathf.Sin(bt * Mathf.PI));
                headRot = new Vector3(la.y + 8f + 10f * snap, la.x, 12f);
                Set(_jaw, 8f + 30f * snap);
                rate = 30f;
            }
            else
            {
                // 다 먹고 씹는 중
                float chew = Mathf.Max(0f, Mathf.Sin(now * 8f));
                headRot = new Vector3(10f + chew * 5f, Mathf.Sin(now * 0.8f) * 10f, 12f);
                Set(_jaw, 5f + chew * 16f);
                float lower = Mathf.Clamp01((t - CarryKill) / 1.2f);
                Set(_upArmL, Mathf.Lerp(-45f + comp, -12f, lower), 0f, -4f);
                Set(_upArmR, Mathf.Lerp(-42.2f + comp, -12f, lower), 0f, 4f);
                Set(_loArmL, Mathf.Lerp(-16.5f, -10f, lower));
                Set(_loArmR, Mathf.Lerp(-18.2f, -10f, lower));
                rate = 8f;
            }
        }

        /// <summary>안기 연출 중 상체를 숙이는 정도 (척추+가슴 합계, 도)</summary>
        private static float CarryLean(float t)
        {
            if (t < CarryScream) return -6f + 12f * Mathf.Clamp01(t / CarryScream);
            if (t < CarryBite1 - 0.3f) return 8f;
            if (t < CarryKill)
            {
                float snap = Mathf.Abs(Mathf.Sin((t - CarryBite1) / CarryBiteGap * Mathf.PI));
                return 22f + 14f * snap;
            }
            return Mathf.Lerp(10f, 0f, Mathf.Clamp01((t - CarryKill) / 1.2f));
        }

        private void AnimateDeath(float dt)
        {
            // 뒤로 쓰러짐
            _deathTime += dt;
            float k = Mathf.Clamp01(_deathTime / 0.55f);
            k = k * k;
            _modelRoot.localRotation = Quaternion.Euler(-84f * k, 0f, 0f);
            _modelRoot.localPosition = new Vector3(0f, 0.17f * k * Scale, 0f);
            Set(_upArmL, -40f, 0f, -70f);
            Set(_upArmR, -30f, 0f, 75f);
            Set(_loArmL, -30f);
            Set(_loArmR, -50f);
            Set(_upLegL, -20f, 0f, -8f);
            Set(_upLegR, -8f, 0f, 10f);
            Set(_loLegL, 35f);
            Set(_loLegR, 15f);
            Set(_neck, -10f, 0f, 10f);
            Set(_head, -15f, 25f, 20f);
            Set(_jaw, 26f);
            float r = 1f - Mathf.Exp(-12f * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), r);
        }
    }
}
