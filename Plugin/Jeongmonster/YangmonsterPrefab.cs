using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// Yangmonster 적 프리팹 (공통 부분은 MonsterPrefabBuilder).
    /// 손에 드는 활과 시위에 건 화살은 모양만 있는 오브젝트로, 괴물 루트 아래(크기 조절 안 되는 곳)에 두고
    /// 매 프레임 손 위치에 맞춘다. 진짜 활 아이템은 죽을 때 서버가 따로 떨어뜨린다.
    ///
    /// YangmonsterEnemy
    ///  ├ (공통) ModelRoot, Collision, ScanNode, RadarDot
    ///  ├ YangBow ─ Model (활대) ─ StringTop / StringBottom (시위 두 토막)
    ///  └ YangNockedArrow ─ Model (당기는 동안 보이는 화살)
    /// </summary>
    internal static class YangmonsterPrefab
    {
        public const string BowName = "YangBow";
        public const string NockedArrowName = "YangNockedArrow";

        public static EnemyType Build()
        {
            JeongmonsterConfig cfg = Plugin.Cfg;
            JeongmonsterModelData model = JeongmonsterAssets.Yang.Model;

            EnemyType type = MonsterPrefabBuilder.NewEnemyType("YangmonsterEnemyType", cfg.YangName.Value, cfg.YangPowerLevel.Value,
                                                               JeongmonsterAssets.YangVoices.ToArray());
            MonsterPrefabBuilder.Parts parts = MonsterPrefabBuilder.Build("YangmonsterEnemy", type, model, cfg.YangRoamSpeed.Value,
                                                                          cfg.ScreamDistance.Value, cfg.YangName.Value, "Watch your head");

            int layer = parts.Root.layer;
            var bow = new GameObject(BowName) { layer = layer };
            bow.transform.SetParent(parts.Root.transform, false);
            bow.transform.localScale = Vector3.one * 1.15f;
            BowItems.CreateBowVisual(bow.transform, true);

            var nocked = new GameObject(NockedArrowName) { layer = layer };
            nocked.transform.SetParent(parts.Root.transform, false);
            BowItems.CreateArrowVisual(nocked.transform);
            nocked.SetActive(false);

            YangmonsterAI ai = parts.Root.AddComponent<YangmonsterAI>();
            MonsterPrefabBuilder.Wire(ai, parts, type, cfg.YangHealth.Value, new[] { S("Roaming"), S("Approaching"), S("Shooting") });
            return type;
        }

        private static EnemyBehaviourState S(string name) => MonsterPrefabBuilder.State("yangmonster", name);
    }
}
