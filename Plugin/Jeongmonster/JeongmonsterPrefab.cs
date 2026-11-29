using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// Jeongmonster 적 프리팹과 EnemyType 을 코드로 조립한다 (공통 부분은 MonsterPrefabBuilder).
    ///
    /// Jeongmonster 전용으로 추가하는 것
    ///  - Hand.R ─ ItemHold (빼앗은 폐품을 쥐는 자리)
    ///  - ModelRoot ─ CarryPoint (안아 든 플레이어의 눈 위치)
    /// </summary>
    internal static class JeongmonsterPrefab
    {
        public const string RadarDotName = MonsterPrefabBuilder.RadarDotName;
        public const string VoiceFxName = MonsterPrefabBuilder.VoiceFxName;
        public const float ModelHeight = MonsterPrefabBuilder.ModelHeight;

        public static EnemyType Build()
        {
            JeongmonsterConfig cfg = Plugin.Cfg;
            JeongmonsterModelData model = JeongmonsterAssets.Jeong.Model;

            EnemyType type = MonsterPrefabBuilder.NewEnemyType("JeongmonsterEnemyType", cfg.MonsterName.Value, cfg.PowerLevel.Value,
                                                               new[] { JeongmonsterAssets.Scream });
            MonsterPrefabBuilder.Parts parts = MonsterPrefabBuilder.Build("JeongmonsterEnemy", type, model, cfg.RoamSpeed.Value,
                                                                          cfg.ScreamDistance.Value, cfg.MonsterName.Value,
                                                                          "Hide your scrap... or don't");

            var itemHold = new GameObject("ItemHold").transform;
            itemHold.SetParent(parts.Bone(model, "Hand.R"), false);
            itemHold.localPosition = new Vector3(-0.02f, -0.08f, 0.05f);

            // 안긴 플레이어의 눈(카메라)이 놓일 자리: 괴물 가슴 앞 왼쪽 아래 -> 괴물이 위에서 내려다보게 됨
            var carry = new GameObject("CarryPoint").transform;
            carry.SetParent(parts.ModelRoot, false);
            carry.localPosition = JeongmonsterAI.CarryHeadStare;

            JeongmonsterAI ai = parts.Root.AddComponent<JeongmonsterAI>();
            MonsterPrefabBuilder.Wire(ai, parts, type, cfg.Health.Value, new[]
            {
                S("Roaming"), S("Staring"), S("Stalking"), S("Rushing"), S("EatingScrap"), S("Carrying"), S("Fed"),
                S("Newborn"), S("GivingBirth"), S("Hunting"), S("EatingMonster"),
            });
            return type;
        }

        private static EnemyBehaviourState S(string name) => MonsterPrefabBuilder.State("jeongmonster", name);
    }
}
