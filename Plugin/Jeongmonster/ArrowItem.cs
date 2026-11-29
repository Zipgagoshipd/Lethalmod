using System.Collections;
using GameNetcodeStuff;
using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// 주울 수 있는 화살. 주웠을 때 인벤토리에 활이 있으면 그 활에 바로 장전되고 사라진다 (칸을 차지하지 않음).
    /// 활이 없으면 일반 아이템처럼 들고 다니다가, 활을 주우면 그때 장전된다.
    /// </summary>
    public class ArrowItem : GrabbableObject
    {
        public override void Start()
        {
            BowItems.RuntimeSetup(gameObject);
            base.Start();
            ArrowNet.EnsureRegistered();
        }

        public override void GrabItem()
        {
            base.GrabItem();
            StartCoroutine(MergeSoon());
        }

        private IEnumerator MergeSoon()
        {
            yield return new WaitForSeconds(0.3f);
            PlayerControllerB p = playerHeldBy;
            if (p == null || !isHeld || !BowItems.IsLocal(p)) yield break;
            BowItem bow = BowItems.FindBow(p);
            if (bow != null) BowItems.LoadArrowIntoBow(p, bow, this);
        }

        public override void LateUpdate()
        {
            base.LateUpdate();
            HeldPose.Apply(this, new Vector3(0f, 0.02f, 0.12f), new Vector3(0f, -6f, 0f), Vector3.zero);
        }
    }
}
