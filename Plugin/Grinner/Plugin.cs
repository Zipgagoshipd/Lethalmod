using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using LethalLib.Modules;
using UnityEngine;

namespace Grinner
{
    /// <summary>
    /// 모드 진입점. 에셋번들/Unity 에디터 없이 실행 중에 적 프리팹을 직접 조립해서 LethalLib 에 등록한다.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(LethalLib.Plugin.ModGUID)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "lethalmod.grinner";
        public const string Name = "Grinner";
        public const string Version = "1.0.0";

        internal static ManualLogSource Log;
        internal static GrinnerConfig Cfg;
        internal static EnemyType EnemyType;
        internal static TerminalNode InfoNode;

        private void Awake()
        {
            Log = Logger;
            Cfg = new GrinnerConfig(Config);

            try
            {
                string pluginDir = Path.GetDirectoryName(Info.Location);
                GrinnerAssets.Load(pluginDir);

                EnemyType = GrinnerPrefab.Build();
                InfoNode = CreateInfoNode(Cfg.MonsterName.Value);

                // 실내(시설) 몬스터로 모든 달(모드 달 포함)에 등록
                Enemies.RegisterEnemy(EnemyType, Cfg.SpawnWeight.Value, Levels.LevelTypes.All, InfoNode, (TerminalKeyword)null);

                Log.LogInfo($"{Name} {Version} loaded. Scream sound: " +
                            (GrinnerAssets.Scream != null ? GrinnerAssets.Scream.name : "NOT FOUND (put scream.ogg/.wav/.mp3 next to the dll)"));
            }
            catch (Exception e)
            {
                Log.LogError($"Failed to load {Name}: {e}");
            }
        }

        private static TerminalNode CreateInfoNode(string monsterName)
        {
            var node = ScriptableObject.CreateInstance<TerminalNode>();
            node.name = "GrinnerFile";
            node.creatureName = monsterName;
            node.clearPreviousText = true;
            node.maxCharactersToType = 35;
            node.displayText =
                monsterName.ToUpperInvariant() + "\n\n" +
                "Sigurd's danger level: 85%\n\n" +
                "Scientific name: Homo cachinnans\n\n" +
                "A short, disturbingly human creature with a face frozen in a wide, laughing grin. " +
                "It wanders the facility quietly, giggling to itself.\n\n" +
                "It is obsessed with scrap. If you are holding scrap it will SPRINT at you screaming, knock you " +
                "down, rip the scrap out of your hands and eat it right in front of you.\n\n" +
                "If you are NOT holding scrap it simply walks toward you. Do not let it reach you. It will pick you " +
                "up like a bride, stare down into your eyes for a while, and then eat you. Nothing is left behind.\n\n" +
                "It is not very durable. A few shovel hits kill it, and stunning it makes it drop whoever it is holding. " +
                "After eating it loses interest for a short while.\n\n" +
                "Sigurd's note: if it starts WALKING toward you, grab some scrap. Losing your loot beats losing your life.\n\n";
            return node;
        }
    }
}
