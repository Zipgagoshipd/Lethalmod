using BepInEx.Configuration;

namespace JeongmonsterREPO
{
    /// <summary>괴물 한 종류의 공통 설정 (설정 파일의 [이름] 섹션)</summary>
    internal class MonsterCfg
    {
        public ConfigEntry<bool> Enabled;
        public ConfigEntry<float> SpawnDelayMin, SpawnDelayMax;
        public ConfigEntry<int> Health;
        public ConfigEntry<float> Size;

        public MonsterCfg(ConfigFile f, string section, float delayMin, float delayMax, int health, float size = 1f)
        {
            Enabled = f.Bind(section, "GuaranteedSpawn", true,
                "Spawn exactly one of this monster in every level (from a spot far away from the players).");
            SpawnDelayMin = f.Bind(section, "SpawnDelayMin", delayMin, "Earliest spawn time after the level starts (seconds).");
            SpawnDelayMax = f.Bind(section, "SpawnDelayMax", delayMax, "Latest spawn time after the level starts (seconds).");
            Health = f.Bind(section, "Health", health, "Health (R.E.P.O. enemy health scale).");
            Size = f.Bind(section, "Size", size, "Size multiplier (1 = real human size, a bit taller than the players).");
        }
    }

    internal class ModConfig
    {
        public readonly MonsterCfg Jeong, Yang, Pig, Chichi, Jw;

        // 공통
        public readonly ConfigEntry<float> VoiceVolume;
        public readonly ConfigEntry<string> TemplateEnemies;

        // Jeongmonster
        public readonly ConfigEntry<float> RoamSpeed, WalkSpeed, RunSpeed, StareTime, LoseInterestTime, SightRange;
        public readonly ConfigEntry<int> ValuableDamage;
        public readonly ConfigEntry<float> Knockback, EatValuableTime, SatisfiedTime;
        public readonly ConfigEntry<bool> ContinuousVoice, EatMonsters, BreedAfterEating;
        public readonly ConfigEntry<float> GrowTime, PreyRange;
        public readonly ConfigEntry<int> MaxJeongmonsters;

        // Yangmonster
        public readonly ConfigEntry<float> YangRoamSpeed, YangWalkSpeed, YangSightRange, YangShootRange, YangDrawTime,
            YangShootInterval, YangArrowSpeed, YangAimSpread, YangLoseInterestTime, YangVoiceGap;

        // Pigmonster
        public readonly ConfigEntry<float> PigRoamSpeed, PigChaseSpeed, PigSightRange, PigLoseInterestTime, PigChargeRange,
            PigChargeWindup, PigChargeSpeed, PigChargeTime, PigChargeCooldown, PigRecoverTime, PigKnockback, PigEatTime,
            PigFoodRange, PigGrowthPerMeal, PigMaxSize, PigVoiceGap;
        public readonly ConfigEntry<int> PigSlamDamage, PigBumpDamage, PigHealthPerMeal;
        public readonly ConfigEntry<bool> PigEatValuables, PigDropEaten;

        // Chichimonster
        public readonly ConfigEntry<float> ChichiRoamSpeed, ChichiChaseSpeed, ChichiSightRange, ChichiLoseInterestTime,
            ChichiZigzagWidth, ChichiDizzyTime, ChichiSlowdown, ChichiVictoryDanceTime, ChichiCooldown;
        public readonly ConfigEntry<int> ChichiDamage;
        public readonly ConfigEntry<bool> ChichiDropHeld;

        // Jwmonster
        public readonly ConfigEntry<float> JwRoamSpeed, JwWatchedSpeed, JwUnwatchedSpeed, JwLungeSpeed, JwSightRange,
            JwLoseInterestTime, JwGrabRange, JwGrabTime, JwRetreatTime, JwGrabCooldown;
        public readonly ConfigEntry<int> JwBiteDamage, JwBites;

        // 활
        public readonly ConfigEntry<float> ArrowSpeed, BowShotInterval;
        public readonly ConfigEntry<int> ArrowsDropped;

