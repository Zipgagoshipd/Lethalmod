using System;
using System.Collections.Generic;
using GameNetcodeStuff;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// 활/화살 네트워크 메시지 (Named Message -> NetcodePatcher 없이 동작).
    ///
    /// 클라이언트 -> 서버
    ///   PlayerFire  : 플레이어가 활을 쏨 (서버가 장전 수 확인 후 다른 사람들에게 Launch)
    ///   MonsterFire : (서버가 아닌 곳에서 Yangmonster AI 가 돌 때) Yangmonster 가 쏨
    ///   HitEnemy    : 쏜 사람이 판단한 괴물 명중 (서버가 피해 적용)
    ///   HitMe       : 맞은 플레이어 본인이 판단한 명중 (피해는 이미 본인이 받음, 화살 위치만 알림)
    ///   Merge       : 화살 아이템을 활에 장전
    ///   Query       : 활 장전 수를 다시 알려 달라 (활을 집거나 꺼낼 때)
    /// 서버 -> 모두
    ///   Launch (화살 날리기), Stop (화살 멈춤/박힘), Ammo (활 장전 수)
    /// 장전 수는 서버의 ServerAmmo 가 확정값이고, 각 BowItem.Ammo 는 화면 표시용이다.
    /// </summary>
    internal static class ArrowNet
    {
        private const string MessageName = "Jeongmonster.Arrow.v1";

        private enum Op : byte
        {
            PlayerFire = 1,
            MonsterFire = 2,
            HitEnemy = 3,
            HitMe = 4,
            Merge = 5,
            Query = 6,
            Launch = 10,
            Stop = 11,
            Ammo = 12,
        }

        public const byte ShooterPlayer = 0, ShooterMonster = 1;
        public const byte StopWorld = 0, StopPlayer = 1, StopEnemy = 2, StopVanish = 3;

        /// <summary>모든 화살 공통 중력 (게임 단위/초²). 화살 궤적이 모든 클라이언트에서 같도록 고정값.</summary>
        public const float Gravity = 5f;

        private class Flight
        {
            public byte ShooterKind;
            public ulong ShooterId;
            public ulong Authority;
            public float Time;
            public bool Done;
        }

        private static readonly Dictionary<ulong, Flight> Flights = new Dictionary<ulong, Flight>();
        private static readonly Dictionary<ulong, int> ServerAmmo = new Dictionary<ulong, int>();
        private static CustomMessagingManager _registeredOn;
        private static uint _counter;

        public static void EnsureRegistered()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.CustomMessagingManager == null) return;
            if (_registeredOn == nm.CustomMessagingManager) return;
            nm.CustomMessagingManager.RegisterNamedMessageHandler(MessageName, OnMessage);
            _registeredOn = nm.CustomMessagingManager;
            Flights.Clear();
            ServerAmmo.Clear();
        }

        private static ulong NewId()
        {
            NetworkManager nm = NetworkManager.Singleton;
            ulong client = nm != null ? nm.LocalClientId : 0;
            return (client << 32) | ++_counter;
        }

        private static int PlayerIndex(PlayerControllerB p) => JeongmonsterAI.PlayerIndex(p);

        // ================================================================ 장전 수 (서버)

        public static int ServerAmmoOf(BowItem bow)
        {
            if (bow == null) return 0;
            if (!ServerAmmo.TryGetValue(bow.NetworkObjectId, out int a))
            {
                a = Mathf.Max(0, bow.Ammo); // 저장 파일에서 불러온 값 (또는 새 활 = 0)
                ServerAmmo[bow.NetworkObjectId] = a;
            }
            return a;
        }

        public static void SetServerAmmo(BowItem bow, int ammo)
        {
            if (bow == null || bow.NetworkObject == null || !bow.NetworkObject.IsSpawned) return;
            ServerAmmo[bow.NetworkObjectId] = Mathf.Max(0, ammo);
        }

        public static void BroadcastAmmo(BowItem bow)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || bow == null || bow.NetworkObject == null || !bow.NetworkObject.IsSpawned) return;
            int a = ServerAmmoOf(bow);
            Broadcast(w =>
            {
                w.WriteValueSafe((byte)Op.Ammo);
                w.WriteValueSafe(bow.NetworkObjectId);
                w.WriteValueSafe(a);
            }, null);
        }

        // ================================================================ 보내기 (게임 코드에서 부름)

        /// <summary>로컬 플레이어가 활을 쏨: 내 화면에는 바로 날리고 서버에 알린다.</summary>
        public static void PlayerFire(BowItem bow, PlayerControllerB p, Vector3 origin, Vector3 dir)
        {
            EnsureRegistered();
            ulong id = NewId();
            float speed = Mathf.Clamp(Plugin.Cfg.ArrowSpeed.Value, 5f, 200f);
            int idx = PlayerIndex(p);
            ArrowProjectile.Launch(id, origin, dir, speed, Gravity, idx, null, true);
            bow.PlayTwang();
            ToServer(w =>
            {
                w.WriteValueSafe((byte)Op.PlayerFire);
                w.WriteValueSafe(bow.NetworkObjectId);
                w.WriteValueSafe(id);
                w.WriteValueSafe(origin);
                w.WriteValueSafe(dir);
                w.WriteValueSafe(idx);
                w.WriteValueSafe(speed);
            });
        }

        /// <summary>Yangmonster AI(오너)가 쏨</summary>
        public static void MonsterFire(YangmonsterAI yang, Vector3 origin, Vector3 dir, float speed)
        {
            EnsureRegistered();
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || yang == null || yang.NetworkObject == null) return;
            if (nm.IsServer)
            {
                ServerMonsterFire(yang, origin, dir, speed);
                return;
            }
            ToServer(w =>
            {
                w.WriteValueSafe((byte)Op.MonsterFire);
                w.WriteValueSafe(yang.NetworkObjectId);
                w.WriteValueSafe(origin);
                w.WriteValueSafe(dir);
                w.WriteValueSafe(speed);
            });
        }

        public static void ReportEnemyHit(ulong arrowId, EnemyAI e, bool head, Vector3 point, Vector3 dir)
        {
            if (e == null || e.NetworkObject == null) return;
            ToServer(w =>
            {
                w.WriteValueSafe((byte)Op.HitEnemy);
                w.WriteValueSafe(arrowId);
                w.WriteValueSafe(e.NetworkObjectId);
                w.WriteValueSafe(head);
                w.WriteValueSafe(point);
                w.WriteValueSafe(dir);
            });
        }

        public static void ReportHitMe(ulong arrowId, Vector3 point, PlayerControllerB me)
        {
            int idx = PlayerIndex(me);
            ToServer(w =>
            {
                w.WriteValueSafe((byte)Op.HitMe);
                w.WriteValueSafe(arrowId);
                w.WriteValueSafe(point);
                w.WriteValueSafe(idx);
            });
        }

        public static void SendQuery(BowItem bow)
        {
            if (bow == null || bow.NetworkObject == null || !bow.NetworkObject.IsSpawned) return;
            ToServer(w =>
            {
                w.WriteValueSafe((byte)Op.Query);
                w.WriteValueSafe(bow.NetworkObjectId);
            });
        }

        public static void SendMerge(BowItem bow)
        {
            if (bow == null || bow.NetworkObject == null) return;
            ToServer(w =>
            {
                w.WriteValueSafe((byte)Op.Merge);
                w.WriteValueSafe(bow.NetworkObjectId);
            });
        }

        // ================================================================ 서버 처리

        private static void ServerMonsterFire(YangmonsterAI yang, Vector3 origin, Vector3 dir, float speed)
        {
            NetworkManager nm = NetworkManager.Singleton;
            ulong id = NewId();
            ArrowProjectile.Launch(id, origin, dir, speed, Gravity, -1, yang, true); // 괴물 명중은 서버가 판단
            yang.OnShotLocal();
            Flights[id] = new Flight { ShooterKind = ShooterMonster, ShooterId = yang.NetworkObjectId, Authority = nm.LocalClientId, Time = Time.time };
            SendLaunch(id, origin, dir, speed, ShooterMonster, yang.NetworkObjectId, nm.LocalClientId);
        }

        private static void SendLaunch(ulong id, Vector3 origin, Vector3 dir, float speed, byte kind, ulong shooterId, ulong except)
        {
            Broadcast(w =>
            {
                w.WriteValueSafe((byte)Op.Launch);
                w.WriteValueSafe(id);
                w.WriteValueSafe(origin);
                w.WriteValueSafe(dir);
                w.WriteValueSafe(speed);
                w.WriteValueSafe(kind);
                w.WriteValueSafe(shooterId);
            }, except);
        }

        private static void SendStop(ulong id, Vector3 point, byte kind, ulong attachId, ulong? except, ulong? onlyTo = null)
        {
            Action<FastBufferWriter> write = w =>
            {
                w.WriteValueSafe((byte)Op.Stop);
                w.WriteValueSafe(id);
                w.WriteValueSafe(point);
                w.WriteValueSafe(kind);
                w.WriteValueSafe(attachId);
            };
            if (onlyTo.HasValue) SendTo(onlyTo.Value, write);
            else Broadcast(write, except);
        }

        private static void CleanupFlights()
        {
            if (Flights.Count < 64) return;
            var old = new List<ulong>();
            foreach (KeyValuePair<ulong, Flight> kv in Flights)
                if (Time.time - kv.Value.Time > 15f) old.Add(kv.Key);
            foreach (ulong k in old) Flights.Remove(k);
        }

        private static void HandleServer(ulong sender, Op op, FastBufferReader r)
        {
            NetworkManager nm = NetworkManager.Singleton;
            switch (op)
            {
                case Op.PlayerFire:
                {
                    r.ReadValueSafe(out ulong bowId);
                    r.ReadValueSafe(out ulong id);
                    r.ReadValueSafe(out Vector3 origin);
                    r.ReadValueSafe(out Vector3 dir);
                    r.ReadValueSafe(out int idx);
                    r.ReadValueSafe(out float speed);
                    var bow = JeongmonsterNet.FindItem(bowId) as BowItem;
                    PlayerControllerB p = JeongmonsterNet.Player(idx);
                    int ammo = ServerAmmoOf(bow);
                    if (bow == null || p == null || p.actualClientId != sender || ammo <= 0)
                    {
                        SendStop(id, origin, StopVanish, 0, null, sender); // 쏠 수 없었음 -> 쏜 사람 화면의 화살 취소
                        if (bow != null) BroadcastAmmo(bow);
                        return;
                    }
                    SetServerAmmo(bow, ammo - 1);
                    CleanupFlights();
                    Flights[id] = new Flight { ShooterKind = ShooterPlayer, ShooterId = (ulong)idx, Authority = sender, Time = Time.time };
                    SendLaunch(id, origin, dir, Mathf.Clamp(speed, 5f, 200f), ShooterPlayer, (ulong)idx, sender);
                    BroadcastAmmo(bow);
                    break;
                }
                case Op.MonsterFire:
                {
                    r.ReadValueSafe(out ulong yangId);
                    r.ReadValueSafe(out Vector3 origin);
                    r.ReadValueSafe(out Vector3 dir);
                    r.ReadValueSafe(out float speed);
                    var yang = JeongmonsterNet.FindEnemy(yangId) as YangmonsterAI;
                    if (yang == null || yang.isEnemyDead || yang.OwnerClientId != sender) return;
                    ServerMonsterFire(yang, origin, dir, speed);
                    break;
                }
                case Op.HitEnemy:
                {
                    r.ReadValueSafe(out ulong id);
                    r.ReadValueSafe(out ulong enemyId);
                    r.ReadValueSafe(out bool head);
                    r.ReadValueSafe(out Vector3 point);
                    r.ReadValueSafe(out Vector3 dir);
                    if (!Flights.TryGetValue(id, out Flight f) || f.Done || f.Authority != sender) return;
                    f.Done = true;
                    EnemyAI e = JeongmonsterNet.FindEnemy(enemyId);
                    if (e == null) return;
                    ArrowDamage.ServerHitEnemy(e, head, dir);
                    SendStop(id, point, StopEnemy, enemyId, sender);
                    break;
                }
                case Op.HitMe:
                {
                    r.ReadValueSafe(out ulong id);
                    r.ReadValueSafe(out Vector3 point);
                    r.ReadValueSafe(out int idx);
                    PlayerControllerB p = JeongmonsterNet.Player(idx);
                    if (p == null || p.actualClientId != sender) return;
                    if (Flights.TryGetValue(id, out Flight f)) f.Done = true;
                    SendStop(id, point, StopPlayer, (ulong)idx, sender);
                    break;
                }
                case Op.Merge:
                {
                    r.ReadValueSafe(out ulong bowId);
                    var bow = JeongmonsterNet.FindItem(bowId) as BowItem;
                    if (bow == null) return;
                    SetServerAmmo(bow, ServerAmmoOf(bow) + 1);
                    BroadcastAmmo(bow);
                    break;
                }
                case Op.Query:
                {
                    r.ReadValueSafe(out ulong bowId);
                    if (JeongmonsterNet.FindItem(bowId) is BowItem bow) BroadcastAmmo(bow);
                    break;
                }
            }
        }

        // ================================================================ 클라이언트 처리

        private static void HandleClient(Op op, FastBufferReader r)
        {
            switch (op)
            {
                case Op.Launch:
                {
                    r.ReadValueSafe(out ulong id);
                    r.ReadValueSafe(out Vector3 origin);
                    r.ReadValueSafe(out Vector3 dir);
                    r.ReadValueSafe(out float speed);
                    r.ReadValueSafe(out byte kind);
                    r.ReadValueSafe(out ulong shooterId);
                    if (kind == ShooterMonster)
                    {
                        var yang = JeongmonsterNet.FindEnemy(shooterId) as YangmonsterAI;
                        ArrowProjectile.Launch(id, origin, dir, speed, Gravity, -1, yang, false);
                        if (yang != null) yang.OnShotLocal();
                    }
                    else
                    {
                        PlayerControllerB p = JeongmonsterNet.Player((int)shooterId);
                        ArrowProjectile.Launch(id, origin, dir, speed, Gravity, (int)shooterId, null, false);
                        if (p != null && p.currentlyHeldObjectServer is BowItem bow) bow.PlayTwang();
                    }
                    break;
                }
                case Op.Stop:
                {
                    r.ReadValueSafe(out ulong id);
                    r.ReadValueSafe(out Vector3 point);
                    r.ReadValueSafe(out byte kind);
                    r.ReadValueSafe(out ulong attachId);
                    ArrowProjectile.RemoteStop(id, point, kind, attachId);
                    break;
                }
                case Op.Ammo:
                {
                    r.ReadValueSafe(out ulong bowId);
                    r.ReadValueSafe(out int ammo);
                    if (JeongmonsterNet.FindItem(bowId) is BowItem bow)
                    {
                        bow.Ammo = ammo;
                        bow.RefreshText();
                    }
                    break;
                }
            }
        }

        // ================================================================ 전송 도우미

        private static void OnMessage(ulong sender, FastBufferReader r)
        {
            try
            {
                r.ReadValueSafe(out byte op);
                NetworkManager nm = NetworkManager.Singleton;
                if (op < 10)
                {
                    if (nm != null && nm.IsServer) HandleServer(sender, (Op)op, r);
                }
                else if (sender == NetworkManager.ServerClientId)
                {
                    HandleClient((Op)op, r);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Arrow message error: " + e.Message);
            }
        }

        private static void ToServer(Action<FastBufferWriter> write)
        {
            EnsureRegistered();
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.CustomMessagingManager == null) return;
            using (var w = new FastBufferWriter(128, Allocator.Temp))
            {
                write(w);
                if (nm.IsServer)
                {
                    using (var r = new FastBufferReader(w, Allocator.Temp))
                        OnLocal(nm.LocalClientId, r, true);
                }
                else
                {
                    nm.CustomMessagingManager.SendNamedMessage(MessageName, NetworkManager.ServerClientId, w);
                }
            }
        }

        private static void SendTo(ulong client, Action<FastBufferWriter> write)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.CustomMessagingManager == null) return;
            using (var w = new FastBufferWriter(128, Allocator.Temp))
            {
                write(w);
                if (client == nm.LocalClientId)
                {
                    using (var r = new FastBufferReader(w, Allocator.Temp))
                        OnLocal(NetworkManager.ServerClientId, r, false);
                }
                else
                {
                    nm.CustomMessagingManager.SendNamedMessage(MessageName, client, w);
                }
            }
        }

        /// <summary>서버 전용: 모든 클라이언트에게 (except 는 빼고). 호스트 자신도 포함.</summary>
        private static void Broadcast(Action<FastBufferWriter> write, ulong? except)
        {
            EnsureRegistered();
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || nm.CustomMessagingManager == null) return;
            using (var w = new FastBufferWriter(128, Allocator.Temp))
            {
                write(w);
                foreach (ulong id in nm.ConnectedClientsIds)
                {
                    if (except.HasValue && id == except.Value) continue;
                    if (id == nm.LocalClientId)
                    {
                        using (var r = new FastBufferReader(w, Allocator.Temp))
                            OnLocal(NetworkManager.ServerClientId, r, false);
                    }
                    else
                    {
                        nm.CustomMessagingManager.SendNamedMessage(MessageName, id, w);
                    }
                }
            }
        }

        private static void OnLocal(ulong sender, FastBufferReader r, bool toServer)
        {
            try
            {
                r.ReadValueSafe(out byte op);
                if (toServer) HandleServer(sender, (Op)op, r);
                else HandleClient((Op)op, r);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Arrow message error: " + e.Message);
            }
        }
    }
}
