using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Random = UnityEngine.Random;

namespace JeongmonsterREPO
{
    /// <summary>
    /// (호스트) 레벨마다 각 괴물을 정확히 한 마리씩 소환한다 (리썰 판과 같은 규칙: 게임의 자연 스폰 목록에는 넣지 않음).
    /// 레벨이 시작되고(레벨 생성 완료) 괴물마다 SpawnDelayMin~Max 초 뒤, 플레이어들에게서 먼 레벨 지점에 나타난다.
    /// Jeongmonster 는 그 뒤 다른 적을 잡아먹고 번식해서 늘어난다 (JeongmonsterAI).
    /// </summary>
    internal static class MonsterSpawner
    {
        private static bool _wasGenDone;
        /// <summary>레벨이 바뀔 때마다 1 씩 늘어남 (레벨마다 한 번만 하는 일 확인용)</summary>
        public static int LevelSerial;
        private static float _levelStart;
        private static readonly Dictionary<MonsterKind, float> _due = new Dictionary<MonsterKind, float>();

        public static void Tick()
        {
            if (!MonsterFactory.Built) return;
            bool inLevel;
            try
            {
                inLevel = SemiFunc.RunIsLevel() && SemiFunc.LevelGenDone();
            }
            catch
            {
                return;
            }
            if (!inLevel)
            {
                _wasGenDone = false;
                _due.Clear();
                return;
            }
            if (!_wasGenDone)
            {
                _wasGenDone = true;
                LevelSerial++;
                _levelStart = Time.time;
                ArrowSystem.Clear();
                _due.Clear();
                if (!Net.IsHost) return;
                foreach (MonsterKind k in Enum.GetValues(typeof(MonsterKind)))
                {
                    MonsterCfg c = Plugin.Cfg.For(k);
                    if (!c.Enabled.Value || !MonsterFactory.Setups.ContainsKey(k)) continue;
                    float lo = Mathf.Max(0f, c.SpawnDelayMin.Value), hi = Mathf.Max(lo, c.SpawnDelayMax.Value);
                    _due[k] = _levelStart + Random.Range(lo, hi);
                }
                Plugin.Log.LogInfo("New level: " + string.Join(", ", _due.Select(kv => $"{kv.Key} in {kv.Value - _levelStart:F0}s")));
            }
            if (!Net.IsHost || _due.Count == 0) return;
            foreach (MonsterKind k in _due.Keys.ToList())
            {
                if (Time.time < _due[k]) continue;
                _due.Remove(k);
                Spawn(k, FarPoint(), false);
            }
        }

        /// <summary>플레이어들에게서 먼 레벨 지점 (없으면 아무 지점)</summary>
        public static Vector3 FarPoint()
        {
            List<LevelPoint> pts = SemiFunc.LevelPointsGetAll();
            if (pts == null || pts.Count == 0) return Vector3.zero;
            var players = SemiFunc.PlayerGetList() ?? new List<PlayerAvatar>();
            float Nearest(Vector3 p)
            {
                float d = float.MaxValue;
                foreach (PlayerAvatar pl in players)
                    if (pl != null && !pl.isDisabled) d = Mathf.Min(d, Vector3.Distance(pl.transform.position, p));
                return d;
            }
            var far = pts.Where(p => p != null && !p.Truck && !p.inStartRoom && Nearest(p.transform.position) > 18f).ToList();
            if (far.Count == 0) far = pts.Where(p => p != null).OrderByDescending(p => Nearest(p.transform.position)).Take(5).ToList();
            return far[Random.Range(0, far.Count)].transform.position;
        }

        /// <summary>(호스트) 괴물 한 마리 소환. 반환: 그 괴물의 AI (실패하면 null)</summary>
        public static MonsterAI Spawn(MonsterKind kind, Vector3 position, bool newborn)
        {
            if (!MonsterFactory.Setups.TryGetValue(kind, out EnemySetup setup)) return null;
            try
            {
                List<EnemyParent> spawned = REPOLib.Modules.Enemies.SpawnEnemy(setup, position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), false);
                MonsterAI ai = spawned?.FirstOrDefault()?.GetComponentInChildren<MonsterAI>(true);
                Plugin.Log.LogInfo($"Spawned {kind} at {position}{(newborn ? " (newborn)" : "")}");
                return ai;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Spawning {kind} failed: {e}");
                return null;
            }
        }
    }
}