        public ModConfig(ConfigFile f)
        {
            VoiceVolume = f.Bind("General", "VoiceVolume", 2.0f, "Voice loudness multiplier (1 = file as is).");
            TemplateEnemies = f.Bind("General", "TemplateEnemies", "Robe,Hunter,Runner,Bowtie,Slow Walker,Animal,Head",
                "The monsters are built on top of a vanilla enemy (physics body, health, spawning, being grabbed). " +
                "Comma separated name parts, tried in order; change it only if the log says no template was found.");

            Jeong = new MonsterCfg(f, "Jeongmonster", 10f, 90f, 160);
            RoamSpeed = f.Bind("Jeongmonster", "RoamSpeed", 1.8f, "Wandering speed.");
            WalkSpeed = f.Bind("Jeongmonster", "WalkSpeed", 2.2f, "Speed when walking up to a player who holds no valuable.");
            RunSpeed = f.Bind("Jeongmonster", "RunSpeed", 6.0f, "Speed when rushing a player who holds a valuable.");
            StareTime = f.Bind("Jeongmonster", "StareTime", 0.9f, "How long it stares at a player it just spotted.");
            LoseInterestTime = f.Bind("Jeongmonster", "LoseInterestTime", 7f, "Seconds without seeing the target before giving up.");
            SightRange = f.Bind("Jeongmonster", "SightRange", 22f, "How far it can spot players (m).");
            ValuableDamage = f.Bind("Jeongmonster", "ValuableDamage", 20, "Damage when it rams a player holding a valuable.");
            Knockback = f.Bind("Jeongmonster", "Knockback", 9f, "How hard that player is knocked over.");
            EatValuableTime = f.Bind("Jeongmonster", "EatValuableTime", 4.5f, "How long it chews the stolen valuable (it is gone after).");
            SatisfiedTime = f.Bind("Jeongmonster", "SatisfiedTime", 15f, "After eating it ignores players for this long.");
            ContinuousVoice = f.Bind("Jeongmonster", "ContinuousVoice", true, "Loop its scream nonstop.");
            EatMonsters = f.Bind("Jeongmonster", "EatMonsters", true, "Hunt and eat other (vanilla) enemies when no player is around.");
            BreedAfterEating = f.Bind("Jeongmonster", "BreedAfterEating", true, "Give birth to a new Jeongmonster after eating an enemy.");
            GrowTime = f.Bind("Jeongmonster", "GrowTime", 3f, "Seconds a newborn takes to grow to full size.");
            PreyRange = f.Bind("Jeongmonster", "PreyRange", 30f, "How far it looks for other enemies to eat (m).");
            MaxJeongmonsters = f.Bind("Jeongmonster", "MaxJeongmonsters", 8, "Births stop at this many Jeongmonsters.");

            Yang = new MonsterCfg(f, "Yangmonster", 20f, 100f, 40);
            YangRoamSpeed = f.Bind("Yangmonster", "RoamSpeed", 2.0f, "Wandering speed.");
            YangWalkSpeed = f.Bind("Yangmonster", "WalkSpeed", 2.6f, "Speed when closing in on a player.");
            YangSightRange = f.Bind("Yangmonster", "SightRange", 26f, "How far it can spot players (m).");
            YangShootRange = f.Bind("Yangmonster", "ShootRange", 16f, "It shoots from this distance (m).");
            YangDrawTime = f.Bind("Yangmonster", "DrawTime", 1.0f, "Time to draw the bow before the shot.");
            YangShootInterval = f.Bind("Yangmonster", "ShootInterval", 2.6f, "Time between shots.");
            YangArrowSpeed = f.Bind("Yangmonster", "ArrowSpeed", 26f, "Arrow speed (m/s).");
            YangAimSpread = f.Bind("Yangmonster", "AimSpread", 1.6f, "Aim error in degrees.");
            YangLoseInterestTime = f.Bind("Yangmonster", "LoseInterestTime", 8f, "Seconds without seeing the target before giving up.");
            YangVoiceGap = f.Bind("Yangmonster", "VoiceGap", 2f, "Pause between its voice lines.");

            Pig = new MonsterCfg(f, "Pigmonster", 30f, 110f, 300);
            PigRoamSpeed = f.Bind("Pigmonster", "RoamSpeed", 1.6f, "Waddling speed.");
            PigChaseSpeed = f.Bind("Pigmonster", "ChaseSpeed", 2.6f, "Speed when chasing a player.");
            PigSightRange = f.Bind("Pigmonster", "SightRange", 22f, "How far it can spot players (m).");
            PigLoseInterestTime = f.Bind("Pigmonster", "LoseInterestTime", 8f, "Seconds without seeing the target before giving up.");
            PigChargeRange = f.Bind("Pigmonster", "ChargeRange", 9f, "It starts a belly charge from this distance (m).");
            PigChargeWindup = f.Bind("Pigmonster", "ChargeWindup", 0.9f, "Snort wind-up before the charge.");
            PigChargeSpeed = f.Bind("Pigmonster", "ChargeSpeed", 9.5f, "Charge speed (m/s).");
            PigChargeTime = f.Bind("Pigmonster", "ChargeTime", 1.1f, "Charge duration.");
            PigChargeCooldown = f.Bind("Pigmonster", "ChargeCooldown", 4f, "Time between charges.");
            PigRecoverTime = f.Bind("Pigmonster", "RecoverTime", 2.2f, "Panting time after a charge.");
            PigSlamDamage = f.Bind("Pigmonster", "SlamDamage", 40, "Damage of the belly charge.");
            PigBumpDamage = f.Bind("Pigmonster", "BumpDamage", 10, "Damage when you walk into it.");
            PigKnockback = f.Bind("Pigmonster", "Knockback", 14f, "How hard the charge throws players.");
            PigEatValuables = f.Bind("Pigmonster", "EatValuables", true, "Eat valuables lying on the floor (it grows; they drop back out when it dies).");
            PigEatTime = f.Bind("Pigmonster", "EatTime", 3.5f, "How long one meal takes.");
            PigFoodRange = f.Bind("Pigmonster", "FoodRange", 16f, "How far it smells valuables (m).");
            PigGrowthPerMeal = f.Bind("Pigmonster", "GrowthPerMeal", 0.06f, "Size gained per meal.");
            PigMaxSize = f.Bind("Pigmonster", "MaxSize", 1.4f, "Size limit.");
            PigHealthPerMeal = f.Bind("Pigmonster", "HealthPerMeal", 20, "Health gained per meal.");
            PigDropEaten = f.Bind("Pigmonster", "DropEatenValuables", true, "Valuables it ate fall back out when it dies.");
            PigVoiceGap = f.Bind("Pigmonster", "VoiceGap", 2f, "Pause between its voice repeats.");

            Chichi = new MonsterCfg(f, "Chichimonster", 40f, 140f, 140);
            ChichiRoamSpeed = f.Bind("Chichimonster", "RoamSpeed", 1.7f, "Dancing speed while wandering.");
            ChichiChaseSpeed = f.Bind("Chichimonster", "ChaseSpeed", 3.2f, "Crab-dance chase speed.");
            ChichiSightRange = f.Bind("Chichimonster", "SightRange", 20f, "How far it can spot players (m).");
            ChichiLoseInterestTime = f.Bind("Chichimonster", "LoseInterestTime", 8f, "Seconds without seeing the target before giving up.");
            ChichiZigzagWidth = f.Bind("Chichimonster", "ZigzagWidth", 1.2f, "Sideways zigzag width (m).");
            ChichiDamage = f.Bind("Chichimonster", "DanceDamage", 12, "Damage when it catches you.");
            ChichiDropHeld = f.Bind("Chichimonster", "DropHeldItem", true, "You drop what you are holding when caught.");
            ChichiDizzyTime = f.Bind("Chichimonster", "DizzyTime", 4f, "How long you stay dizzy and slow.");
            ChichiSlowdown = f.Bind("Chichimonster", "Slowdown", 0.45f, "Your speed multiplier while dizzy.");
            ChichiVictoryDanceTime = f.Bind("Chichimonster", "VictoryDanceTime", 1.8f, "Victory dance after a catch.");
            ChichiCooldown = f.Bind("Chichimonster", "Cooldown", 3f, "Time before it can catch again.");

            Jw = new MonsterCfg(f, "Jwmonster", 40f, 140f, 120);
            JwRoamSpeed = f.Bind("Jwmonster", "RoamSpeed", 1.2f, "Crawling speed while wandering.");
            JwWatchedSpeed = f.Bind("Jwmonster", "WatchedSpeed", 1.3f, "Speed while someone is looking at it.");
            JwUnwatchedSpeed = f.Bind("Jwmonster", "UnwatchedSpeed", 4.2f, "Speed while nobody looks at it.");
            JwLungeSpeed = f.Bind("Jwmonster", "LungeSpeed", 7f, "Pounce speed near the target.");
            JwSightRange = f.Bind("Jwmonster", "SightRange", 22f, "How far it can spot players (m).");
            JwLoseInterestTime = f.Bind("Jwmonster", "LoseInterestTime", 10f, "Seconds without seeing the target before giving up.");
            JwGrabRange = f.Bind("Jwmonster", "GrabRange", 1.2f, "Ankle grab reach (m).");
            JwGrabTime = f.Bind("Jwmonster", "GrabTime", 2.4f, "How long it holds the ankle.");
            JwBiteDamage = f.Bind("Jwmonster", "BiteDamage", 12, "Damage per bite.");
            JwBites = f.Bind("Jwmonster", "Bites", 3, "Bites per grab.");
            JwRetreatTime = f.Bind("Jwmonster", "RetreatTime", 4f, "Retreat time after it lets go.");
            JwGrabCooldown = f.Bind("Jwmonster", "GrabCooldown", 6f, "Time before it can grab again.");

            ArrowSpeed = f.Bind("Bow", "ArrowSpeed", 40f, "Speed of arrows shot by players (m/s).");
            BowShotInterval = f.Bind("Bow", "ShotInterval", 1.0f, "Reload time of the player bow.");
            ArrowsDropped = f.Bind("Bow", "ArrowsDropped", 3, "Arrows that come with the bow a dead Yangmonster drops.");
        }

        public MonsterCfg For(MonsterKind k)
        {
            switch (k)
            {
                case MonsterKind.Jeong: return Jeong;
                case MonsterKind.Yang: return Yang;
                case MonsterKind.Pig: return Pig;
                case MonsterKind.Chichi: return Chichi;
                default: return Jw;
            }
        }
    }
}
