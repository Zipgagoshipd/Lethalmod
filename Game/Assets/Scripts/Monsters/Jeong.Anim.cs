using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongHouse
{
    /// <summary>
    /// Jeongmonster 코드 애니메이션 (리썰 판과 같은 동작). 모든 뼈의 기본 회전이 0 이라서 각도는 모델 축 기준:
    ///   X + : 위로 뻗은 뼈(척추/머리)는 앞으로 숙임, 아래로 뻗은 뼈(팔/다리)는 뒤로 감
    ///   Y + : 오른쪽으로 돌림,  Z + : 아래로 뻗은 뼈의 끝이 오른쪽(+X)으로.  왼쪽(.L) 팔다리는 -X 쪽.
    /// </summary>
    internal partial class Jeong
    {
        private float _deathTime;

        protected override void Animate(float dt)
        {
            float now = Time.time;
            float vs = MeasureSpeed(dt);
            _pose.Clear();
            Vector3 hipsOffset = Vector3.zero;
            float rate = 14f;

            if (Dead)
            {
                AnimateDeath(dt);
                return;
            }
            _deathTime = 0f;
            SettleRoot(dt);
            PosePrey();

            int s = State;
            bool running = s == Rushing || s == Hunting;
            bool carrying = s == Carrying;
            bool eating = s == EatingValuable || s == EatingMonster;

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

            if (s == Roaming || s == Fed || s == Investigating || s == Searching)
            {
                // never quite human, even when it is just walking around: hunched, arms hanging, head lolling
                Add(_spine, 7f);
                Add(_chest, 6f);
                Set(_upArmL, sn * armAmp * 0.35f + 4f, 0f, -3f);
                Set(_upArmR, -sn * armAmp * 0.35f + 4f, 0f, 3f);
                Set(_loArmL, -8f);
                Set(_loArmR, -8f);
                headRot.z += 16f;
                headRot.x += 6f;
                Set(_jaw, 7f + Mathf.Sin(now * 1.7f) * 3f);
            }

            Vector3? lookPos = null;
            if (s == Staring || s == Stalking || s == Rushing)
            {
                Player vt = VisualTarget();
                if (vt != null) lookPos = PlayerHead(vt);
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
            else if (running)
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

            if (eating) AnimateEat(now, ref headRot, ref rate);
            if (carrying) AnimateCarry(now, ref headRot, ref hipsOffset, ref rate);
            if (s == GivingBirth) AnimateBirth(now, ref headRot, ref hipsOffset, ref rate);
            if (s == Newborn) AnimateNewborn(now, ref headRot, ref rate);

            if (_flinch > 0f)
            {
                headRot.x -= 25f * (_flinch / 0.35f);
                Add(_spine, -12f * (_flinch / 0.35f));
            }
            AddStunGrab(ref headRot, ref rate, now);
            AnimateDowned(now, ref headRot, ref hipsOffset, ref rate);
            SetHead(headRot);
            ApplyPose(rate, hipsOffset, dt);
        }

        /// <summary>
        /// Knocked down for a while (a shotgun blast, an arrow in the head): it crumples into a deep slump, the trunk
        /// folded over, the arms hanging to the floor, the head hanging and twitching; it gets up in the last second.
        /// </summary>
        private void AnimateDowned(float now, ref Vector3 headRot, ref Vector3 hipsOffset, ref float rate)
        {
            float left = StunLeft;
            if (left <= 0.05f || StunLength < 3f || State == Carrying) return;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((left - 0.15f) / 1.1f));
            if (k <= 0f) return;
            float twitch = now >= _twitchUntil ? 0f : 1f;
            Set(_upLegL, -80f * k, 0f, -18f * k);
            Set(_upLegR, -80f * k, 0f, 18f * k);
            Set(_loLegL, 133.6f * k);
            Set(_loLegR, 133.6f * k);
            Set(_footL, -53.6f * k);
            Set(_footR, -53.6f * k);
            hipsOffset = new Vector3(0f, -0.437f * k, 0f);
            Set(_spine, 42f * k);
            Set(_chest, 30f * k + Mathf.Sin(now * 1.3f) * 2f * k);
            Set(_upArmL, 18f * k, 0f, 4f * k);
            Set(_upArmR, 14f * k, 0f, -6f * k);
            Set(_loArmL, -6f * k);
            Set(_loArmR, -10f * k);
            Set(_jaw, 18f * k);
            headRot = Vector3.Lerp(headRot, new Vector3(35f, 10f, 24f) + _twitch * 0.4f * twitch, k);
            rate = Mathf.Lerp(rate, 6f, k);
        }

        /// <summary>먹히는 적: 입 쪽으로 끌려오며 점점 작아짐 (모두)</summary>
        private void PosePrey()
        {
            if (_eatPreyRoot == null || State != EatingMonster) return;
            float t = StateTime;
            float grab = Mathf.Clamp01(t / 0.35f);
            grab = grab * grab * (3f - 2f * grab);
            float k = Mathf.Lerp(1f, 0.45f, grab) * Mathf.Lerp(1f, 0.03f, Mathf.Clamp01((t - 0.35f) / (EatMonsterTime - 0.45f)));
            _eatPreyRoot.localScale = _eatPreyScale * k;
        }

        /// <summary>
        /// 출산: 똥 싸듯 깊게 쪼그려 앉아 손을 무릎에 얹고 힘을 줌(점점 심하게 떨림) → 뿅 하고 새끼가 나옴 → 일어섬.
        /// 쪼그림 각도는 발이 바닥에 붙어 있도록 다리 길이로 계산한 값 (허벅지 -80, 무릎 133.6, 발목 -53.6, 골반 -0.437).
        /// </summary>
        private void AnimateBirth(float now, ref Vector3 headRot, ref Vector3 hipsOffset, ref float rate)
        {
            float t = StateTime;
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
            Set(_jaw, pop || (t > BirthPop && t < BirthPop + 0.6f) ? 28f : 0f);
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

        /// <summary>두 손으로 귀중품(또는 잡은 적)을 입에 가져가 우적우적 씹으면서, 빼앗긴 플레이어를 빤히 쳐다봄</summary>
        private void AnimateEat(float now, ref Vector3 headRot, ref float rate)
        {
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
            if (State == EatingValuable && Alive(Target))
            {
                Vector2 la = LookAngles(PlayerHead(Target), 10f);
                headRot.x = Mathf.Lerp(headRot.x, la.y, 0.35f);
                headRot.y = la.x * 0.6f;
            }
            rate = 16f;
        }

        private void AnimateCarry(float now, ref Vector3 headRot, ref Vector3 hipsOffset, ref float rate)
        {
            float t = StateTime;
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

            Vector3 target = Alive(Target) ? PlayerHead(Target) : ModelRoot.TransformPoint(CarryHeadStare);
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
            // 뒤로 쓰러짐 (곧 바닐라 방식으로 사라짐)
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
            Set(_neck, -10f, 0f, 10f);
            Set(_head, -15f, 25f, 20f);
            Set(_jaw, 26f);
            ApplyPose(12f, Vector3.zero, dt);
        }
    }
}
