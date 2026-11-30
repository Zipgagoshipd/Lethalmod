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
        public const string Version = "1.4.2";

        internal static ManualLogSource Log;
        internal static JeongmonsterConfig Cfg;
        internal static EnemyType EnemyType;
        internal static TerminalNode InfoNode;
        internal static EnemyType YangEnemyType;
        internal static TerminalNode YangInfoNode;
        internal static EnemyType PigEnemyType;
        internal static TerminalNode PigInfoNode;
        internal static EnemyType ChichiEnemyType;
        internal static TerminalNode ChichiInfoNode;
        internal static EnemyType JwEnemyType;
        internal static TerminalNode JwInfoNode;

        /// <summary>이 모드의 괴물 종류인지 (바닐라 효과음 빌려올 때 제외용)</summary>
        internal static bool IsModEnemy(EnemyType t) =>
            t != null && (t == EnemyType || t == YangEnemyType || t == PigEnemyType || t == ChichiEnemyType || t == JwEnemyType);

        /// <summary>이 모드의 괴물인지 (Jeongmonster 가 사냥하지 않는 친구들)</summary>
        internal static bool IsModMonster(EnemyAI e) =>
            e is JeongmonsterAI || e is YangmonsterAI || e is PigmonsterAI || e is ChichimonsterAI || e is JwmonsterAI;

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

                // 활/화살 아이템 (바닥 폐품/상점에는 없음. Yangmonster 가 죽을 때만 떨어짐)
                BowItems.Build();

                // 두 번째 괴물 Yangmonster (궁수). 역시 자연 스폰 없이 매 판 1마리.
                YangEnemyType = YangmonsterPrefab.Build();
                YangInfoNode = CreateYangInfoNode(Cfg.YangName.Value);
                Enemies.RegisterEnemy(YangEnemyType, 0, Levels.LevelTypes.None, YangInfoNode, (TerminalKeyword)null);

                // 세 번째 괴물 Pigmonster (고도비만, 폐품을 주워 먹고 돌진). 역시 자연 스폰 없이 매 판 1마리.
                PigEnemyType = PigmonsterPrefab.Build();
                PigInfoNode = CreatePigInfoNode(Cfg.PigName.Value);
                Enemies.RegisterEnemy(PigEnemyType, 0, Levels.LevelTypes.None, PigInfoNode, (TerminalKeyword)null);

                // 네 번째 괴물 Chichimonster (두 손을 뒷머리에 올리고 게다리춤을 추며 쫓아옴). 매 판 1마리.
                ChichiEnemyType = ChichimonsterPrefab.Build();
                ChichiInfoNode = CreateChichiInfoNode(Cfg.ChichiName.Value);
                Enemies.RegisterEnemy(ChichiEnemyType, 0, Levels.LevelTypes.None, ChichiInfoNode, (TerminalKeyword)null);

                // 다섯 번째 괴물 Jwmonster (바닥을 기어 다니며 발목을 잡고 문다). 매 판 1마리.
                JwEnemyType = JwmonsterPrefab.Build();
                JwInfoNode = CreateJwInfoNode(Cfg.JwName.Value);
                Enemies.RegisterEnemy(JwEnemyType, 0, Levels.LevelTypes.None, JwInfoNode, (TerminalKeyword)null);

                // 매 판 처음 1마리씩 (호스트에서만 동작)
                JeongmonsterSpawner.Create();

                Log.LogInfo($"{Name} {Version} loaded (Jeongmonster + Yangmonster + Pigmonster + Chichimonster + Jwmonster + bow). Scream sound: " +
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
                "Sigurd's note: if it starts WALKING toward you, grab some scrap. Losing your loot beats losing your life.\n\n" +
                "It never touches its friends: the archers (see: Yangmonster), the fat ones (see: Pigmonster), the dancers " +
                "(see: Chichimonster) or the crawlers (see: Jwmonster). Not even when it is starving.\n\n";
            return node;
        }

        private static TerminalNode CreatePigInfoNode(string monsterName)
        {
            var node = ScriptableObject.CreateInstance<TerminalNode>();
            node.name = "PigmonsterFile";
            node.creatureName = monsterName;
            node.clearPreviousText = true;
            node.maxCharactersToType = 35;
            node.displayText =
                monsterName.ToUpperInvariant() + "\n\n" +
                "Sigurd's danger level: 60%\n\n" +
                "Scientific name: Homo porcus\n\n" +
                "An enormously fat creature in glasses with a wide, toothy smile. It grunts the same sound over and over, " +
                "every two seconds, so you will always know where it is.\n\n" +
                "It is always hungry. It waddles around the facility looking for scrap lying on the floor, picks it up and " +
                "EATS it. The scrap is gone. Every meal makes it a little bigger and a little tougher.\n\n" +
                "It is slow, but do not let it get close. When it sees you it leans back, snorts and paws the floor, " +
                "then throws its whole belly at you at full speed. A hit knocks you across the room and hurts badly. " +
                "Even a casual bump of its belly pushes you away.\n\n" +
                "After a charge it has to stop and catch its breath. That is your chance.\n\n" +
                "It takes a lot of hits to bring down, but whatever it ate comes back out when it dies, same value.\n\n" +
                "Every facility we have visited had exactly one of them.\n\n" +
                "Sigurd's note: when it snorts, MOVE SIDEWAYS. Do not leave your loot on the floor.\n\n";
            return node;
        }

        private static TerminalNode CreateChichiInfoNode(string monsterName)
        {
            var node = ScriptableObject.CreateInstance<TerminalNode>();
            node.name = "ChichimonsterFile";
            node.creatureName = monsterName;
            node.clearPreviousText = true;
            node.maxCharactersToType = 35;
            node.displayText =
                monsterName.ToUpperInvariant() + "\n\n" +
                "Sigurd's danger level: 50%\n\n" +
                "Scientific name: Homo saltans\n\n" +
                "A creature in round glasses that keeps both hands behind its head, as if surrendering. It is not surrendering. " +
                "It never stops dancing: knees bent wide, flapping its legs in and out like a crab.\n\n" +
                "When it sees you it comes at you sideways, zigzagging left and right to the beat, which makes it hard to hit.\n\n" +
                "If it reaches you, its dance is contagious. You put your hands up and drop whatever you are holding, " +
                "your head spins and your legs stop listening to you for a few seconds. It then does a little victory dance " +
                "right next to you before it comes for you again.\n\n" +
                "It is not very tough. A few shovel hits put an end to the party.\n\n" +
                "Every facility we have visited had exactly one of them.\n\n" +
                "Sigurd's note: do not run in a straight line from it, and do not let it get close while you carry the good stuff.\n\n";
            return node;
        }

        private static TerminalNode CreateJwInfoNode(string monsterName)
        {
            var node = ScriptableObject.CreateInstance<TerminalNode>();
            node.name = "JwmonsterFile";
            node.creatureName = monsterName;
            node.clearPreviousText = true;
            node.maxCharactersToType = 35;
            node.displayText =
                monsterName.ToUpperInvariant() + "\n\n" +
                "Sigurd's danger level: 65%\n\n" +
                "Scientific name: Homo reptans\n\n" +
                "A creature with round glasses and a thin mustache that never stands up. It scuttles across the floor on its " +
                "hands and the tips of its toes like a spider, body hanging low, elbows and knees jutting up, head raised, " +
                "watching you. It moves in jerky bursts, freezes, snaps its head sideways, then darts forward again.\n\n" +
                "It is shy. While you look at it, it creeps toward you slowly. The moment you turn your back, it skitters " +
                "across the floor terrifyingly fast, and when it gets close it pounces.\n\n" +
                "If it reaches you it grabs your ankle. You cannot walk away while it holds on, and it bites. " +
                "Hit it and it lets go at once. After a grab it crawls away into the dark for a few seconds, then comes back.\n\n" +
                "It is low to the ground and hard to see behind furniture. Look down.\n\n" +
                "Every facility we have visited had exactly one of them.\n\n" +
                "Sigurd's note: keep your eyes on it and walk backwards. Never turn around.\n\n";
            return node;
        }

        private static TerminalNode CreateYangInfoNode(string monsterName)
        {
            var node = ScriptableObject.CreateInstance<TerminalNode>();
            node.name = "YangmonsterFile";
            node.creatureName = monsterName;
            node.clearPreviousText = true;
            node.maxCharactersToType = 35;
            node.displayText =
                monsterName.ToUpperInvariant() + "\n\n" +
                "Sigurd's danger level: 70%\n\n" +
                "Scientific name: Homo sagittarius\n\n" +
                "A thin creature with a blank, staring face that carries a bow everywhere it goes. It never stops talking. " +
                "The same three phrases, over and over, with a short pause in between.\n\n" +
                "When it sees you it walks closer, stops, slowly draws its bow and shoots. " +
                "A shot to the head is instantly fatal. Two shots anywhere else will also kill you.\n\n" +
                "It is extremely fragile: a single hit of anything kills it. When it dies it drops its bow and three arrows. " +
                "The bow works for us too, with the same rules: headshots kill anything instantly, " +
                "two body shots kill anything. Pick up arrows to load them into the bow.\n\n" +
                "Every facility we have visited had exactly one of them.\n\n" +
                "Sigurd's note: watch for the bow being drawn, then MOVE. It does not lead its shots very well.\n\n";
            return node;
        }
    }
}
