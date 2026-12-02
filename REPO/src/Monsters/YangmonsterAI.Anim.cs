using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongmonsterREPO
{
    /// <summary>
    /// Yangmonster 애니메이션 (리썰 판과 같음)
    ///  - 걷기: 왼손에 활을 늘어뜨리고 걸음
    ///  - 쏘기: 몸을 옆으로 틀고, 왼팔을 과녁 쪽으로 뻗어 활을 세우고, 오른손으로 시위를 턱까지 당겼다가 놓음 (팔은 RigIK)
    ///  - 죽음: 뒤로 쓰러짐, 손의 활은 사라지고 진짜 활 아이템이 떨어짐
    /// </summary>
    internal partial class YangmonsterAI
    {
        private Transform _bowModel, _stringTop, _stringBottom;
        private float _aim;
        private Vector3 _aimDir = Vector3.forward;
        private float _deathTime;
        private bool _bowVisible = true;

        private void FindBowParts()
        {
            _bowModel = Bow != null ? Bow.Find("Model") : null;
            _stringTop = _bowModel != null ? _bowModel.Find("StringTop") : null;
            _stringBottom = _bowModel != null ? _bowModel.Find("StringBottom") : null;
        }

        private static Vector3 PlayerChest(PlayerAvatar p) => PlayerHead(p) + Vector3.down * 0.35f;

        /// <summary>화살이 나가는 곳 (활 손잡이 바로 앞)</summary>
        internal Vector3 ArrowOrigin()
        {
            Vector3 grip = Bow != null ? Bow.position : EyePos;
            return grip + _aimDir * (0.25f * Scale);
        }

        internal void SetBowVisible(bool visible)
        {
            _bowVisible = visible;
            if (Bow != null) Bow.gameObject.SetActive(visible);
            if (NockedArrow != null && !visible) NockedArrow.gameObject.SetActive(false);
        }

        /// <summary>시위 당김 정도 0..1</summary>
        private float DrawK(float now)
        {
            if (State != Shooting || Stunned || Dead) return 0f;
            float t = (now - _drawStart) / DrawTime;
            return t <= 0f ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            UpdateBowVisual();
        }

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
            SettleRoot(dt);

            bool shooting = State == Shooting && !Stunned;
            _aim = Mathf.MoveTowards(_aim, shooting ? 1f : 0f, dt / 0.3f);

            Vector3 wantDir = Forward;
            PlayerAvatar vt = State != Roaming ? VisualTarget() : null;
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
            Set(_jaw, 3f + Mathf.Abs(Mathf.Sin(now * 7f)) * 5f * (Voice != null && Voice.isPlaying ? 1f : 0f));

            // ---------------- 고개
            Vector3 headRot = new Vector3(2f + Mathf.Sin(now * 0.8f) * 3f, Mathf.Sin(now * 0.5f) * 18f * (1f - _aim), 4f);
            if (vt != null)
            {
                Vector2 la = LookAngles(PlayerHead(vt), 0f);
                headRot.x = Mathf.Lerp(headRot.x, la.y, 0.85f);
                headRot.y = la.x - twist;
                headRot.z = Mathf.Lerp(4f, 12f, _aim);
            }
            float rate = Stunned ? 40f : 14f;
            AddStunGrab(ref headRot, ref rate, now);
            SetHead(headRot);

            // ---------------- 팔 (걷는 자세 목표)
            float armAmp = 20f * walk;
            Set(_upArmL, -8f + sn * 6f * walk, 0f, -9f);
            Set(_loArmL, -24f);
            Set(_handL, 0f);
            Set(_upArmR, -sn * armAmp, 0f, 6f);
            Set(_loArmR, -16f - 10f * walk);
            Set(_handR, 0f);
            if (Grabbed)
            {
                ApplyPose(rate, hipsOffset, dt);
                return;
            }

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
            Rot(_upArmL, ulL, ka); Rot(_loArmL, llL, ka); Rot(_handL, Quaternion.Euler(_pose[_handL]), ka);
            Rot(_upArmR, ulR, ka); Rot(_loArmR, llR, ka); Rot(_handR, Quaternion.Euler(_pose[_handR]), ka);
        }

        private bool IsArmBone(Transform t) =>
            t == _upArmL || t == _loArmL || t == _handL || t == _upArmR || t == _loArmR || t == _handR;

        private static void Rot(Transform bone, Quaternion target, float k)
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
            if (right.sqrMagnitude < 1e-6f) right = ModelRoot.right;
            right.Normalize();
            Vector3 anchor = _head.position - up * (0.075f * s) + _aimDir * (0.05f * s) + right * (0.03f * s);
            Vector3 shoulderL = _upArmL.position;
            float reachL = (Vector3.Distance(_upArmL.position, _loArmL.position) + Vector3.Distance(_loArmL.position, _handL.position)) * 0.96f;
            Vector3 a = anchor - shoulderL;
            float ad = Vector3.Dot(a, _aimDir);
            float disc = ad * ad - a.sqrMagnitude + reachL * reachL;
            float l = disc > 0f ? -ad + Mathf.Sqrt(disc) : reachL * 0.9f;
            Vector3 bowHand = anchor + _aimDir * Mathf.Max(0.3f * s, l);
            Vector3 stringHand = bowHand - _aimDir * (BowMeshes.Depth - BowMeshes.Recurve) * 1.15f * BowVisuals.UnitScale;
            Vector3 drawHand;
            if (now - _releaseTime < 0.2f) drawHand = anchor - _aimDir * (0.09f * s) + right * (0.05f * s);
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

        private void AnimateDeath(float dt)
        {
            _deathTime += dt;
            float k = Mathf.Clamp01(_deathTime / 0.55f);
            k = k * k;
            ModelRoot.localRotation = Quaternion.Euler(-84f * k, 0f, 0f);
            ModelRoot.localPosition = _rootBasePos + new Vector3(0f, 0.17f * k * Scale, 0f);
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
            ApplyPose(12f, Vector3.zero, dt);
        }

        // ================================================================ 손의 활 / 시위 / 시위에 건 화살

        private void UpdateBowVisual()
        {
            if (Bow == null || _bowModel == null || _handL == null) return;
            if (Dead || !_bowVisible)
            {
                if (Bow.gameObject.activeSelf) Bow.gameObject.SetActive(false);
                if (NockedArrow != null && NockedArrow.gameObject.activeSelf) NockedArrow.gameObject.SetActive(false);
                return;
            }
            if (!Bow.gameObject.activeSelf) Bow.gameObject.SetActive(true);
            float s = Scale;
            float now = Time.time;
            Quaternion aimRot = Quaternion.LookRotation(_aimDir, Quaternion.AngleAxis(-8f, _aimDir) * Vector3.up);
            Vector3 lowered = Quaternion.AngleAxis(22f, ModelRoot.right) * ModelRoot.forward;
            Quaternion walkRot = Quaternion.LookRotation(lowered, ModelRoot.up);
            Bow.rotation = Quaternion.Slerp(walkRot, aimRot, _aim);
            Bow.position = _handL.position + Bow.rotation * new Vector3(0f, 0.02f * s, 0.01f * s);
            Vector3 top = _bowModel.TransformPoint(BowMeshes.TopTip);
            Vector3 bottom = _bowModel.TransformPoint(BowMeshes.BottomTip);
            Vector3 rest = _bowModel.TransformPoint(BowMeshes.RestNock);
            float draw = DrawK(now) * _aim;
            Vector3 fingers = _handR.position + (_handR.position - _loArmR.position).normalized * (0.05f * s);
            Vector3 nock = draw > 0.02f ? Vector3.Lerp(rest, fingers, Mathf.Clamp01(draw * 4f)) : rest;
            if (_stringTop != null) BowVisuals.PlaceSegmentLocal(_stringTop, BowMeshes.TopTip, _bowModel.InverseTransformPoint(nock));
            if (_stringBottom != null) BowVisuals.PlaceSegmentLocal(_stringBottom, _bowModel.InverseTransformPoint(nock), BowMeshes.BottomTip);
            if (NockedArrow != null)
            {
                bool show = _aim > 0.6f && State == Shooting && !Stunned && now >= _drawStart && now - _releaseTime > 0.25f;
                if (NockedArrow.gameObject.activeSelf != show) NockedArrow.gameObject.SetActive(show);
                if (show)
                {
                    Vector3 dir = Bow.position - nock;
                    if (dir.sqrMagnitude < 1e-4f) dir = _aimDir;
                    dir.Normalize();
                    NockedArrow.rotation = Quaternion.LookRotation(dir);
                    NockedArrow.position = nock + dir * BowMeshes.ArrowHalf * BowVisuals.UnitScale;
                }
            }
            _ = top;
            _ = bottom;
        }
    }
}
