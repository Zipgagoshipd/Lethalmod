using GameNetcodeStuff;
using Unity.Collections;
using Unity.Netcode;

namespace Jeongmonster
{
    /// <summary>
    /// 괴물 전용 네트워크 메시지 (Netcode 의 Named Message 사용 -> NetcodePatcher 없이 동작).
    ///
    /// 클라이언트 -> 서버 : RequestCarry(플레이어 번호), TakeScrap(플레이어 번호, 아이템 NetworkObjectId)
    ///                      피해자 본인의 클라이언트만 보낼 수 있다 (서버가 보낸 사람을 확인).
    /// 서버 -> 모두      : BeginCarry, BeginEatScrap, CancelCarry, BeginEatMonster
    ///                      PigBeginEat(아이템), PigEndEat(먹은 개수, 못 먹었으면 -1) - Pigmonster 가 바닥 폐품을 먹을 때
    ///                      ChichiCatch(플레이어) - Chichimonster 가 춤추며 플레이어를 붙잡음 (그 플레이어가 피해/어지럼증)
    ///                      JwGrab(플레이어), JwRelease - Jwmonster 가 발목을 잡음 / 놓음
    /// </summary>
    internal static class JeongmonsterNet
    {
        private const string MessageName = "Jeongmonster.Net.v1";

        public enum Op : byte
        {
            RequestCarry = 1,
            TakeScrap = 2,
            BeginCarry = 10,
            BeginEatScrap = 11,
            CancelCarry = 12,
            BeginEatMonster = 13,
            PigBeginEat = 20,
            PigEndEat = 21,
            ChichiCatch = 22,
            JwGrab = 23,
            JwRelease = 24,
        }

        private static CustomMessagingManager _registeredOn;

        public static void EnsureRegistered()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.CustomMessagingManager == null) return;
            if (_registeredOn == nm.CustomMessagingManager) return;
            nm.CustomMessagingManager.RegisterNamedMessageHandler(MessageName, OnMessage);
            _registeredOn = nm.CustomMessagingManager;
        }

        // ------------------------------------------------------------------ 보내기

        public static void SendToServer(Op op, JeongmonsterAI ai, int playerIndex, ulong arg = 0)
        {
            EnsureRegistered();
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || ai == null || ai.NetworkObject == null) return;
            if (nm.IsServer)
            {
                HandleServer(nm.LocalClientId, op, ai.NetworkObjectId, playerIndex, arg);
                return;
            }
            using (var w = new FastBufferWriter(32, Allocator.Temp))
            {
                Write(w, op, ai.NetworkObjectId, playerIndex, arg);
                nm.CustomMessagingManager.SendNamedMessage(MessageName, NetworkManager.ServerClientId, w);
            }
        }

        /// <summary>서버 전용: 모든 클라이언트(호스트 자신 포함)에게 알린다.</summary>
        public static void Broadcast(Op op, EnemyAI ai, int playerIndex, ulong arg = 0)
        {
            EnsureRegistered();
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;
            HandleClient(op, ai.NetworkObjectId, playerIndex, arg);
            using (var w = new FastBufferWriter(32, Allocator.Temp))
            {
                Write(w, op, ai.NetworkObjectId, playerIndex, arg);
                foreach (ulong id in nm.ConnectedClientsIds)
                {
                    if (id == nm.LocalClientId) continue;
                    nm.CustomMessagingManager.SendNamedMessage(MessageName, id, w);
                }
            }
        }

        private static void Write(FastBufferWriter w, Op op, ulong enemyId, int playerIndex, ulong arg)
        {
            w.WriteValueSafe((byte)op);
            w.WriteValueSafe(enemyId);
            w.WriteValueSafe(playerIndex);
            w.WriteValueSafe(arg);
        }

        // ------------------------------------------------------------------받기

        private static void OnMessage(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out byte op);
            r.ReadValueSafe(out ulong enemyId);
            r.ReadValueSafe(out int playerIndex);
            r.ReadValueSafe(out ulong arg);
            NetworkManager nm = NetworkManager.Singleton;
            if (op < 10)
            {
                if (nm != null && nm.IsServer) HandleServer(sender, (Op)op, enemyId, playerIndex, arg);
            }
            else if (sender == NetworkManager.ServerClientId)
            {
                HandleClient((Op)op, enemyId, playerIndex, arg);
            }
        }

        private static JeongmonsterAI FindAI(ulong enemyId)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null) return null;
            if (!nm.SpawnManager.SpawnedObjects.TryGetValue(enemyId, out NetworkObject no) || no == null) return null;
            return no.GetComponent<JeongmonsterAI>();
        }

        public static EnemyAI FindEnemy(ulong id)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null) return null;
            if (!nm.SpawnManager.SpawnedObjects.TryGetValue(id, out NetworkObject no) || no == null) return null;
            return no.GetComponentInChildren<EnemyAI>();
        }

        public static GrabbableObject FindItem(ulong itemId)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null) return null;
            if (!nm.SpawnManager.SpawnedObjects.TryGetValue(itemId, out NetworkObject no) || no == null) return null;
            return no.GetComponent<GrabbableObject>();
        }

        public static PlayerControllerB Player(int index)
        {
            var all = StartOfRound.Instance != null ? StartOfRound.Instance.allPlayerScripts : null;
            return all != null && index >= 0 && index < all.Length ? all[index] : null;
        }

        private static void HandleServer(ulong sender, Op op, ulong enemyId, int playerIndex, ulong arg)
        {
            JeongmonsterAI ai = FindAI(enemyId);
            PlayerControllerB player = Player(playerIndex);
            if (ai == null || player == null) return;
            // 피해자 본인만 자기 자신에 대한 요청을 보낼 수 있다
            if (player.actualClientId != sender) return;
            switch (op)
            {
                case Op.RequestCarry:
                    ai.ServerTryBeginCarry(player);
                    break;
                case Op.TakeScrap:
                    ai.ServerTryBeginEatScrap(player, FindItem(arg));
                    break;
            }
        }

        private static void HandleClient(Op op, ulong enemyId, int playerIndex, ulong arg)
        {
            if (op == Op.ChichiCatch)
            {
                if (FindEnemy(enemyId) is ChichimonsterAI chichi) chichi.CatchLocal(Player(playerIndex));
                return;
            }
            if (op == Op.JwGrab || op == Op.JwRelease)
            {
                if (!(FindEnemy(enemyId) is JwmonsterAI jw)) return;
                if (op == Op.JwGrab) jw.GrabLocal(Player(playerIndex));
                else jw.ReleaseLocal();
                return;
            }
            if (op == Op.PigBeginEat || op == Op.PigEndEat)
            {
                if (!(FindEnemy(enemyId) is PigmonsterAI pig)) return;
                if (op == Op.PigBeginEat) pig.BeginEatLocal(FindItem(arg));
                else pig.EndEatLocal(playerIndex >= 0, playerIndex);
                return;
            }
            JeongmonsterAI ai = FindAI(enemyId);
            if (ai == null) return;
            switch (op)
            {
                case Op.BeginCarry:
                    ai.BeginCarryLocal(Player(playerIndex));
                    break;
                case Op.BeginEatScrap:
                    ai.BeginEatScrapLocal(Player(playerIndex), FindItem(arg));
                    break;
                case Op.CancelCarry:
                    ai.ReleaseCarriedPlayer(true);
                    break;
                case Op.BeginEatMonster:
                    ai.BeginEatMonsterLocal(FindEnemy(arg));
                    break;
            }
        }
    }
}
