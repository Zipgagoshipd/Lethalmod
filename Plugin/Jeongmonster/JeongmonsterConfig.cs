using BepInEx.Configuration;

namespace Jeongmonster
{
    /// <summary>
    /// BepInEx/config/lethalmod.jeongmonster.cfg 로 저장되는 설정.
    /// 괴물 AI 는 호스트가 돌리므로 속도/체력 같은 값은 호스트 설정이 적용된다. 모든 플레이어가 같은 설정을 쓰는 걸 권장.
    /// </summary>
    internal class JeongmonsterConfig
    {
        public readonly ConfigEntry<string> MonsterName;
        public readonly ConfigEntry<int> SpawnWeight;
        public readonly ConfigEntry<int> MaxCount;
        public readonly ConfigEntry<float> PowerLevel;
        public readonly ConfigEntry<bool> GuaranteedSpawn;
        public readonly ConfigEntry<float> GuaranteedSpawnDelayMin;
        public readonly ConfigEntry<float> GuaranteedSpawnDelayMax;

        public readonly ConfigEntry<int> Health;
        public readonly ConfigEntry<float> RoamSpeed;
        public readonly ConfigEntry<float> WalkSpeed;
        public readonly ConfigEntry<float> RunSpeed;
        public readonly ConfigEntry<float> StareTime;
        public readonly ConfigEntry<float> LoseInterestTime;
        public readonly ConfigEntry<int> SightRange;

        public readonly ConfigEntry<int> ScrapDamage;
        public readonly ConfigEntry<float> Knockback;
        public readonly ConfigEntry<float> EatScrapTime;
        public readonly ConfigEntry<float> SatisfiedTime;
        public readonly ConfigEntry<bool> AnyItemCounts;

        public readonly ConfigEntry<float> SizeRelativeToPlayer;

        public readonly ConfigEntry<bool> EatMonsters;
        public readonly ConfigEntry<bool> EatUnkillableMonsters;
        public readonly ConfigEntry<bool> BreedAfterEating;
        public readonly ConfigEntry<float> GrowTime;
        public readonly ConfigEntry<int> MaxJeongmonsters;
        public readonly ConfigEntry<int> PreyRange;

        public readonly ConfigEntry<float> VoiceVolume;
        public readonly ConfigEntry<bool> ContinuousVoice;
        public readonly ConfigEntry<float> ScreamDistance;

        public JeongmonsterConfig(ConfigFile cfg)
        {
            MonsterName = cfg.Bind("General", "MonsterName", "Jeongmonster",
                "Name shown on the scanner and in the terminal bestiary.");
            SpawnWeight = cfg.Bind("Spawning", "SpawnWeight", 30,
                "Spawn weight on every moon (vanilla enemies use roughly 1-100). 0 disables natural spawning.");
            MaxCount = cfg.Bind("Spawning", "MaxCount", 1,
                "Maximum number that can spawn in one round (the guaranteed one counts). 1 = exactly one per round.");
            PowerLevel = cfg.Bind("Spawning", "PowerLevel", 1f,
                "How much of the moon's indoor power budget one Jeongmonster uses.");
            GuaranteedSpawn = cfg.Bind("Spawning", "GuaranteedSpawn", true,
                "Always spawn one Jeongmonster inside the facility every round (if none has spawned naturally yet). Host only.");
            GuaranteedSpawnDelayMin = cfg.Bind("Spawning", "GuaranteedSpawnDelayMin", 10f,
                "Earliest time (seconds after landing) for the guaranteed spawn.");
            GuaranteedSpawnDelayMax = cfg.Bind("Spawning", "GuaranteedSpawnDelayMax", 90f,
                "Latest time (seconds after landing) for the guaranteed spawn.");

            Health = cfg.Bind("Stats", "Health", 4,
                "Hit points. A shovel hit does 1 damage.");
            RoamSpeed = cfg.Bind("Stats", "RoamSpeed", 2.4f,
                "Speed while wandering around.");
            WalkSpeed = cfg.Bind("Stats", "WalkSpeed", 3.0f,
                "Speed while WALKING toward a player who is NOT holding scrap (slow, but deadly if it reaches you).");
            RunSpeed = cfg.Bind("Stats", "RunSpeed", 9.5f,
                "Speed while RUNNING at a player who is holding scrap.");
            StareTime = cfg.Bind("Stats", "StareTime", 0.9f,
                "Seconds it stands still staring at a player before it comes for them.");
            LoseInterestTime = cfg.Bind("Stats", "LoseInterestTime", 7f,
                "Seconds without seeing its target before it gives up.");
            SightRange = cfg.Bind("Stats", "SightRange", 25,
                "How far it can see players.");

            ScrapDamage = cfg.Bind("Scrap", "ScrapDamage", 20,
                "Damage dealt when it catches a player who is holding scrap.");
            Knockback = cfg.Bind("Scrap", "Knockback", 14f,
                "How hard it shoves that player away (initial push speed).");
            EatScrapTime = cfg.Bind("Scrap", "EatScrapTime", 4.5f,
                "Seconds it spends eating the stolen scrap in front of the player.");
            SatisfiedTime = cfg.Bind("Scrap", "SatisfiedTime", 15f,
                "After eating (scrap or a player) it ignores players for this many seconds.");
            AnyItemCounts = cfg.Bind("Scrap", "AnyItemCounts", false,
                "If true, any held item (flashlight, shovel...) counts as 'holding scrap'. If false, only scrap items do.");

            SizeRelativeToPlayer = cfg.Bind("Visual", "SizeRelativeToPlayer", 1.0f,
                "Height compared to a player. 1.0 = exactly as tall as a player (eye to eye), 1.2 = 20% taller.");

            EatMonsters = cfg.Bind("Monsters", "EatMonsters", true,
                "When no player is in sight it hunts down other monsters inside the facility and eats them.");
            EatUnkillableMonsters = cfg.Bind("Monsters", "EatUnkillableMonsters", false,
                "Also eat monsters that normally cannot be killed (Coil-head, Jester, Ghost girl...).");
            BreedAfterEating = cfg.Bind("Monsters", "BreedAfterEating", true,
                "After eating a monster it squats down and gives birth to a baby Jeongmonster.");
            GrowTime = cfg.Bind("Monsters", "GrowTime", 3f,
                "Seconds a newborn takes to grow from tiny to full size. After that it acts like any other Jeongmonster.");
            MaxJeongmonsters = cfg.Bind("Monsters", "MaxJeongmonsters", 8,
                "Births stop while this many Jeongmonsters are alive (performance / sanity limit).");
            PreyRange = cfg.Bind("Monsters", "PreyRange", 25,
                "How far away it notices other monsters to hunt.");

            VoiceVolume = cfg.Bind("Audio", "VoiceVolume", 2.0f,
                "Monster voice loudness. 1.0 = the original sound file, 2.0 = twice as loud (default). Up to 4.0. " +
                "Values above 1 are boosted with a limiter so it does not distort badly.");
            ContinuousVoice = cfg.Bind("Audio", "ContinuousVoice", true,
                "Play the monster voice nonstop on a loop: as soon as it ends it starts again. " +
                "If false it only screams at certain moments (spotting you, attacking, getting hit...).");
            ScreamDistance = cfg.Bind("Audio", "ScreamDistance", 45f,
                "How far away the monster voice can be heard.");
        }
    }
}
