using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// 매 판(착륙할 때마다) 시설 안에 Jeongmonster 를 처음 1마리 내보낸다. 호스트에서만 동작.
    /// 게임의 랜덤 스폰 목록에는 등록하지 않으므로, 그 뒤로는 번식(다른 괴물을 먹고 출산)으로만 늘어난다.
    ///
    /// - 착륙 후 GuaranteedSpawnDelayMin ~ Max 초 사이에, 그 판에 아직 한 마리도 없으면 소환
    /// - 비어 있는 실내 환풍구에서 나온다 (환풍구 열리는 소리/애니메이션 포함). 환풍구가 없으면 실내 AI 노드에서.
    /// - 회사 건물처럼 적이 나오지 않는 달에서는 소환하지 않는다.
    /// - 소환한 개체는 실내 몬스터 예산(파워)에 포함된다.
    /// </summary>
    internal class JeongmonsterSpawner : MonoBehaviour
    {
        /// <summary>이번 판에 나온 수 (번식 포함). JeongmonsterAI.Start 가 서버에서 올린다.</summary>
        internal static int SpawnedThisRound;

        private bool _roundActive;
        private bool _done;
        private float _spawnAt;

        public static void Create()
        {
            var go = new GameObject("JeongmonsterSpawner");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<JeongmonsterSpawner>();
        }

        private void Update()
        {
            NetworkManager nm = NetworkManager.Singleton;
            StartOfRound sor = StartOfRound.Instance;
            RoundManager rm = RoundManager.Instance;
            if (nm == null || !nm.IsServer || sor == null || rm == null)
            {
                _roundActive = false;
                return;
            }

            bool landed = sor.shipHasLanded && !sor.inShipPhase && !sor.shipIsLeaving;
            if (!landed)
            {
                if (sor.inShipPhase) _roundActive = false; // 궤도로 돌아오면 다음 판 준비
                return;
            }

            if (!_roundActive)
            {
                // 새 판 시작 (착륙)
                _roundActive = true;
                _done = false;
                SpawnedThisRound = 0;
                float min = Mathf.Max(0f, Plugin.Cfg.GuaranteedSpawnDelayMin.Value);
                float max = Mathf.Max(min, Plugin.Cfg.GuaranteedSpawnDelayMax.Value);
                _spawnAt = Time.time + Random.Range(min, max);
            }

            if (_done || Time.time < _spawnAt || !Plugin.Cfg.GuaranteedSpawn.Value) return;

            if (!rm.dungeonFinishedGeneratingForAllPlayers)
            {
                _spawnAt = Time.time + 2f; // 시설 생성이 끝날 때까지 기다림
                return;
            }
            _done = true;

            if (SpawnedThisRound > 0) return;
            if (rm.currentLevel == null || !rm.currentLevel.spawnEnemiesAndScrap) return;
            // (혹시 다른 모드가 환풍구에 예약해 둔 경우) 이미 나올 예정이면 그걸로 충분
            if (rm.allEnemyVents != null && rm.allEnemyVents.Any(v => v != null && v.occupied && v.enemyType == Plugin.EnemyType)) return;

            try
            {
                SpawnOne(rm);
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError("Guaranteed spawn failed: " + e);
            }
        }

        private static void SpawnOne(RoundManager rm)
        {
            EnemyType type = Plugin.EnemyType;
            if (type == null || type.enemyPrefab == null) return;

            Vector3 pos;
            float yRot;
            EnemyVent vent = null;
            EnemyVent[] vents = (rm.allEnemyVents ?? new EnemyVent[0]).Where(v => v != null && v.floorNode != null).ToArray();
            if (vents.Length > 0)
            {
                EnemyVent[] free = vents.Where(v => !v.occupied).ToArray();
                vent = free.Length > 0 ? free[Random.Range(0, free.Length)] : vents[Random.Range(0, vents.Length)];
                pos = vent.floorNode.position;
                yRot = vent.floorNode.eulerAngles.y;
            }
            else
            {
                GameObject[] nodes = (rm.insideAINodes ?? new GameObject[0]).Where(n => n != null).ToArray();
                if (nodes.Length == 0)
                {
                    Plugin.Log.LogWarning("Guaranteed spawn: this moon has no inside vents or AI nodes.");
                    return;
                }
                pos = nodes[Random.Range(0, nodes.Length)].transform.position;
                yRot = Random.Range(0f, 360f);
            }

            int before = type.numberSpawned;
            rm.SpawnEnemyGameObject(pos, yRot, -1, type);
            if (type.numberSpawned == before) type.numberSpawned++;
            rm.currentEnemyPower += type.PowerLevel;                 // 실내 몬스터 예산에 포함
            if (vent != null)
            {
                try { vent.OpenVentClientRpc(); }
                catch (System.Exception e) { Plugin.Log.LogDebug("OpenVentClientRpc: " + e.Message); }
            }
            Plugin.Log.LogInfo($"Guaranteed spawn: {type.enemyName} at {(vent != null ? "a vent" : "an AI node")} on {rm.currentLevel.PlanetName}.");
        }
    }
}
