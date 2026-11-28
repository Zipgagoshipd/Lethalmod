using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using LethalLib.Modules;
using UnityEngine;

namespace Jeongmonster
{
    /// <summary>
    /// 모드 진입점. 에셋번들/Unity 에디터 없이 실행 중에 적 프리팹을 직접 조립해서 LethalLib 에 등록한다.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(LethalLib.Plugin.ModGUID)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "lethalmod.jeongmonster";
        public const string Name = "Jeongmonster";
        public const string Version = "1.1.1";

        internal static ManualLogSource Log;
        internal static JeongmonsterConfig Cfg;
        internal static EnemyType EnemyType;
        internal static TerminalNode InfoNode;

        private void Awake()
        {
            Log = Logger;
            Cfg = new JeongmonsterConfig(Config);

            try
            {
                string pluginDir = Path.GetDirectoryName(Info.Location);
                JeongmonsterAssets.Load(pluginDir);

                EnemyType = JeongmonsterPrefab.Build();
                InfoNode = CreateInfoNode(Cfg.MonsterName.Value);

                // 게임의 랜덤 스폰 목록에는 넣지 않는다 (LevelTypes.None). 도감/스캔 등록만 LethalLib 에 맡김.
                // -> 매 판 처음 1마리는 JeongmonsterSpawner 가 내보내고, 그 뒤로는 번식으로만 늘어난다.
                Enemies.RegisterEnemy(EnemyType, 0, Levels.LevelTypes.None, InfoNode, (TerminalKeyword)null);

                // 매 판 처음 1마리 (호스트에서만 동작)
                JeongmonsterSpawner.Create();

                Log.LogInfo($"{Name} {Version} loaded. Scream sound: " +
                            (JeongmonsterAssets.Scream != null ? JeongmonsterAssets.Scream.name : "NOT FOUND (put scream.ogg/.wav/.mp3 next to the dll)"));
            }
            catch (Exception e)
            {
                Log.LogError($"Failed to load {Name}: {e}");
            }
        }

        private static TerminalNode CreateInfoNode(string monsterName)
        {
            var node = ScriptableObject.CreateInstance<TerminalNode>();
            node.name = "JeongmonsterFile";
            node.creatureName = monsterName;
            node.clearPreviousText = true;
            node.maxCharactersToType = 35;
            node.displayText =
                monsterName.ToUpperInvariant() + "\n\n" +
                "Sigurd's danger level: 85%\n\n" +
                "Scientific name: Homo cachinnans\n\n" +
                "A disturbingly human creature, exactly as tall as an employee, with a face frozen in a wide, laughing grin. " +
                "It wanders the facility quietly, giggling to itself.\n\n" +
                "It is obsessed with scrap. If you are holding scrap it will SPRINT at you screaming, knock you " +
                "down, rip the scrap out of your hands and eat it right in front of you.\n\n" +
                "If you are NOT holding scrap it simply walks toward you. Do not let it reach you. It will pick you " +
                "up like a bride, stare down into your eyes for a while, and then eat you. Nothing is left behind.\n\n" +
                "Every facility we have visited had one of them inside. At first, exactly one.\n\n" +
                "It also hunts the other creatures in the facility and eats them whole. After a meal it squats down, " +
                "strains, and gives birth to a tiny copy of itself that grows to full size in a few seconds.\n\n" +
                "It is not very durable. A few shovel hits kill it, and stunning it makes it drop whoever it is holding. " +
                "After eating it loses interest for a short while.\n\n" +
                "Sigurd's note: if it starts WALKING toward you, grab some scrap. Losing your loot beats losing your life.\n\n";
            return node;
        }
    }
}
