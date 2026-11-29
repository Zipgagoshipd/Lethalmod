using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Jeongmonster
{
    /// <summary>
    /// Yangmonster 애니메이션 (코드로 뼈를 움직임, Jeongmonster 와 같은 뼈 구조/축 규칙).
    ///  - 걷기: 왼손에 활을 늘어뜨리고 걸음
    ///  - 쏘기: 몸을 옆으로 틀고, 왼팔을 과녁 쪽으로 뻗어 활을 세우고, 오른손으로 시위를 턱까지 당겼다가 놓음
    ///    (팔은 RigIK 로 손 위치를 정해서 계산)
    ///  - 죽음: 뒤로 쓰러짐, 손의 활은 사라지고(진짜 활 아이템이 떨어짐)
    /// </summary>
    public partial class YangmonsterAI
    {
        private Transform _modelRoot, _hips, _spine, _chest, _neck, _head, _jaw;
        private Transform _upArmL, _upArmR, _loArmL, _loArmR, _handL, _handR;
        private Transform _upLegL, _upLegR, _loLegL, _loLegR, _footL, _footR;
        private Transform _bow, _bowModel, _stringTop, _stringBottom, _nocked;
        private Vector3 _hipsBasePos;
        private readonly Dictionary<Transform, Vector3> _pose = new Dictionary<Transform, Vector3>();

        private float _fullScale = 1f;
        private Vector3 _lastPos;
        private float _speed, _phase;
        private float _aim;                 // 0 = 걷는 자세, 1 = 쏘는 자세
        private Vector3 _aimDir = Vector3.forward;
        private float _releaseTime = -100f;
        private float _deathTime;
        private bool _bowVisible = true;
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

            _bow = transform.Find(YangmonsterPrefab.BowName);
            _bowModel = _bow != null ? _bow.Find("Model") : null;
            _stringTop = _bowModel != null ? _bowModel.Find("StringTop") : null;
            _stringBottom = _bowModel != null ? _bowModel.Find("StringBottom") : null;
            _nocked = transform.Find(YangmonsterPrefab.NockedArrowName);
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

        private static Vector3 PlayerChest(PlayerControllerB p) =>
            p.gameplayCamera != null ? p.gameplayCamera.transform.position + Vector3.down * 0.5f : p.transform.position + Vector3.up * 1.4f;

        /// <summary>조준 대상. 오너는 실제 targetPlayer, 다른 클라이언트는 앞쪽의 가장 가까운 플레이어로 대신.</summary>
        private PlayerControllerB VisualTarget()
        {
            if (targetPlayer != null) return targetPlayer;
            if (Time.time >= _nextVisualTargetPick && StartOfRound.Instance != null)
            {
                _nextVisualTargetPick = Time.time + 0.4f;
                _visualTarget = null;
                float best = Cfg.YangShootRange.Value + 8f;
                foreach (PlayerControllerB p in StartOfRound.Instance.allPlayerScripts)
                {
                    if (p == null || !p.isPlayerControlled || p.isPlayerDead) continue;
                    Vector3 d = p.transform.position - transform.position;
                    float dist = d.magnitude;
                    if (dist < best && dist > 0.01f && Vector3.Dot(transform.forward, d / dist) > 0.5f)
                    {
                        best = dist;
                        _visualTarget = p;
                    }
                }
            }
            return _visualTarget;
        }

        /// <summary>화살이 나가는 곳 (활 손잡이 바로 앞)</summary>
        internal Vector3 ArrowOrigin()
        {
            Vector3 grip = _bow != null ? _bow.position : eye.position;
            return grip + _aimDir * (0.25f * Scale);
        }

        internal void SetBowVisible(bool visible)
        {
            _bowVisible = visible;
            if (_bow != null) _bow.gameObject.SetActive(visible);
            if (_nocked != null && !visible) _nocked.gameObject.SetActive(false);
        }

        /// <summary>시위 당김 정도 0..1</summary>
        private float DrawK(float now)
        {
            if (currentBehaviourStateIndex != Shooting || stunNormalizedTimer > 0f || isEnemyDead) return 0f;
            float t = (now - _drawStart) / DrawTime;
            return t <= 0f ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
        }

        public void LateUpdate()
        {
            Animate(Time.deltaTime);
            UpdateBowVisual();
        }

        // ================================================================ 몸

        private void Animate(float dt)
        {
            if (_modelRoot == null || dt <= 0f) return;
            float now = Time.time;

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

            bool shooting = currentBehaviourStateIndex == Shooting && stunNormalizedTimer <= 0f;
            _aim = Mathf.MoveTowards(_aim, shooting ? 1f : 0f, dt / 0.3f);

            // 조준 방향 (부드럽게)
            Vector3 wantDir = transform.forward;
            PlayerControllerB vt = currentBehaviourStateIndex != Roaming ? VisualTarget() : null;
            Vector3 chestPos = (_upArmL.position + _upArmR.position) * 0.5f;
            if (vt != null)
            {
                Vector3 d = PlayerChest(vt) - chestPos;
                if (d.sqrMagnitude > 0.01f) wantDir = d.normalized;
            }
            _aimDir = Vector3.Slerp(_aimDir, wantDir, 1f - Mathf.Exp(-10f * dt));

            // ---------------- 다리: 걷기 / 쏠 때는 다리를 벌리고 버팀
            float stride = 1.15f;
            _phase += vs / stride * Mathf.PI * 2f * dt;
            float walk = Mathf.Clamp01(vs / 1.2f);
            float sn = Mathf.Sin(_phase);
            float legAmp = 26f * walk, kneeAmp = 38f * walk;
            float st = _aim * (1f - walk);
            Set(_upLegL, -sn * legAmp - 4f * st, 0f, -7f * st);
            Set(_upLegR, sn * legAmp - 4f * st, 0f, 7f * st);
            Set(_loLegL, kneeAmp * Mathf.Max(0f, Mathf.Sin(_phase + 1.25f)) + 8f * st);
            Set(_loLegR, kneeAmp * Mathf.Max(0f, Mathf.Sin(_phase + Mathf.PI + 1.25f)) + 8f * st);
            Set(_footL, sn * 10f * walk - 4f * st);
            Set(_footR, -sn * 10f * walk - 4f * st);
            Vector3 hipsOffset = new Vector3(0f, -Mathf.Abs(Mathf.Cos(_phase)) * 0.025f * walk - 0.02f * st, 0f);

            // ---------------- 몸통: 쏠 때는 왼쪽 어깨가 과녁 쪽으로 가게 비틀기
            float twist = 34f * _aim;
            Set(_spine, 2f + 2f * walk, twist * 0.45f + Mathf.Sin(_phase) * 3f * walk);
            Set(_chest, 1f, twist * 0.55f - Mathf.Sin(_phase) * 5f * walk);
            Set(_jaw, 3f + Mathf.Abs(Mathf.Sin(now * 7f)) * 5f * (creatureVoice != null && creatureVoice.isPlaying ? 1f : 0f));

            // ---------------- 고개
            Vector3 headRot = new Vector3(2f + Mathf.Sin(now * 0.8f) * 3f, Mathf.Sin(now * 0.5f) * 18f * (1f - _aim), 4f);
            if (vt != null)
            {
                Vector2 la = LookAngles(vt.gameplayCamera != null ? vt.gameplayCamera.transform.position : PlayerChest(vt));
                headRot.x = Mathf.Lerp(headRot.x, la.y, 0.85f);
                headRot.y = la.x - twist;
                headRot.z = Mathf.Lerp(4f, 12f, _aim); // 조준할 때 고개를 살짝 기울임
            }
            if (stunNormalizedTimer > 0f)
                headRot += new Vector3(Random.Range(-4f, 4f), Random.Range(-4f, 4f), Random.Range(-6f, 6f));
            Set(_neck, headRot.x * 0.35f, headRot.y * 0.4f, headRot.z * 0.3f);
            Set(_head, headRot.x * 0.65f, headRot.y * 0.6f, headRot.z * 0.7f);

            // ---------------- 팔 (걷는 자세 목표)
            float armAmp = 20f * walk;
            Set(_upArmL, -8f + sn * 6f * walk, 0f, -9f);
            Set(_loArmL, -24f);
            Set(_handL, 0f);
            Set(_upArmR, -sn * armAmp, 0f, 6f);
            Set(_loArmR, -16f - 10f * walk);
            Set(_handR, 0f);

            float rate = stunNormalizedTimer > 0f ? 40f : 14f;
            float k = 1f - Mathf.Exp(-rate * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
            {
                if (IsArmBone(kv.Key)) continue;
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), k);
            }
            _hips.localPosition = Vector3.Lerp(_hips.localPosition, _hipsBasePos + hipsOffset, k);

            // ---------------- 팔: 걷는 자세와 활 쏘는 자세(IK)를 섞음
            Quaternion ulL = Quaternion.Euler(_pose[_upArmL]), llL = Quaternion.Euler(_pose[_loArmL]);
            Quaternion ulR = Quaternion.Euler(_pose[_upArmR]), llR = Quaternion.Euler(_pose[_loArmR]);
            if (_aim > 0.001f) SolveArcheryArms(now, ref ulL, ref llL, ref ulR, ref llR);
            float ka = 1f - Mathf.Exp(-(shooting ? 22f : 14f) * dt);
            Apply(_upArmL, ulL, ka); Apply(_loArmL, llL, ka); Apply(_handL, Quaternion.Euler(_pose[_handL]), ka);
            Apply(_upArmR, ulR, ka); Apply(_loArmR, llR, ka); Apply(_handR, Quaternion.Euler(_pose[_handR]), ka);
        }

        private bool IsArmBone(Transform t) =>
            t == _upArmL || t == _loArmL || t == _handL || t == _upArmR || t == _loArmR || t == _handR;

        private static void Apply(Transform bone, Quaternion target, float k)
        {
            if (bone != null) bone.localRotation = Quaternion.Slerp(bone.localRotation, target, k);
        }

        /// <summary>
        /// 활 쏘는 팔: 오른손(시위)은 턱 옆 "앵커"까지 당기고, 왼손(활)은 앵커에서 조준 방향으로 팔이 거의 펴지는 곳.
        /// 그러면 앵커 -> 활 손 선이 곧 화살 방향이 된다.
        /// </summary>
        private void SolveArcheryArms(float now, ref Quaternion ulL, ref Quaternion llL, ref Quaternion ulR, ref Quaternion llR)
        {
            float s = Scale;
            Vector3 up = Vector3.up;
            Vector3 right = Vector3.Cross(up, _aimDir);
            if (right.sqrMagnitude < 1e-6f) right = transform.right;
            right.Normalize();

            Vector3 anchor = _head.position - up * (0.075f * s) + _aimDir * (0.05f * s) + right * (0.03f * s);
            Vector3 shoulderL = _upArmL.position;
            float reachL = (Vector3.Distance(_upArmL.position, _loArmL.position) + Vector3.Distance(_loArmL.position, _handL.position)) * 0.96f;
            Vector3 a = anchor - shoulderL;
            float ad = Vector3.Dot(a, _aimDir);
            float disc = ad * ad - a.sqrMagnitude + reachL * reachL;
            float l = disc > 0f ? -ad + Mathf.Sqrt(disc) : reachL * 0.9f;
            Vector3 bowHand = anchor + _aimDir * Mathf.Max(0.3f * s, l);

            // 오른손: 시위 위치 -> (당기면서) 앵커, 놓은 직후에는 뒤로 살짝 튕김
            Vector3 stringHand = bowHand - _aimDir * (BowMeshes.Depth - BowMeshes.Recurve) * 1.15f;
            Vector3 drawHand;
            float sinceRelease = now - _releaseTime;
            if (sinceRelease < 0.2f) drawHand = anchor - _aimDir * (0.09f * s) + right * (0.05f * s);
            else drawHand = Vector3.Lerp(stringHand, anchor, DrawK(now));

            Vector3 poleL = shoulderL - right * (0.4f * s) - up * (0.5f * s);
            Vector3 poleR = _upArmR.position + right * (0.5f * s) - _aimDir * (0.45f * s) + up * (0.12f * s);

            RigIK.Solve(_upArmL, _loArmL, _handL, bowHand, poleL, out Quaternion ikUL, out Quaternion ikLL);
            RigIK.Solve(_upArmR, _loArmR, _handR, drawHand, poleR, out Quaternion ikUR, out Quaternion ikLR);
            ulL = Quaternion.Slerp(ulL, ikUL, _aim);
            llL = Quaternion.Slerp(llL, ikLL, _aim);
            ulR = Quaternion.Slerp(ulR, ikUR, _aim);
            llR = Quaternion.Slerp(llR, ikLR, _aim);
        }

        /// <summary>대상 쪽을 보도록 목/머리 각도 (모델 기준 yaw, pitch[+ = 아래])</summary>
        private Vector2 LookAngles(Vector3 worldTarget)
        {
            Vector3 from = _head.position + _head.up * 0.08f * Scale;
            Vector3 d = _modelRoot.InverseTransformDirection(worldTarget - from);
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            return new Vector2(Mathf.Clamp(yaw, -85f, 85f), Mathf.Clamp(pitch, -45f, 60f));
        }

        private void AnimateDeath(float dt)
        {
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
            Set(_spine, 0f);
            Set(_chest, 0f);
            Set(_neck, -10f, 0f, 10f);
            Set(_head, -15f, 25f, 20f);
            Set(_jaw, 26f);
            float r = 1f - Mathf.Exp(-12f * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), r);
        }

        // ================================================================ 손의 활 / 시위 / 시위에 건 화살

        private void UpdateBowVisual()
        {
            if (_bow == null || _bowModel == null) return;
            if (isEnemyDead || !_bowVisible)
            {
                if (_bow.gameObject.activeSelf) _bow.gameObject.SetActive(false);
                if (_nocked != null && _nocked.gameObject.activeSelf) _nocked.gameObject.SetActive(false);
                return;
            }
            float s = Scale;
            float now = Time.time;

            // 활: 쏠 때는 조준 방향으로 세우고(살짝 기울임), 걸을 때는 왼손에 늘어뜨림
            Quaternion aimRot = Quaternion.LookRotation(_aimDir, Quaternion.AngleAxis(-8f, _aimDir) * Vector3.up);
            Vector3 lowered = Quaternion.AngleAxis(22f, transform.right) * transform.forward;
            Quaternion walkRot = Quaternion.LookRotation(lowered, transform.up);
            _bow.rotation = Quaternion.Slerp(walkRot, aimRot, _aim);
            _bow.position = _handL.position + _bow.rotation * new Vector3(0f, 0.02f * s, 0.01f * s);

            Vector3 top = _bowModel.TransformPoint(BowMeshes.TopTip);
            Vector3 bottom = _bowModel.TransformPoint(BowMeshes.BottomTip);
            Vector3 rest = _bowModel.TransformPoint(BowMeshes.RestNock);
            float draw = DrawK(now) * _aim;
            Vector3 fingers = _handR.position + (_handR.position - _loArmR.position).normalized * (0.05f * s);
            Vector3 nock = draw > 0.02f ? Vector3.Lerp(rest, fingers, Mathf.Clamp01(draw * 4f)) : rest;
            if (_stringTop != null) BowMeshes.PlaceSegment(_stringTop, top, nock);
            if (_stringBottom != null) BowMeshes.PlaceSegment(_stringBottom, nock, bottom);

            // 시위에 건 화살: 당기는 동안만 보임 (꼬리 = 시위, 활 손잡이를 지나 과녁 쪽)
            if (_nocked != null)
            {
                bool show = _aim > 0.6f && currentBehaviourStateIndex == Shooting && stunNormalizedTimer <= 0f &&
                            now >= _drawStart && now - _releaseTime > 0.25f;
                if (_nocked.gameObject.activeSelf != show) _nocked.gameObject.SetActive(show);
                if (show)
                {
                    Vector3 dir = _bow.position - nock;
                    if (dir.sqrMagnitude < 1e-4f) dir = _aimDir;
                    dir.Normalize();
                    _nocked.rotation = Quaternion.LookRotation(dir);
                    _nocked.position = nock + dir * BowMeshes.ArrowHalf;
                }
            }
        }
    }
}
