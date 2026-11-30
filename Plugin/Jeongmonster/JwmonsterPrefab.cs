using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// Jwmonster 적 프리팹 (공통 부분은 MonsterPrefabBuilder). 보통 체구지만 늘 바닥에 엎드려 기어 다니므로
    /// 충돌 상자/길찾기 높이/스캔 위치는 낮고 길게 (JwmonsterAI.ApplyCrawlSize). 소리는 아직 없음.
    /// </summary>
    internal static class JwmonsterPrefab
    {
        public static EnemyType Build()
        {
            JeongmonsterConfig cfg = Plugin.Cfg;
            JeongmonsterModelData model = JeongmonsterAssets.Jw.Model;

            EnemyType type = MonsterPrefabBuilder.NewEnemyType("JwmonsterEnemyType", cfg.JwName.Value, cfg.JwPowerLevel.Value,
                                                               new[] { JeongmonsterAssets.Silence });
            MonsterPrefabBuilder.Parts parts = MonsterPrefabBuilder.Build("JwmonsterEnemy", type, model, cfg.JwRoamSpeed.Value,
                                                                          cfg.ScreamDistance.Value, cfg.JwName.Value,
                                                                          "Look down. Never turn your back");
            JwmonsterAI ai = parts.Root.AddComponent<JwmonsterAI>();
            MonsterPrefabBuilder.Wire(ai, parts, type, cfg.JwHealth.Value, new[]
            {
                S("Roaming"), S("Stalking"), S("Grabbing"), S("Retreating"),
            });
            JwmonsterAI.ApplyCrawlSize(parts.Root.transform, parts.ModelRoot, 1f);
            return type;
        }

        private static EnemyBehaviourState S(string name) => MonsterPrefabBuilder.State("jwmonster", name);
    }
}
