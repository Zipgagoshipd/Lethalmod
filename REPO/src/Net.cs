using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using REPOLib.Modules;
using UnityEngine;

namespace JeongmonsterREPO
{
    /// <summary>
    /// 이 모드의 모든 네트워크 메시지 (REPOLib NetworkedEvent 하나, 싱글플레이에서도 그대로 동작).
    /// 내용: [op, 대상 id, a, b, 위치, 값]. 괴물/플레이어/물건은 멀티에서는 PhotonView ViewID, 싱글에서는 인스턴스 id 로 가리킨다.
    /// 괴물의 판단(상태 바꾸기, 공격 성공 등)은 호스트만 하고, 결과를 모두에게 보낸다.
    /// </summary>
    internal static class Net
    {
        internal enum Op
        {
            State = 1,          // 괴물 상태 바꿈 (a = 상태, b = 대상 플레이어)
            Event = 2,          // 괴물별 사건 (a = 사건 번호, b = 인자, v/f = 위치/값)
            ArrowSpawn = 10,    // 화살 발사 (a = 화살 id, b = 쏜 것(괴물/활) id, v = 시작점, f = 속도, extra = 방향)
            ArrowStick = 11,    // 화살 꽂힘/사라짐 (a = 화살 id, v = 위치, extra = 방향)
            PlayerFx = 20,      // 플레이어 본인에게 효과 (a = 효과 번호, b = 플레이어, v, f)
            HideObject = 30,    // 물건 숨김/다시 보임 (a = 물건, b = 1 보임 / 0 숨김, v = 위치)
            ArrowCount = 40,    // 플레이어 활 화살 수 (a = 활 id, b = 화살 수)
        }

        private static NetworkedEvent _evt;
        private static readonly Dictionary<int, UnityEngine.Object> _local = new Dictionary<int, UnityEngine.Object>();

        public static void Init()
        {
            _evt = new NetworkedEvent("Jeongmonster.Event", OnEvent);
        }

        public static bool Multi => SemiFunc.IsMultiplayer();
        public static bool IsHost => SemiFunc.IsMasterClientOrSingleplayer();

        // ------------------------------------------------------------ id

        /// <summary>네트워크로 보낼 수 있는 id. 멀티 = PhotonView ViewID, 싱글 = 인스턴스 id (같은 게임 안이라 그대로 찾을 수 있음)</summary>
        public static int Id(Component c)
        {
            if (c == null) return 0;
            if (Multi)
            {
                PhotonView pv = c.GetComponent<PhotonView>();
                if (pv == null) pv = c.GetComponentInParent<PhotonView>();
                return pv != null ? pv.ViewID : 0;
            }
            int id = c.GetInstanceID();
            _local[id] = c;
            return id;
        }

        public static T Find<T>(int id) where T : Component
        {
            if (id == 0) return null;
            if (Multi)
            {
                PhotonView pv = PhotonView.Find(id);
                if (pv == null) return null;
                T t = pv.GetComponent<T>();
                if (t == null) t = pv.GetComponentInChildren<T>(true);
                if (t == null) t = pv.GetComponentInParent<T>();
                return t;
            }
            if (_local.TryGetValue(id, out UnityEngine.Object o) && o != null)
            {
                if (o is T direct) return direct;
                if (o is Component c) return c.GetComponent<T>() ?? c.GetComponentInChildren<T>(true);
            }
            return null;
        }

        public static int PlayerId(PlayerAvatar p) => p == null ? 0 : Id(p);
        public static PlayerAvatar FindPlayer(int id) => id == 0 ? null : Find<PlayerAvatar>(id);

        // ------------------------------------------------------------ 보내기 / 받기

        public static void Send(Op op, int target, int a, int b, Vector3 v = default, float f = 0f, Vector3 extra = default)
        {
            object[] data = { (int)op, target, a, b, v, f, extra };
            try
            {
                if (_evt != null) _evt.RaiseEvent(data, NetworkingEvents.RaiseAll, SendOptions.SendReliable);
                else Dispatch(data);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Send {op} failed: {e}");
            }
        }

        private static void OnEvent(EventData e)
        {
            if (e.CustomData is object[] data) Dispatch(data);
        }

        private static void Dispatch(object[] d)
        {
            try
            {
                var op = (Op)(int)d[0];
                int target = (int)d[1], a = (int)d[2], b = (int)d[3];
                var v = (Vector3)d[4];
                float f = (float)d[5];
                var extra = (Vector3)d[6];
                switch (op)
                {
                    case Op.State:
                        Find<MonsterAI>(target)?.ReceiveState(a, b);
                        break;
                    case Op.Event:
                        Find<MonsterAI>(target)?.ReceiveEvent(a, b, v, f);
                        break;
                    case Op.ArrowSpawn:
                        ArrowSystem.Spawn(a, target, v, extra, f, b);
                        break;
                    case Op.ArrowStick:
                        ArrowSystem.Stick(a, v, extra, b);
                        break;
                    case Op.PlayerFx:
                        LocalPlayerFx.Receive(target, a, b, v, f);
                        break;
                    case Op.HideObject:
                        ObjectHider.Receive(a, b != 0, v);
                        break;
                    case Op.ArrowCount:
                        Find<BowItem>(a)?.ReceiveArrows(b);
                        break;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError("Event handling failed: " + ex);
            }
        }
    }

    /// <summary>Pigmonster 가 먹은 귀중품 숨기기/다시 꺼내기 (모든 클라이언트에서 같은 오브젝트를 끈다/켠다)</summary>
    internal static class ObjectHider
    {
        public static void Hide(PhysGrabObject obj) => Net.Send(Net.Op.HideObject, 0, Net.Id(obj), 0);

        public static void Show(PhysGrabObject obj, Vector3 pos) => Net.Send(Net.Op.HideObject, 0, Net.Id(obj), 1, pos);

        public static void Receive(int id, bool show, Vector3 pos)
        {
            PhysGrabObject obj = Net.Find<PhysGrabObject>(id);
            if (obj == null) return;
            if (show)
            {
                obj.transform.position = pos;
                obj.gameObject.SetActive(true);
                if (Net.IsHost && obj.rb != null)
                {
                    obj.Teleport(pos, obj.transform.rotation);
                    obj.rb.velocity = new Vector3(UnityEngine.Random.Range(-2f, 2f), 3.5f, UnityEngine.Random.Range(-2f, 2f));
                }
            }
            else
            {
                obj.gameObject.SetActive(false);
            }
        }
    }
}
