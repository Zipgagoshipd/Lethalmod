using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongmonsterREPO
{
    /// <summary>
    /// Yangmonster (리썰 판과 같은 규칙)
    ///  - 약함 (체력 낮음). 늘 활을 들고 다니며, 플레이어를 보면 사거리까지 다가가 멈춰 서서 활을 당겨 쏜다.
    ///    화살: 머리 = 즉사, 몸 = 최대 체력의 절반 (두 대 맞으면 사망). 앞에 있는 다른 괴물도 맞음 (의도).
    ///  - 대사 3개 중 하나를 무작위로, 끝나면 2초 쉬고 또 하나 (계속 반복).
    ///  - 죽으면 플레이어가 쓸 수 있는 활(화살 3발)을 떨어뜨린다 (레벨마다 한 번).
    /// </summary>
    internal partial class YangmonsterAI : MonsterAI
    {
        internal const int Roaming = 0, Approaching = 1, Shooting = 2;
        private static ModConfig Cfg => Plugin.Cfg;

        public Transform Bow, NockedArrow;

        // 호스트
        private float _lostSight;
        private Vector3 _lastTargetPos, _targetVel;
        private int _bowLevel = -1;

        // 모두
        private float _drawStart = float.MaxValue;
        private float _releaseTime = -100f;
        private float _nextVoiceAt;
        private int _lastVoice = -1;

        private float DrawTime => Mathf.Clamp(Cfg.YangDrawTime.Value, 0.2f, 5f);
        private float RecoverTime => Mathf.Max(0.25f, Cfg.YangShootInterval.Value - DrawTime);

        public override void OnPrefabBuilt()
        {
            int layer = ModelRoot.gameObject.layer;
            var bow = new GameObject("YangBow") { layer = layer };
            bow.transform.SetParent(ModelRoot.parent, false);
            bow.transform.localScale = Vector3.one * 1.15f * BowVisuals.UnitScale;
            BowVisuals.CreateBow(bow.transform, true);
            Bow = bow.transform;

            var nocked = new GameObject("YangNockedArrow") { layer = layer };
            nocked.transform.SetParent(ModelRoot.parent, false);
            nocked.transform.localScale = Vector3.one * BowVisuals.UnitScale;
            BowVisuals.CreateArrow(nocked.transform);
            nocked.SetActive(false);
            NockedArrow = nocked.transform;
        }

        protected override void Awake()
        {
            base.Awake();
            Transform holder = ModelRoot != null ? ModelRoot.parent : transform;
            if (Bow == null) Bow = MonsterModel.FindDeep(holder, "YangBow");
            if (NockedArrow == null) NockedArrow = MonsterModel.FindDeep(holder, "YangNockedArrow");
            if (Bow != null) BowVisuals.ApplyMaterials(Bow.gameObject);
            if (NockedArrow != null) BowVisuals.ApplyMaterials(NockedArrow.gameObject);
            FindBowParts();
        }

        protected override void ResetLife()
        {
            base.ResetLife();
            _drawStart = float.MaxValue;
            _nextVoiceAt = Time.time + Random.Range(0.3f, 1.5f);
            SetBowVisible(true);
        }

        // ================================================================ 호스트 판단

        private bool SeesTarget(PlayerAvatar p) => CanSee(p, Cfg.YangSightRange.Value + 10f);

        private void BackToRoaming()
        {
            _lostSight = 0f;
            StopRoam();
            GoState(Roaming);
        }

        protected override void UpdateHost(float dt)
        {
            if (Stunned || Grabbed)
            {
                Halt();
                return;
            }
            if (State == Roaming)
            {
                Roam(Cfg.YangRoamSpeed.Value);
                PlayerAvatar seen = ClosestVisible(Cfg.YangSightRange.Value, 0.1f);
                if (Alive(seen))
                {
                    _lostSight = 0f;
                    _lastTargetPos = seen.transform.position;
                    GoState(Approaching, seen);
                }
                return;
            }

            if (!Alive(Target))
            {
                PlayerAvatar other = ClosestVisible(Cfg.YangSightRange.Value, 0.1f);
                if (Alive(other)) GoState(State, other);
                else BackToRoaming();
                return;
            }
            // 대상의 움직임 (조준 예측용)
            Vector3 tp = Target.transform.position;
            Vector3 v = (tp - _lastTargetPos) / Mathf.Max(1e-3f, dt);
            _lastTargetPos = tp;
            if (v.sqrMagnitude < 400f) _targetVel = Vector3.Lerp(_targetVel, v, 1f - Mathf.Exp(-6f * dt));

            bool sees = SeesTarget(Target);
            _lostSight = sees ? 0f : _lostSight + dt;
            if (_lostSight > Cfg.YangLoseInterestTime.Value)
            {
                BackToRoaming();
                return;
            }
            float dist = Vector3.Distance(Feet, tp);
            if (State == Shooting)
            {
                Halt();
                FaceTowards(tp, 300f);
                if ((!sees && _lostSight > 1.2f) || dist > Cfg.YangShootRange.Value + 4f) GoState(Approaching, Target);
                else if (Time.time >= _drawStart + DrawTime) TryShoot();
            }
            else
            {
                if (sees && dist <= Cfg.YangShootRange.Value)
                {
                    Halt();
                    GoState(Shooting, Target);
                    return;
                }
                MoveTo(tp, Cfg.YangWalkSpeed.Value);
            }
        }

        /// <summary>(호스트) 지금 대상에게 화살을 쏜다 (가슴 조준 + 움직임 예측 + 중력 보정 + 약간 빗나감)</summary>
        private void TryShoot()
        {
            PlayerAvatar t = Target;
            if (!Alive(t)) return;
            Vector3 origin = ArrowOrigin();
            Vector3 aim = PlayerHead(t) + Vector3.down * 0.35f;
            if (Physics.Linecast(origin, aim, SemiFunc.LayerMaskGetVisionObstruct(), QueryTriggerInteraction.Ignore))
            {
                _drawStart = Time.time - DrawTime + 0.3f;   // 활 앞이 막혀 있으면 조금 기다림
                return;
            }
            float speed = Mathf.Clamp(Cfg.YangArrowSpeed.Value, 5f, 200f);
            float flight = Vector3.Distance(origin, aim) / speed;
            aim += _targetVel * (flight * 0.6f);
            aim += Vector3.up * (0.5f * ArrowSystem.Gravity * flight * flight);
            Vector3 dir = (aim - origin).normalized;
            float spread = Mathf.Max(0f, Cfg.YangAimSpread.Value);
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            if (side.sqrMagnitude < 1e-6f) side = NavT.right;
            dir = Quaternion.AngleAxis(Random.Range(-spread, spread), Vector3.up) *
                  Quaternion.AngleAxis(Random.Range(-spread, spread), side.normalized) * dir;
            _drawStart = Time.time + RecoverTime;   // 메시지 왕복 중에 또 쏘지 않게
            ArrowSystem.Fire(NetId, origin, dir, speed);
        }

        /// <summary>(모두) 이 괴물이 방금 화살을 쐈다 (ArrowSystem 이 부름)</summary>
        internal void OnShotLocal()
        {
            _drawStart = Time.time + RecoverTime;
            _releaseTime = Time.time;
            PlaySfx(MonsterAssets.BowTwang, 1f);
        }

        protected override void OnStateChanged(int oldState, int newState)
        {
            _drawStart = newState == Shooting ? Time.time + 0.3f : float.MaxValue;
            if (newState == Shooting) PlaySfx(MonsterAssets.BowDraw, 0.8f);
        }

        protected override void OnHurt()
        {
            if (!IsHost || State != Roaming) return;
            PlayerAvatar p = ClosestVisible(Cfg.YangSightRange.Value, -1f);
            if (Alive(p)) GoState(Approaching, p);
        }

        protected override void OnGrabbedBy(PlayerAvatar p)
        {
            if (State == Roaming) GoState(Approaching, p);
        }

        protected override void OnDeath()
        {
            _drawStart = float.MaxValue;
            if (Voice != null)
            {
                Voice.Stop();
                var voices = MonsterAssets.YangVoices;
                if (voices.Count > 0)
                {
                    Voice.pitch = 0.72f;
                    Voice.PlayOneShot(voices[Random.Range(0, voices.Count)], 1f);
                }
            }
            SetBowVisible(false);
            if (IsHost) DropBow();
        }

        /// <summary>(호스트) 플레이어용 활 하나 떨굼 (레벨마다 한 번: 죽었다 다시 나타나도 또 떨구지 않음)</summary>
        private void DropBow()
        {
            if (MonsterFactory.BowRef == null || _bowLevel == MonsterSpawner.LevelSerial) return;
            _bowLevel = MonsterSpawner.LevelSerial;
            try
            {
                Vector3 pos = (Bow != null ? Bow.position : Feet + Vector3.up * 1f) + Vector3.up * 0.2f;
                REPOLib.Modules.NetworkPrefabs.SpawnNetworkPrefab(MonsterFactory.BowRef, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError("Could not drop the bow: " + e);
            }
        }

        // ================================================================ 대사 (3개 중 무작위, 2초 간격으로 계속)

        protected override void UpdateLocal(float dt)
        {
            if (Stunned && State == Shooting) _drawStart = Time.time + 0.4f;   // 기절하면 시위를 놓고, 풀린 뒤 다시 당김
            var voices = MonsterAssets.YangVoices;
            if (Dead || Voice == null || voices.Count == 0) return;
            if (Voice.isPlaying || Time.time < _nextVoiceAt) return;
            int i = Random.Range(0, voices.Count);
            if (voices.Count > 1 && i == _lastVoice) i = (i + 1 + Random.Range(0, voices.Count - 1)) % voices.Count;
            _lastVoice = i;
            AudioClip clip = voices[i];
            Voice.loop = false;
            Voice.clip = clip;
            Voice.volume = 1f;
            Voice.pitch = Stunned ? 0.85f : 1f;
            Voice.Play();
            _nextVoiceAt = Time.time + clip.length / Voice.pitch + Mathf.Max(0f, Cfg.YangVoiceGap.Value);
        }
    }
}
