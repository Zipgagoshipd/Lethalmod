using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongmonsterREPO
{
    /// <summary>
    /// 다섯 괴물의 공통 AI 바탕. 바닐라 적의 Enemy 오브젝트(길찾기 컨트롤러)에 붙는다.
    ///
    ///  - 판단(UpdateHost)은 호스트만 한다. 상태가 바뀌면 Net 으로 모두에게 알리고(ReceiveState), 상태별 연출은 모두가 각자 그린다.
    ///  - 움직임은 바닐라 부품을 그대로 쓴다: EnemyNavMeshAgent 로 목적지/속도, 물리 몸통(EnemyRigidbody)이 그걸 따라감.
    ///    모델은 물리 몸통에 붙어 있어서 플레이어가 집어 던지면 같이 날아간다.
    ///  - 체력/기절/죽음/소환·사라짐 주기도 바닐라 부품 (EnemyHealth, EnemyStateStunned, EnemyParent).
    ///  - 애니메이션은 리썰 판과 같은 코드 애니메이션 (뼈마다 목표 각도 -> 부드럽게 따라감).
    /// </summary>
    internal abstract class MonsterAI : MonoBehaviour
    {
        // ------------------------------------------------------------ 프리팹을 만들 때 정해지는 값 (복제할 때 같이 복사됨)
        public MonsterKind Kind;
        public Transform ModelRoot;
        public AudioSource Voice, VoiceFx, Sfx;
        public float FullScale = 1.33f, GroundY, BodyHeight = 1.8f, BodyDepth = 0.5f;

        // ------------------------------------------------------------ 바닐라 부품
        protected Enemy enemy;
        protected EnemyParent enemyParent;
        protected EnemyNavMeshAgent nav;
        protected EnemyRigidbody erb;
        protected EnemyHealth health;
        protected EnemyVision vision;

        // ------------------------------------------------------------ 상태 (모두 같음)
        public int State { get; private set; }
        protected PlayerAvatar Target;
        protected float StateTime;
        protected bool Dead;
        internal bool IsDead => Dead;
        private int _netId;

        // ------------------------------------------------------------ 뼈
        protected Transform _hips, _spine, _chest, _neck, _head, _jaw;
        protected Transform _clavL, _clavR, _upArmL, _upArmR, _loArmL, _loArmR, _handL, _handR;
        protected Transform _upLegL, _upLegR, _loLegL, _loLegR, _footL, _footR;
        protected Transform _eye;
        protected Vector3 _hipsBasePos, _rootBasePos;
        protected readonly Dictionary<Transform, Vector3> _pose = new Dictionary<Transform, Vector3>();
        protected float _speed, _phase, _flinch;
        private Vector3 _lastPos;
        protected float _nextTwitch, _twitchUntil;
        protected Vector3 _twitch;
        private float _voiceBusyUntil;

        internal static readonly List<MonsterAI> All = new List<MonsterAI>();

        protected float Scale => ModelRoot != null ? Mathf.Max(0.1f, ModelRoot.localScale.x) : 1f;
        public int NetId => _netId != 0 ? _netId : (_netId = Net.Id(this));
        protected static bool IsHost => Net.IsHost;
        protected virtual int InitialState => 0;

        /// <summary>프리팹을 만든 직후 (복제 전) 한 번: 손에 드는 물건 위치 같은 보조 트랜스폼을 만듦</summary>
        public virtual void OnPrefabBuilt() { }

        // ================================================================ 생명주기

        protected virtual void Awake()
        {
            enemy = GetComponent<Enemy>() ?? GetComponentInParent<Enemy>();
            enemyParent = GetComponentInParent<EnemyParent>();
            Transform root = enemyParent != null ? enemyParent.transform : transform.root;
            nav = root.GetComponentInChildren<EnemyNavMeshAgent>(true);
            erb = root.GetComponentInChildren<EnemyRigidbody>(true);
            health = root.GetComponentInChildren<EnemyHealth>(true);
            vision = root.GetComponentInChildren<EnemyVision>(true);

            // 직렬화된 참조가 비어 있으면 (복제 방식에 따라) 이름으로 다시 찾음
            if (ModelRoot == null) ModelRoot = MonsterModel.FindDeep(root, "ModelRoot");
            if (ModelRoot != null)
            {
                if (Voice == null) Voice = MonsterModel.FindDeep(ModelRoot, "Voice")?.GetComponent<AudioSource>();
                if (VoiceFx == null) VoiceFx = MonsterModel.FindDeep(ModelRoot, "VoiceFx")?.GetComponent<AudioSource>();
                if (Sfx == null) Sfx = MonsterModel.FindDeep(ModelRoot, "Sfx")?.GetComponent<AudioSource>();
                FullScale = ModelRoot.localScale.x;
                GroundY = ModelRoot.localPosition.y;
                _rootBasePos = ModelRoot.localPosition;
            }
            FindRig();
            HookEvents();
            var group = MonsterAssets.SfxGroup();
            if (group != null)
            {
                foreach (AudioSource s in new[] { Voice, VoiceFx, Sfx })
                    if (s != null && s.outputAudioMixerGroup == null) s.outputAudioMixerGroup = group;
            }
        }

        protected virtual void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            _enabledAt = Time.time;
            ResetLife();
        }

        protected virtual void OnDisable()
        {
            All.Remove(this);
            OnLifeEnd();
        }

        /// <summary>새로 나타남 (처음 소환 / 죽거나 사라졌다가 다시 소환)</summary>
        protected virtual void ResetLife()
        {
            Dead = false;
            State = InitialState;
            StateTime = 0f;
            Target = null;
            if (ModelRoot != null)
            {
                ModelRoot.localScale = Vector3.one * FullScale;
                ModelRoot.localPosition = _rootBasePos;
                ModelRoot.localRotation = Quaternion.identity;
                ModelRoot.gameObject.SetActive(true);
                _lastPos = ModelRoot.position;
            }
        }

        /// <summary>사라짐/파괴 직전: 붙잡은 플레이어 놓기 등</summary>
        protected virtual void OnLifeEnd() { }

        private void HookEvents()
        {
            try
            {
                if (health != null)
                {
                    health.onHurt?.AddListener(OnHurtEvent);
                    health.onDeath?.AddListener(OnDeathEvent);
                }
                if (vision != null) vision.onVisionTriggered?.AddListener(OnVisionEvent);
                if (erb != null) erb.onGrabbed?.AddListener(OnGrabbedEvent);
                EnemyStateSpawn spawn = enemyParent != null ? enemyParent.GetComponentInChildren<EnemyStateSpawn>(true) : null;
                if (spawn != null) spawn.OnSpawn?.AddListener(OnSpawnEvent);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"{name}: could not hook enemy events: {e.Message}");
            }
        }

        private void OnSpawnEvent() => ResetLife();

        private void OnHurtEvent()
        {
            if (Dead) return;
            _flinch = 0.35f;
            OnHurt();
        }

        private void OnDeathEvent()
        {
            if (Dead) return;
            Dead = true;
            OnDeath();
        }

        private void OnVisionEvent()
        {
            if (!IsHost || Dead || vision == null) return;
            PlayerAvatar p = vision.onVisionTriggeredPlayer;
            if (Alive(p)) OnSawPlayer(p);
        }

        private void OnGrabbedEvent()
        {
            if (!IsHost || Dead || erb == null) return;
            PlayerAvatar p = erb.onGrabbedPlayerAvatar;
            if (Alive(p)) OnGrabbedBy(p);
        }

        protected virtual void OnHurt() { }
        protected virtual void OnDeath() { }
        protected virtual void OnSawPlayer(PlayerAvatar p) { }
        protected virtual void OnGrabbedBy(PlayerAvatar p) { }

        // ================================================================ 프레임

        private float _enabledAt;

        /// <summary>지금 행동할 수 있음 (살아 있고, 나타난 지 조금 지났고, 사라지는 중이 아님)</summary>
        protected bool Active
        {
            get
            {
                if (Dead || enemy == null) return false;
                if (enemyParent != null && !enemyParent.Spawned) return false;
                if (Time.time - _enabledAt < 1.2f) return false;   // 나타나는 연출 동안은 가만히
                return enemy.CurrentState != EnemyState.Despawn;
            }
        }

        /// <summary>지금 하는 일(안기/먹기/잡기...)이 끝날 때까지 바닐라 "사라짐" 주기를 미룰지</summary>
        protected virtual bool HoldSpawn => false;

        protected bool Stunned => enemy != null && enemy.IsStunned();
        protected bool Grabbed => erb != null && erb.grabbed;

        protected virtual void Update()
        {
            float dt = Time.deltaTime;
            StateTime += dt;
            try
            {
                if (IsHost && Active)
                {
                    UpdateHost(dt);
                    SyncFollowTarget();
                    if (HoldSpawn && enemyParent != null && Time.frameCount % 30 == 0) enemyParent.SpawnedTimerPause(2f);
                }
                UpdateLocal(dt);
            }
            catch (Exception e)
            {
                MonsterFactory.LogOnce(name + "upd" + e.GetType().Name, $"{name}: {e}");
            }
        }

        protected virtual void LateUpdate()
        {
            try
            {
                if (ModelRoot != null && _hips != null) Animate(Time.deltaTime);
            }
            catch (Exception e)
            {
                MonsterFactory.LogOnce(name + "anim" + e.GetType().Name, $"{name} animation: {e}");
            }
        }

        protected abstract void UpdateHost(float dt);
        protected virtual void UpdateLocal(float dt) { }
        protected abstract void Animate(float dt);

        // ================================================================ 상태 / 사건 (네트워크)

        /// <summary>(호스트) 상태를 바꾸고 모두에게 알림</summary>
        protected void GoState(int s, PlayerAvatar target = null)
        {
            if (!IsHost) return;
            Net.Send(Net.Op.State, NetId, s, Net.PlayerId(target));
        }

        internal void ReceiveState(int s, int targetId)
        {
            int old = State;
            State = s;
            Target = Net.FindPlayer(targetId);
            StateTime = 0f;
            try
            {
                OnStateChanged(old, s);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"{name} state {old}->{s}: {e}");
            }
        }

        protected virtual void OnStateChanged(int oldState, int newState) { }

        /// <summary>(호스트) 이 괴물의 사건을 모두에게 알림</summary>
        protected void SendEvent(int ev, int arg = 0, Vector3 v = default, float f = 0f)
        {
            Net.Send(Net.Op.Event, NetId, ev, arg, v, f);
        }

        internal void ReceiveEvent(int ev, int arg, Vector3 v, float f)
        {
            try
            {
                OnEvent(ev, arg, v, f);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"{name} event {ev}: {e}");
            }
        }

        protected virtual void OnEvent(int ev, int arg, Vector3 v, float f) { }

        // ================================================================ 이동 (호스트)

        protected Transform NavT => nav != null ? nav.transform : transform;
        /// <summary>길찾기 위치 (바닥)</summary>
        protected Vector3 Pos => NavT.position;
        /// <summary>모델 발 위치 (물리 몸통을 따라감)</summary>
        protected Vector3 Feet => ModelRoot != null ? ModelRoot.position : Pos;
        protected Vector3 Forward => ModelRoot != null ? ModelRoot.forward : NavT.forward;

        private Vector3 _roamDest;
        private float _roamWait;
        private bool _hasRoamDest;

        protected void MoveTo(Vector3 dest, float speed, float accel = -1f)
        {
            if (nav == null) return;
            nav.OverrideAgent(speed, accel > 0f ? accel : Mathf.Max(8f, speed * 4f), 0.3f);
            nav.SetDestination(dest);
        }

        protected void Halt()
        {
            if (nav == null) return;
            nav.OverrideAgent(0f, 40f, 0.3f);
            nav.ResetPath();
            _hasRoamDest = false;
        }

        /// <summary>
        /// 물리 몸통이 따라가는 목표(followTarget)가 길찾기 컨트롤러 아래가 아니면 컨트롤러 위치/방향을 그대로 옮겨 줌
        /// (바닐라 AI 가 하던 일: 틀로 쓴 적에 따라 구조가 다를 수 있어서)
        /// </summary>
        private void SyncFollowTarget()
        {
            if (erb == null || nav == null) return;
            Transform ft = erb.followTarget;
            if (ft == null || ft == NavT || ft.IsChildOf(NavT)) return;
            ft.SetPositionAndRotation(NavT.position, NavT.rotation);
        }

        protected void FaceTowards(Vector3 p, float degPerSec = 360f)
        {
            Vector3 d = p - Pos;
            d.y = 0f;
            if (d.sqrMagnitude < 0.0004f) return;
            NavT.rotation = Quaternion.RotateTowards(NavT.rotation, Quaternion.LookRotation(d), degPerSec * Time.deltaTime);
        }

        /// <summary>(호스트) 레벨 지점을 돌아다님</summary>
        protected void Roam(float speed, float waitMin = 0.5f, float waitMax = 3f)
        {
            if (_roamWait > 0f)
            {
                _roamWait -= Time.deltaTime;
                Halt();
                return;
            }
            if (!_hasRoamDest || FlatDist(Pos, _roamDest) < 1.2f || (nav != null && !nav.HasPath() && StateTime > 1f))
            {
                if (_hasRoamDest)
                {
                    _hasRoamDest = false;
                    _roamWait = Random.Range(waitMin, waitMax);
                    Halt();
                    return;
                }
                bool ok = false;
                Vector3 dest = default;
                try
                {
                    ok = enemy != null && SemiFunc.EnemyRoamPoint(enemy, out dest);
                }
                catch
                {
                    ok = false;   // 버전 차이: 아래 방식으로
                }
                if (ok)
                {
                    _roamDest = dest;
                    _hasRoamDest = true;
                }
                else
                {
                    LevelPoint lp = SemiFunc.LevelPointGet(Pos, 5f, 25f);
                    if (lp == null) return;
                    _roamDest = lp.transform.position;
                    _hasRoamDest = true;
                }
            }
            MoveTo(_roamDest, speed);
        }

        protected void StopRoam() => _hasRoamDest = false;

        protected static float FlatDist(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        // ================================================================ 플레이어

        protected static List<PlayerAvatar> Players => SemiFunc.PlayerGetList() ?? new List<PlayerAvatar>();

        protected static bool Alive(PlayerAvatar p) => p != null && !p.isDisabled && !p.deadSet;

        protected static bool IsLocal(PlayerAvatar p) => p != null && p.isLocal;

        protected static Vector3 PlayerHead(PlayerAvatar p)
        {
            Transform eye = null;
            try
            {
                eye = SemiFunc.PlayerGetFaceEyeTransform(p);
            }
            catch
            {
                // ignored: 버전 차이
            }
            return eye != null ? eye.position : p.transform.position + Vector3.up * 1.3f;
        }

        /// <summary>화살이 머리에 맞았는지 (머리 뼈 근처)</summary>
        internal bool IsHeadHit(Vector3 point)
        {
            if (_head == null) return false;
            Vector3 c = _head.TransformPoint(new Vector3(0f, 0.09f, 0.02f));
            return Vector3.Distance(point, c) < 0.16f * Scale;
        }

        protected Vector3 EyePos => _eye != null ? _eye.position : Feet + Vector3.up * BodyHeight * 0.9f;

        /// <summary>눈에서 플레이어 머리까지 가리는 것이 없고 거리/시야각 안</summary>
        protected bool CanSee(PlayerAvatar p, float range, float fovDot = -1f)
        {
            if (!Alive(p)) return false;
            Vector3 from = EyePos, to = PlayerHead(p);
            Vector3 d = to - from;
            float dist = d.magnitude;
            if (dist > range) return false;
            if (fovDot > -1f && Vector3.Dot(Forward, d / Mathf.Max(0.01f, dist)) < fovDot) return false;
            return !Physics.Raycast(from, d / Mathf.Max(0.01f, dist), dist - 0.3f, SemiFunc.LayerMaskGetVisionObstruct(), QueryTriggerInteraction.Ignore);
        }

        protected PlayerAvatar ClosestVisible(float range, float fovDot = 0.15f)
        {
            PlayerAvatar best = null;
            float bd = range;
            foreach (PlayerAvatar p in Players)
            {
                if (!Alive(p)) continue;
                float d = Vector3.Distance(Feet, p.transform.position);
                if (d < bd && CanSee(p, range, fovDot))
                {
                    bd = d;
                    best = p;
                }
            }
            return best;
        }

        /// <summary>플레이어와 몸이 닿을 만큼 가까움 (바닥 기준 거리 + 높이 차이)</summary>
        protected bool Touching(PlayerAvatar p, float reach)
        {
            if (!Alive(p)) return false;
            Vector3 a = Feet, b = p.transform.position;
            return FlatDist(a, b) < reach && Mathf.Abs(a.y - b.y) < 1.6f;
        }

        protected int EnemyIndex()
        {
            try
            {
                return enemy != null ? SemiFunc.EnemyGetIndex(enemy) : -1;
            }
            catch
            {
                return -1;
            }
        }

        /// <summary>(호스트) 플레이어 본인 게임에서 일어날 효과</summary>
        protected void PlayerFx(PlayerAvatar p, LocalPlayerFx.Fx fx, int arg = 0, Vector3 v = default, float f = 0f)
        {
            if (p == null) return;
            Net.Send(Net.Op.PlayerFx, Net.PlayerId(p), (int)fx, arg, v, f);
        }

        /// <summary>(호스트) 피해 + 밀치기 (넘어짐)</summary>
        protected void HitPlayer(PlayerAvatar p, int damage, Vector3 push)
        {
            if (p == null) return;
            PlayerFx(p, LocalPlayerFx.Fx.Hurt, damage, Vector3.zero, EnemyIndex());
            if (push.sqrMagnitude > 0.01f) PlayerFx(p, LocalPlayerFx.Fx.Knock, 0, push);
        }

        // ================================================================ 소리

        protected void PlayVoice(AudioClip clip, float volume, float pitch, bool interrupt)
        {
            AudioSource src = VoiceFx != null ? VoiceFx : Voice;
            if (clip == null || src == null) return;
            if (!interrupt && Time.time < _voiceBusyUntil) return;
            if (interrupt) src.Stop();
            src.pitch = pitch;
            src.PlayOneShot(clip, volume);
            _voiceBusyUntil = Time.time + clip.length / Mathf.Max(0.1f, pitch);
        }

        protected bool VoiceBusy => Time.time < _voiceBusyUntil;

        protected void PlaySfx(AudioClip clip, float volume = 1f, float pitch = 0f)
        {
            if (clip == null || Sfx == null) return;
            Sfx.pitch = pitch > 0f ? pitch : Random.Range(0.9f, 1.1f);
            Sfx.PlayOneShot(clip, volume);
        }

        // ================================================================ 애니메이션 도우미

        private void FindRig()
        {
            if (ModelRoot == null) return;
            Transform B(string n) => MonsterModel.FindDeep(ModelRoot, n);
            _hips = B("Hips"); _spine = B("Spine"); _chest = B("Chest"); _neck = B("Neck"); _head = B("Head"); _jaw = B("Jaw");
            _clavL = B("Clavicle.L"); _clavR = B("Clavicle.R");
            _upArmL = B("UpperArm.L"); _upArmR = B("UpperArm.R");
            _loArmL = B("LowerArm.L"); _loArmR = B("LowerArm.R");
            _handL = B("Hand.L"); _handR = B("Hand.R");
            _upLegL = B("UpperLeg.L"); _upLegR = B("UpperLeg.R");
            _loLegL = B("LowerLeg.L"); _loLegR = B("LowerLeg.R");
            _footL = B("Foot.L"); _footR = B("Foot.R");
            _eye = B("Eye");
            if (_hips != null) _hipsBasePos = _hips.localPosition;
            _lastPos = ModelRoot.position;
        }

        protected void Set(Transform bone, float x, float y = 0f, float z = 0f)
        {
            if (bone != null) _pose[bone] = new Vector3(x, y, z);
        }

        protected void Add(Transform bone, float x, float y = 0f, float z = 0f)
        {
            if (bone == null) return;
            _pose[bone] = (_pose.TryGetValue(bone, out Vector3 v) ? v : Vector3.zero) + new Vector3(x, y, z);
        }

        /// <summary>모델 이동 속도 (m/s, 모든 클라이언트에서 위치 변화로 계산) -> _speed. 반환: 모델 크기로 나눈 속도</summary>
        protected float MeasureSpeed(float dt)
        {
            Vector3 p = ModelRoot.position;
            Vector3 d = p - _lastPos;
            _lastPos = p;
            d.y = 0f;
            float v = d.magnitude / Mathf.Max(1e-4f, dt);
            if (v > 30f) v = 0f; // 순간이동
            _speed = Mathf.Lerp(_speed, v, 1f - Mathf.Exp(-8f * dt));
            if (_flinch > 0f) _flinch -= dt;
            return _speed / Scale;
        }

        /// <summary>대상 쪽을 보도록 목/머리 각도 (모델 기준 yaw, pitch[+ = 아래])</summary>
        protected Vector2 LookAngles(Vector3 worldTarget, float bodyLean)
        {
            if (_head == null) return Vector2.zero;
            Vector3 from = _head.position + _head.up * 0.08f * Scale;
            Vector3 d = ModelRoot.InverseTransformDirection(worldTarget - from);
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg - bodyLean;
            return new Vector2(Mathf.Clamp(yaw, -85f, 85f), Mathf.Clamp(pitch, -45f, 75f));
        }

        /// <summary>모델 뿌리(쓰러짐/뒤집힘 연출용)를 기본 자리로 되돌림</summary>
        protected void SettleRoot(float dt, float rate = 10f)
        {
            float k = 1f - Mathf.Exp(-rate * dt);
            ModelRoot.localRotation = Quaternion.Slerp(ModelRoot.localRotation, Quaternion.identity, k);
            ModelRoot.localPosition = Vector3.Lerp(ModelRoot.localPosition, _rootBasePos, k);
        }

        /// <summary>목표 각도로 뼈들을 부드럽게 돌림</summary>
        protected void ApplyPose(float rate, Vector3 hipsOffset, float dt)
        {
            float k = 1f - Mathf.Exp(-rate * dt);
            foreach (KeyValuePair<Transform, Vector3> kv in _pose)
                kv.Key.localRotation = Quaternion.Slerp(kv.Key.localRotation, Quaternion.Euler(kv.Value), k);
            if (_hips != null) _hips.localPosition = Vector3.Lerp(_hips.localPosition, _hipsBasePos + hipsOffset, k);
        }

        /// <summary>기절(덜덜 떨림)/잡힘(버둥거림) 공통 연출을 머리 각도에 더함</summary>
        protected void AddStunGrab(ref Vector3 headRot, ref float rate, float now)
        {
            if (Stunned)
            {
                headRot += new Vector3(Random.Range(-4f, 4f), Random.Range(-4f, 4f), Random.Range(-6f, 6f));
                rate = 40f;
            }
            if (Grabbed)
            {
                Set(_upArmL, -90f + Mathf.Sin(now * 13f) * 40f, 0f, -30f);
                Set(_upArmR, -90f + Mathf.Sin(now * 15f + 1f) * 40f, 0f, 30f);
                Set(_upLegL, Mathf.Sin(now * 11f) * 35f);
                Set(_upLegR, -Mathf.Sin(now * 11f) * 35f);
                rate = 25f;
            }
        }

        /// <summary>고개 각도를 목/머리에 나눠 줌</summary>
        protected void SetHead(Vector3 headRot)
        {
            Set(_neck, headRot.x * 0.35f, headRot.y * 0.4f, headRot.z * 0.3f);
            Set(_head, headRot.x * 0.65f, headRot.y * 0.6f, headRot.z * 0.7f);
        }

        /// <summary>시야 안에서 가장 가까운 플레이어 (고개 돌리기용: 대상이 없으면 앞쪽 플레이어)</summary>
        protected PlayerAvatar VisualTarget()
        {
            if (Alive(Target)) return Target;
            PlayerAvatar best = null;
            float bd = 25f;
            foreach (PlayerAvatar p in Players)
            {
                if (!Alive(p)) continue;
                Vector3 d = p.transform.position - Feet;
                float dist = d.magnitude;
                if (dist < bd && dist > 0.01f && Vector3.Dot(Forward, d / dist) > 0.2f)
                {
                    bd = dist;
                    best = p;
                }
            }
            return best;
        }
    }
}
