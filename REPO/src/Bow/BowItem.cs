using UnityEngine;

namespace JeongmonsterREPO
{
    /// <summary>
    /// 플레이어용 활 (죽은 Yangmonster 가 떨굼). 바닐라 권총 아이템을 틀로 만들어서
    /// 줍기(물리 빔)/들기/인벤토리/사용 키(ItemToggle)는 게임 그대로 쓰고, 쏘는 것만 화살로 바꿨다.
    /// 화살은 활이 향한 쪽(아이템 앞쪽)으로 나간다. 화살 수(기본 3)는 호스트가 세고 모두에게 알린다.
    /// </summary>
    internal class BowItem : MonoBehaviour
    {
        public const string DisplayName = "Bow";

        public Transform Visual, Muzzle;

        private ItemToggle _toggle;
        private PhysGrabObject _pgo;
        private bool _lastToggle;
        private float _nextShot;
        public int Arrows = -1;

        public string Label => $"{DisplayName} ({Mathf.Max(0, Arrows)})";

        /// <summary>프리팹을 만들 때: 활 모양 + 화살 나가는 곳</summary>
        public void BuildVisual()
        {
            int layer = gameObject.layer;
            var vis = new GameObject("BowVisual") { layer = layer };
            vis.transform.SetParent(transform, false);
            vis.transform.localScale = Vector3.one * BowVisuals.UnitScale;
            BowVisuals.CreateBow(vis.transform, false);
            Visual = vis.transform;
            var muzzle = new GameObject("Muzzle") { layer = layer };
            muzzle.transform.SetParent(transform, false);
            muzzle.transform.localPosition = new Vector3(0f, 0f, 0.25f);
            Muzzle = muzzle.transform;
        }

        private void Awake()
        {
            _toggle = GetComponent<ItemToggle>();
            _pgo = GetComponent<PhysGrabObject>();
            if (Visual == null) Visual = transform.Find("BowVisual");
            if (Muzzle == null) Muzzle = transform.Find("Muzzle");
            if (Visual != null) BowVisuals.ApplyMaterials(Visual.gameObject);
            if (Arrows < 0) Arrows = Mathf.Clamp(Plugin.Cfg.ArrowsDropped.Value, 0, 50);
            if (_toggle != null) _lastToggle = _toggle.toggleState;
        }

        private void Update()
        {
            if (_toggle == null) return;
            bool state = _toggle.toggleState;
            if (state == _lastToggle) return;
            _lastToggle = state;
            if (Net.IsHost) TryShoot();   // 사용 키를 누를 때마다 (켜짐/꺼짐 바뀔 때마다) 한 발
        }

        private void TryShoot()
        {
            if (Time.time < _nextShot) return;
            if (Arrows <= 0)
            {
                Net.Send(Net.Op.ArrowCount, 0, Net.Id(this), 0);   // 빈 활 소리
                return;
            }
            _nextShot = Time.time + Mathf.Max(0.2f, Plugin.Cfg.BowShotInterval.Value);
            Arrows--;
            Net.Send(Net.Op.ArrowCount, 0, Net.Id(this), Arrows);
            PlayerAvatar holder = _toggle.playerTogglePhotonID != 0 ? SemiFunc.PlayerAvatarGetFromPhotonID(_toggle.playerTogglePhotonID) : null;
            if (holder == null && _pgo != null) holder = _pgo.lastPlayerGrabbing;
            Transform m = Muzzle != null ? Muzzle : transform;
            ArrowSystem.Fire(Net.Id(this), m.position, m.forward, Mathf.Clamp(Plugin.Cfg.ArrowSpeed.Value, 5f, 200f), holder);
        }

        /// <summary>(모두) 화살 수가 바뀜 (0 이면 빈 활 소리)</summary>
        public void ReceiveArrows(int n)
        {
            bool empty = n <= 0 && Arrows <= 0;
            Arrows = n;
            if (empty) AudioSource.PlayClipAtPoint(MonsterAssets.ArrowNock, transform.position, 0.4f);
        }

        /// <summary>(모두) 이 활로 방금 화살이 나감</summary>
        public void OnShotLocal()
        {
            AudioSource.PlayClipAtPoint(MonsterAssets.BowTwang, transform.position, 0.9f);
        }
    }
}
