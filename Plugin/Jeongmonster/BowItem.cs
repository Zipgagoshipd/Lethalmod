using System.Collections;
using GameNetcodeStuff;
using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// 플레이어가 쓰는 활. 왼쪽 클릭 = 화살 발사 (카메라가 보는 방향).
    /// 장전된 화살 수(Ammo)는 서버가 확정하고 ArrowNet 으로 모두에게 알린다. 우주선에 두면 저장된다.
    /// 화살 판정: 머리 = 즉사, 몸 = 최대 체력의 절반 (플레이어 50) -> 두 대면 죽는다. (ArrowDamage)
    ///
    /// 장전 모션 (모든 클라이언트가 각자 같은 시간표로 그림)
    ///  - 장전됨: 화살이 활 손잡이 왼쪽에 얹혀 시위에 걸려 있다. 화살이 없으면 빈 활.
    ///  - 쏘면: 시위가 튕기며 떨리고 활이 살짝 튄 뒤, 아래(화살통)에서 새 화살을 꺼내 올려
    ///          손잡이에 얹고 뒤로 밀어 시위에 "딸깍" 건다. 다 걸기 전에는 쏠 수 없다.
    ///  - 활을 꺼내거나(손에 듦) 빈 활에 화살을 넣어도 같은 방식으로 화살을 건다.
    ///  - 화면 오른쪽 아래 안내: "Arrows : 3 (ready)" / "(nocking...)" / "Arrows : 0 (empty)"
    /// </summary>
    public class BowItem : GrabbableObject
    {
        public const string NockedName = "NockedArrow";

        /// <summary>장전된 화살 수</summary>
        internal int Ammo;

        private AudioSource _audio;
        private ScanNodeProperties _scan;
        private float _nextShot;
        private int _shownTip = -1;

        // ---------------------------------------------------------------- 장전 모션
        private Transform _model, _stringTop, _stringBottom, _nocked;
        private Renderer _mainRenderer;
        private Renderer[] _nockedRenderers = new Renderer[0];
        private float _reloadStart = -100f;
        private float _reloadLength;
        private bool _afterShot;
        private float _releaseTime = -100f;
        private bool _nockSoundPlayed = true;

        private const float ReleasePhase = 0.12f;  // 쏜 직후 시위가 떨리는 시간 (화살 없음)
        private const float NockPhase = 0.26f;     // 얹은 화살을 뒤로 밀어 시위에 거는 시간 (딸깍 소리와 맞춤)
        private const float SettlePhase = 0.12f;   // 살짝 당겨진 시위가 제자리로
        private const float EquipReloadTime = 0.6f;
        private const float ArrowX = -0.032f, ArrowY = 0.012f;   // 화살은 손잡이 왼쪽 위에 얹힘
        private const float PullBack = 0.045f;
        private static float RestZ => BowMeshes.RestNock.z;

        /// <summary>쏜 뒤 다음 화살을 거는 데 걸리는 시간 (= 연사 간격)</summary>
        internal static float ShotReloadTime => Mathf.Max(0.65f, Plugin.Cfg.BowShotInterval.Value);

        internal bool Reloading => Time.time < _reloadStart + _reloadLength;

        public override void Start()
        {
            BowItems.RuntimeSetup(gameObject);
            _audio = GetComponent<AudioSource>();
            _scan = GetComponentInChildren<ScanNodeProperties>();
            _model = transform.Find("Model");
            if (_model != null)
            {
                _mainRenderer = _model.GetComponent<MeshRenderer>();
                _stringTop = _model.Find("StringTop");
                _stringBottom = _model.Find("StringBottom");
                _nocked = _model.Find(NockedName);
                if (_nocked != null) _nockedRenderers = _nocked.GetComponentsInChildren<Renderer>(true);
            }
            base.Start();
            ArrowNet.EnsureRegistered();
            RefreshText();
        }

        public override int GetItemDataToSave() => IsServer ? ArrowNet.ServerAmmoOf(this) : Ammo;

        public override void LoadItemSaveData(int saveData)
        {
            base.LoadItemSaveData(saveData);
            Ammo = Mathf.Max(0, saveData);
            if (IsServer) ArrowNet.SetServerAmmo(this, Ammo);
            RefreshText();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            ArrowNet.EnsureRegistered();
            if (IsServer) ArrowNet.SetServerAmmo(this, Ammo); // 새 활 = 0 (같은 번호를 쓰던 예전 활의 값이 남지 않게)
        }

        public override void ItemActivate(bool used, bool buttonDown = true)
        {
            base.ItemActivate(used, buttonDown);
            PlayerControllerB p = playerHeldBy;
            if (!buttonDown || p == null || !BowItems.IsLocal(p) || p.isPlayerDead || p.gameplayCamera == null) return;
            float now = Time.time;
            if (now < _nextShot) return;   // 아직 화살을 거는 중
            if (Ammo <= 0)
            {
                // 빈 활: 시위만 삐걱
                _nextShot = now + 0.5f;
                if (_audio != null) _audio.PlayOneShot(JeongmonsterAssets.BowDraw, 0.4f);
                return;
            }
            Ammo--;
            StartReload(true);             // 다음 화살을 다 걸 때까지 못 쏨
            RefreshText();
            Transform cam = p.gameplayCamera.transform;
            ArrowNet.PlayerFire(this, p, cam.position, cam.forward);
        }

        /// <summary>장전 모션 시작. afterShot = 방금 쏨 (시위 떨림부터), 아니면 바로 화살을 꺼내 건다.</summary>
        private void StartReload(bool afterShot)
        {
            float now = Time.time;
            _afterShot = afterShot;
            _reloadStart = now;
            _reloadLength = afterShot ? ShotReloadTime : EquipReloadTime;
            if (afterShot) _releaseTime = now;
            _nockSoundPlayed = false;
            if (BowItems.IsLocal(playerHeldBy)) _nextShot = Mathf.Max(_nextShot, now + _reloadLength);
        }

        /// <summary>다른 플레이어가 이 활을 쐈다 (ArrowNet 이 부름): 소리 + 장전 모션</summary>
        internal void OnRemoteShot()
        {
            PlayTwang();
            StartReload(true);
        }

        /// <summary>장전 수 변경 (서버 확정값 또는 화살을 넣은 직후의 예측값). 빈 활에 화살이 들어오면 건다.</summary>
        internal void SetAmmo(int ammo)
        {
            int old = Ammo;
            Ammo = Mathf.Max(0, ammo);
            if (old <= 0 && Ammo > 0 && isHeld && !isPocketed && !Reloading) StartReload(false);
            RefreshText();
        }

        public override void GrabItem()
        {
            base.GrabItem();
            if (!BowItems.IsLocal(playerHeldBy)) return;
            ArrowNet.SendQuery(this);
            StartCoroutine(AbsorbArrowsSoon());
        }

        /// <summary>활을 주우면 인벤토리에 있던 화살 아이템을 전부 장전</summary>
        private IEnumerator AbsorbArrowsSoon()
        {
            yield return new WaitForSeconds(0.35f);
            PlayerControllerB p = playerHeldBy;
            if (p == null || !BowItems.IsLocal(p) || p.ItemSlots == null) yield break;
            for (int i = 0; i < p.ItemSlots.Length; i++)
            {
                if (p.ItemSlots[i] is ArrowItem arrow)
                {
                    BowItems.LoadArrowIntoBow(p, this, arrow);
                    yield return new WaitForSeconds(0.12f);
                }
            }
        }

        public override void EquipItem()
        {
            base.EquipItem();
            if (Ammo > 0) StartReload(false); // 꺼내면 화살을 걸고 나서 쏠 수 있음
            if (IsServer) ArrowNet.BroadcastAmmo(this); // 집거나 꺼낼 때 모든 클라이언트에 확정 장전 수를 알림
            if (BowItems.IsLocal(playerHeldBy))
            {
                ArrowNet.SendQuery(this);
                SetControlTipsForItem();
            }
        }

        public override void SetControlTipsForItem()
        {
            if (HUDManager.Instance == null) return;
            _shownTip = TipKey();
            string state = Ammo <= 0 ? "Arrows : 0 (empty)" : Reloading ? $"Arrows : {Ammo} (nocking...)" : $"Arrows : {Ammo} (ready)";
            HUDManager.Instance.ChangeControlTipMultiple(new[] { "Shoot : [LMB]", state }, true, itemProperties);
        }

        private int TipKey() => (Ammo <= 0 ? 0 : Reloading ? 1 : 2) + 3 * Mathf.Min(Ammo, 100000);

        private bool HeldByLocal =>
            isHeld && !isPocketed && BowItems.IsLocal(playerHeldBy) && playerHeldBy.currentlyHeldObjectServer == this;

        internal void RefreshText()
        {
            if (_scan != null) _scan.subText = $"Arrows: {Ammo}";
            if (HeldByLocal) SetControlTipsForItem();
        }

        internal void PlayTwang()
        {
            if (_audio == null) return;
            _audio.pitch = Random.Range(0.95f, 1.05f);
            _audio.PlayOneShot(JeongmonsterAssets.BowTwang, 1f);
            WalkieTalkie.TransmitOneShotAudio(_audio, JeongmonsterAssets.BowTwang, 1f);
        }

        private void PlayNock()
        {
            if (_audio == null || JeongmonsterAssets.ArrowNock == null) return;
            _audio.pitch = Random.Range(0.96f, 1.04f);
            _audio.PlayOneShot(JeongmonsterAssets.ArrowNock, 0.9f);
        }

        public override void Update()
        {
            base.Update();
            // 장전이 끝나면 안내 문구를 (nocking...) -> (ready) 로 바꿈
            if (HeldByLocal && TipKey() != _shownTip) SetControlTipsForItem();
        }

        public override void LateUpdate()
        {
            base.LateUpdate();
            // 손 위치는 바닐라가 맞춰 주고, 방향만 시선 방향에 맞춘다 (활은 세우고 살짝 기울임, 화살 나가는 쪽 = 정면)
            HeldPose.Apply(this, new Vector3(0f, 0.05f, 0.02f), new Vector3(0f, 0f, -18f), new Vector3(0f, 0f, -10f));
            UpdateBowVisual();
        }

        // ================================================================ 장전 모션 그리기

        private static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        /// <summary>시위, 시위에 건 화살, 쏜 뒤 활 반동 (활 로컬 좌표: 손잡이 원점, +Z = 화살 나가는 쪽)</summary>
        private void UpdateBowVisual()
        {
            if (_model == null) return;
            float now = Time.time;
            bool held = isHeld && !isPocketed && playerHeldBy != null;
            bool visible = _mainRenderer == null || _mainRenderer.enabled;

            // 쏜 직후 활이 위로 살짝 튐
            float sr = now - _releaseTime;
            float kick = held && sr >= 0f && sr < 0.5f ? Mathf.Exp(-sr * 12f) * Mathf.Clamp01(sr / 0.03f) : 0f;
            _model.localRotation = Quaternion.Euler(-8f * kick, 0f, 0f);

            bool show = false;
            bool onString = false;
            Vector3 restTail = new Vector3(ArrowX, ArrowY, RestZ);
            Vector3 tail = restTail;
            Quaternion rot = Quaternion.identity;
            if (held && Ammo > 0)
            {
                float t = now - _reloadStart;
                float rise0 = _afterShot ? ReleasePhase : 0f;
                float riseLen = Mathf.Max(0.12f, _reloadLength - rise0 - NockPhase - SettlePhase);
                float nock0 = rise0 + riseLen, settle0 = nock0 + NockPhase;
                show = true;
                if (t < 0f || t >= _reloadLength)
                {
                    onString = true;               // 장전 완료: 시위에 걸려 있음
                }
                else if (t < rise0)
                {
                    show = false;                  // 방금 쏨: 아직 새 화살 없음
                }
                else if (t < nock0)
                {
                    // 아래(허리춤 화살통)에서 화살을 꺼내 둥글게 올려 손잡이 위에 얹음
                    float k = Smooth((t - rise0) / riseLen);
                    Vector3 from = new Vector3(ArrowX - 0.07f, -0.55f, RestZ - 0.2f);
                    Vector3 to = restTail + new Vector3(0f, 0f, 0.14f);
                    tail = Vector3.Lerp(from, to, k) + new Vector3(-0.06f, 0f, 0.05f) * Mathf.Sin(k * Mathf.PI);
                    rot = Quaternion.Slerp(Quaternion.Euler(-60f, 12f, 25f), Quaternion.identity, k);
                }
                else if (t < settle0)
                {
                    // 뒤로 밀어서 오늬를 시위에 걸고, 시위를 살짝 당김
                    float k = Smooth((t - nock0) / NockPhase);
                    tail = restTail + new Vector3(0f, 0f, Mathf.Lerp(0.14f, -PullBack, k));
                    onString = tail.z <= RestZ;
                    if (!_nockSoundPlayed)
                    {
                        _nockSoundPlayed = true;
                        PlayNock();
                    }
                }
                else
                {
                    float k = Smooth((t - settle0) / SettlePhase);
                    tail = restTail + new Vector3(0f, 0f, Mathf.Lerp(-PullBack, 0f, k));
                    onString = true;
                }
            }

            // 시위 가운데: 화살이 걸려 있으면 오늬 위치, 아니면 제자리 (쏜 직후에는 떨림)
            Vector3 nock;
            if (show && onString) nock = tail;
            else
            {
                float vib = held && sr >= 0f && sr < 0.6f ? 0.03f * Mathf.Sin(sr * 2f * Mathf.PI * 13f) * Mathf.Exp(-sr * 9f) : 0f;
                nock = BowMeshes.RestNock + new Vector3(0f, 0f, vib);
            }
            if (_stringTop != null) BowItems.PlaceSegmentLocal(_stringTop, BowMeshes.TopTip, nock);
            if (_stringBottom != null) BowItems.PlaceSegmentLocal(_stringBottom, nock, BowMeshes.BottomTip);

            if (_nocked != null)
            {
                bool on = show && visible;
                foreach (Renderer r in _nockedRenderers)
                    if (r != null && r.enabled != on) r.enabled = on;
                if (show)
                {
                    _nocked.localRotation = rot;
                    _nocked.localPosition = tail + rot * new Vector3(0f, 0f, BowMeshes.ArrowHalf);
                }
            }
        }
    }

    /// <summary>들고 있는 활/화살을 바라보는 방향으로 돌린다.</summary>
    internal static class HeldPose
    {
        public static void Apply(GrabbableObject item, Vector3 localOffset, Vector3 firstPersonEuler, Vector3 thirdPersonEuler)
        {
            PlayerControllerB p = item.playerHeldBy;
            if (!item.isHeld || item.isPocketed || p == null || item.parentObject == null || p.gameplayCamera == null) return;
            Transform cam = p.gameplayCamera.transform;
            if (BowItems.IsLocal(p))
            {
                item.transform.rotation = cam.rotation * Quaternion.Euler(firstPersonEuler);
                item.transform.position = item.parentObject.position + cam.rotation * localOffset;
            }
            else
            {
                item.transform.rotation = cam.rotation * Quaternion.Euler(thirdPersonEuler);
            }
        }
    }
}
