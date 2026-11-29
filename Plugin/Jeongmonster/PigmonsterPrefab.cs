using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// Pigmonster 적 프리팹 (공통 부분은 MonsterPrefabBuilder).
    /// 모델에는 몸/옷/신발 외에 안경 메쉬(머리 뼈에 붙음)가 하나 더 있다.
    ///
    /// PigmonsterEnemy
    ///  ├ (공통) ModelRoot, Collision(뚱뚱해서 넓게), ScanNode, RadarDot
    ///  └ ... Hand.R ─ ItemHold (주워 먹는 폐품을 쥐는 자리)
    /// </summary>
    internal static class PigmonsterPrefab
    {
        /// <summary>충돌 상자 폭과 길찾기 반지름 (모델 단위). 배가 나와서 다른 괴물보다 넓다.</summary>
        public const float BodyWidth = 0.8f, NavRadius = 0.4f;

        public static EnemyType Build()
        {
            JeongmonsterConfig cfg = Plugin.Cfg;
            JeongmonsterModelData model = JeongmonsterAssets.Pig.Model;

            EnemyType type = MonsterPrefabBuilder.NewEnemyType("PigmonsterEnemyType", cfg.PigName.Value, cfg.PigPowerLevel.Value,
                                                               new[] { JeongmonsterAssets.PigVoice });
            MonsterPrefabBuilder.Parts parts = MonsterPrefabBuilder.Build("PigmonsterEnemy", type, model, cfg.PigRoamSpeed.Value,
                                                                          cfg.ScreamDistance.Value, cfg.PigName.Value,
                                                                          "Don't leave your scrap lying around");

            var itemHold = new GameObject("ItemHold").transform;
            itemHold.SetParent(parts.Bone(model, "Hand.R"), false);
            itemHold.localPosition = new Vector3(-0.02f, -0.08f, 0.05f);

            PigmonsterAI ai = parts.Root.AddComponent<PigmonsterAI>();
            MonsterPrefabBuilder.Wire(ai, parts, type, cfg.PigHealth.Value, new[]
            {
                S("Roaming"), S("Chasing"), S("Charging"), S("Recovering"), S("GoingToFood"), S("Eating"),
            });
            return type;
        }

        private static EnemyBehaviourState S(string name) => MonsterPrefabBuilder.State("pigmonster", name);
    }
}
