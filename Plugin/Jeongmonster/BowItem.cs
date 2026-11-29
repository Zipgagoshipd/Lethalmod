using System.Collections;
using GameNetcodeStuff;
using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// 플레이어가 쓰는 활. 왼쪽 클릭 = 화살 발사 (카메라가 보는 방향).
    /// 장전된 화살 수(Ammo)는 서버가 확정하고 ArrowNet 으로 모두에게 알린다. 우주선에 두면 저장된다.
    /// 화살 판정: 머리 = 즉사, 몸 = 최대 체력의 절반 (플레이어 50) -> 두 대면 죽는다. (ArrowDamage)
    /// </summary>
    public class BowItem : GrabbableObject
    {
        /// <summary>장전된 화살 수</summary>
        internal int Ammo;

        private AudioSource _audio;
        private ScanNodeProperties _scan;
        private float _nextShot;

        public override void Start()
        {
            BowItems.RuntimeSetup(gameObject);
            _audio = GetComponent<AudioSource>();
            _scan = GetComponentInChildren<ScanNodeProperties>();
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
            if (Time.time < _nextShot) return;
            if (Ammo <= 0)
            {
                // 빈 활: 시위만 삐걱
                _nextShot = Time.time + 0.5f;
                if (_audio != null) _audio.PlayOneShot(JeongmonsterAssets.BowDraw, 0.4f);
                return;
            }
            _nextShot = Time.time + Mathf.Max(0.2f, Plugin.Cfg.BowShotInterval.Value);
            Ammo--;
            RefreshText();
            Transform cam = p.gameplayCamera.transform;
            ArrowNet.PlayerFire(this, p, cam.position, cam.forward);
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
            HUDManager.Instance.ChangeControlTipMultiple(new[] { "Shoot : [LMB]", $"Arrows : {Ammo}" }, true, itemProperties);
        }

        internal void RefreshText()
        {
            if (_scan != null) _scan.subText = $"Arrows: {Ammo}";
            if (isHeld && !isPocketed && BowItems.IsLocal(playerHeldBy) && playerHeldBy.currentlyHeldObjectServer == this)
                SetControlTipsForItem();
        }

        internal void PlayTwang()
        {
            if (_audio == null) return;
            _audio.pitch = Random.Range(0.95f, 1.05f);
            _audio.PlayOneShot(JeongmonsterAssets.BowTwang, 1f);
            WalkieTalkie.TransmitOneShotAudio(_audio, JeongmonsterAssets.BowTwang, 1f);
        }

        public override void LateUpdate()
        {
            base.LateUpdate();
            // 손 위치는 바닐라가 맞춰 주고, 방향만 시선 방향에 맞춘다 (활은 세우고 살짝 기울임, 화살 나가는 쪽 = 정면)
            HeldPose.Apply(this, new Vector3(0f, 0.05f, 0.02f), new Vector3(0f, 0f, -18f), new Vector3(0f, 0f, -10f));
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
