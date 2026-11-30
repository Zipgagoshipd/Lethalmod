using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// Chichimonster 적 프리팹 (공통 부분은 MonsterPrefabBuilder). 보통 체구, 가는 금속테 안경(머리 뼈에 붙음).
    /// 소리는 사용자가 나중에 보내 주기로 해서 아직 없다 (Voice/VoiceFx 소스만 준비돼 있음).
    /// </summary>
    internal static class ChichimonsterPrefab
    {
        public static EnemyType Build()
        {
            JeongmonsterConfig cfg = Plugin.Cfg;
            JeongmonsterModelData model = JeongmonsterAssets.Chichi.Model;

            EnemyType type = MonsterPrefabBuilder.NewEnemyType("ChichimonsterEnemyType", cfg.ChichiName.Value, cfg.ChichiPowerLevel.Value,
                                                               new[] { JeongmonsterAssets.Silence });
            MonsterPrefabBuilder.Parts parts = MonsterPrefabBuilder.Build("ChichimonsterEnemy", type, model, cfg.ChichiRoamSpeed.Value,
                                                                          cfg.ScreamDistance.Value, cfg.ChichiName.Value,
                                                                          "Do not join the dance");
            ChichimonsterAI ai = parts.Root.AddComponent<ChichimonsterAI>();
            MonsterPrefabBuilder.Wire(ai, parts, type, cfg.ChichiHealth.Value, new[] { S("Roaming"), S("Chasing"), S("Dancing") });
            return type;
        }

        private static EnemyBehaviourState S(string name) => MonsterPrefabBuilder.State("chichimonster", name);
    }
}
