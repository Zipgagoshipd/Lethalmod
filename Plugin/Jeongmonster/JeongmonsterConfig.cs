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

        public readonly ConfigEntry<string> YangName;
        public readonly ConfigEntry<float> YangPowerLevel;
        public readonly ConfigEntry<bool> YangGuaranteedSpawn;
        public readonly ConfigEntry<float> YangSpawnDelayMin;
        public readonly ConfigEntry<float> YangSpawnDelayMax;
        public readonly ConfigEntry<int> YangHealth;
        public readonly ConfigEntry<float> YangRoamSpeed;
        public readonly ConfigEntry<float> YangWalkSpeed;
        public readonly ConfigEntry<int> YangSightRange;
        public readonly ConfigEntry<float> YangShootRange;
        public readonly ConfigEntry<float> YangDrawTime;
        public readonly ConfigEntry<float> YangShootInterval;
        public readonly ConfigEntry<float> YangArrowSpeed;
        public readonly ConfigEntry<float> YangAimSpread;
        public readonly ConfigEntry<float> YangLoseInterestTime;
        public readonly ConfigEntry<float> YangVoiceGap;

        public readonly ConfigEntry<string> PigName;
        public readonly ConfigEntry<float> PigPowerLevel;
        public readonly ConfigEntry<bool> PigGuaranteedSpawn;
        public readonly ConfigEntry<float> PigSpawnDelayMin;
        public readonly ConfigEntry<float> PigSpawnDelayMax;
        public readonly ConfigEntry<int> PigHealth;
        public readonly ConfigEntry<float> PigRoamSpeed;
        public readonly ConfigEntry<float> PigChaseSpeed;
        public readonly ConfigEntry<int> PigSightRange;
        public readonly ConfigEntry<float> PigLoseInterestTime;
        public readonly ConfigEntry<float> PigChargeRange;
        public readonly ConfigEntry<float> PigChargeWindup;
        public readonly ConfigEntry<float> PigChargeSpeed;
        public readonly ConfigEntry<float> PigChargeTime;
        public readonly ConfigEntry<float> PigChargeCooldown;
        public readonly ConfigEntry<float> PigRecoverTime;
        public readonly ConfigEntry<int> PigSlamDamage;
        public readonly ConfigEntry<int> PigBumpDamage;
        public readonly ConfigEntry<float> PigKnockback;
        public readonly ConfigEntry<bool> PigEatScrap;
        public readonly ConfigEntry<float> PigEatTime;
        public readonly ConfigEntry<int> PigFoodRange;
        public readonly ConfigEntry<float> PigGrowthPerMeal;
        public readonly ConfigEntry<float> PigMaxSize;
        public readonly ConfigEntry<int> PigHealthPerMeal;
        public readonly ConfigEntry<bool> PigDropEatenScrap;
        public readonly ConfigEntry<float> PigVoiceGap;

        public readonly ConfigEntry<string> ChichiName;
        public readonly ConfigEntry<float> ChichiPowerLevel;
        public readonly ConfigEntry<bool> ChichiGuaranteedSpawn;
        public readonly ConfigEntry<float> ChichiSpawnDelayMin;
        public readonly ConfigEntry<float> ChichiSpawnDelayMax;
        public readonly ConfigEntry<int> ChichiHealth;
        public readonly ConfigEntry<float> ChichiRoamSpeed;
        public readonly ConfigEntry<float> ChichiChaseSpeed;
        public readonly ConfigEntry<int> ChichiSightRange;
        public readonly ConfigEntry<float> ChichiLoseInterestTime;
        public readonly ConfigEntry<float> ChichiZigzagWidth;
        public readonly ConfigEntry<int> ChichiDanceDamage;
        public readonly ConfigEntry<bool> ChichiDropHeldItem;
        public readonly ConfigEntry<float> ChichiDizzyTime;
        public readonly ConfigEntry<float> ChichiDizzyStrength;
        public readonly ConfigEntry<float> ChichiSlowdown;
        public readonly ConfigEntry<float> ChichiVictoryDanceTime;
        public readonly ConfigEntry<float> ChichiCooldown;

        public readonly ConfigEntry<string> JwName;
        public readonly ConfigEntry<float> JwPowerLevel;
        public readonly ConfigEntry<bool> JwGuaranteedSpawn;
        public readonly ConfigEntry<float> JwSpawnDelayMin;
        public readonly ConfigEntry<float> JwSpawnDelayMax;
        public readonly ConfigEntry<int> JwHealth;
        public readonly ConfigEntry<float> JwRoamSpeed;
        public readonly ConfigEntry<float> JwWatchedSpeed;
        public readonly ConfigEntry<float> JwUnwatchedSpeed;
        public readonly ConfigEntry<float> JwLungeSpeed;
        public readonly ConfigEntry<int> JwSightRange;
        public readonly ConfigEntry<float> JwLoseInterestTime;
        public readonly ConfigEntry<float> JwGrabRange;
        public readonly ConfigEntry<float> JwGrabTime;
        public readonly ConfigEntry<int> JwBiteDamage;
        public readonly ConfigEntry<int> JwBites;
        public readonly ConfigEntry<float> JwRetreatTime;
        public readonly ConfigEntry<float> JwGrabCooldown;

        public readonly ConfigEntry<float> ArrowSpeed;
        public readonly ConfigEntry<float> BowShotInterval;
        public readonly ConfigEntry<int> ArrowsDropped;

        public JeongmonsterConfig(ConfigFile cfg)
        {
            MonsterName = cfg.Bind("General", "MonsterName", "Jeongmonster",
                "Name shown on the scanner and in the terminal bestiary.");
            PowerLevel = cfg.Bind("Spawning", "PowerLevel", 1f,
                "How much of the moon's indoor power budget one Jeongmonster uses.");
            GuaranteedSpawn = cfg.Bind("Spawning", "GuaranteedSpawn", true,
                "Spawn the first Jeongmonster inside the facility every round. It never spawns naturally otherwise: " +
                "after that the only way there can be more is by eating other monsters and breeding. Host only.");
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
                "Voice loudness of all monsters. 1.0 = the original sound file, 2.0 = twice as loud (default). Up to 4.0. " +
                "Values above 1 are boosted with a limiter so it does not distort badly.");
            ContinuousVoice = cfg.Bind("Audio", "ContinuousVoice", true,
                "Play the monster voice nonstop on a loop: as soon as it ends it starts again. " +
                "If false it only screams at certain moments (spotting you, attacking, getting hit...).");
            ScreamDistance = cfg.Bind("Audio", "ScreamDistance", 45f,
                "How far away the monster voice can be heard.");

            YangName = cfg.Bind("Yangmonster", "Name", "Yangmonster",
                "Name of the second monster (the archer) on the scanner and in the bestiary.");
            YangPowerLevel = cfg.Bind("Yangmonster", "PowerLevel", 1f,
                "How much of the moon's indoor power budget the Yangmonster uses.");
            YangGuaranteedSpawn = cfg.Bind("Yangmonster", "GuaranteedSpawn", true,
                "Spawn exactly one Yangmonster inside the facility every round. It never spawns naturally. Host only.");
            YangSpawnDelayMin = cfg.Bind("Yangmonster", "SpawnDelayMin", 20f,
                "Earliest time (seconds after landing) for its spawn.");
            YangSpawnDelayMax = cfg.Bind("Yangmonster", "SpawnDelayMax", 100f,
                "Latest time (seconds after landing) for its spawn.");
            YangHealth = cfg.Bind("Yangmonster", "Health", 1,
                "Hit points. 1 = anything kills it in one hit.");
            YangRoamSpeed = cfg.Bind("Yangmonster", "RoamSpeed", 2.6f,
                "Speed while wandering around.");
            YangWalkSpeed = cfg.Bind("Yangmonster", "WalkSpeed", 3.6f,
                "Speed while walking toward a player to get into bow range.");
            YangSightRange = cfg.Bind("Yangmonster", "SightRange", 30,
                "How far it can see players.");
            YangShootRange = cfg.Bind("Yangmonster", "ShootRange", 22f,
                "It stops and starts shooting when it can see you from this close.");
            YangDrawTime = cfg.Bind("Yangmonster", "DrawTime", 1.0f,
                "Seconds it takes to draw the bow before each shot (your time to dodge).");
            YangShootInterval = cfg.Bind("Yangmonster", "ShootInterval", 2.6f,
                "Seconds between its shots (including the draw).");
            YangArrowSpeed = cfg.Bind("Yangmonster", "ArrowSpeed", 30f,
                "Speed of its arrows.");
            YangAimSpread = cfg.Bind("Yangmonster", "AimSpread", 1.6f,
                "Random aiming error in degrees (0 = perfect aim).");
            YangLoseInterestTime = cfg.Bind("Yangmonster", "LoseInterestTime", 8f,
                "Seconds without seeing its target before it gives up.");
            YangVoiceGap = cfg.Bind("Yangmonster", "VoiceGap", 2f,
                "Seconds of silence between its voice lines (it says one of its 3 lines at random, over and over).");

            PigName = cfg.Bind("Pigmonster", "Name", "Pigmonster",
                "Name of the third monster (the fat one) on the scanner and in the bestiary.");
            PigPowerLevel = cfg.Bind("Pigmonster", "PowerLevel", 1f,
                "How much of the moon's indoor power budget the Pigmonster uses.");
            PigGuaranteedSpawn = cfg.Bind("Pigmonster", "GuaranteedSpawn", true,
                "Spawn exactly one Pigmonster inside the facility every round. It never spawns naturally. Host only.");
            PigSpawnDelayMin = cfg.Bind("Pigmonster", "SpawnDelayMin", 30f,
                "Earliest time (seconds after landing) for its spawn.");
            PigSpawnDelayMax = cfg.Bind("Pigmonster", "SpawnDelayMax", 110f,
                "Latest time (seconds after landing) for its spawn.");
            PigHealth = cfg.Bind("Pigmonster", "Health", 8,
                "Hit points (a shovel hit does 1). Arrows still follow the bow rules: headshot = dead, 2 body shots = dead.");
            PigRoamSpeed = cfg.Bind("Pigmonster", "RoamSpeed", 2.2f,
                "Speed while waddling around.");
            PigChaseSpeed = cfg.Bind("Pigmonster", "ChaseSpeed", 3.4f,
                "Speed while waddling after a player (slower than a walking player).");
            PigSightRange = cfg.Bind("Pigmonster", "SightRange", 25,
                "How far it can see players.");
            PigLoseInterestTime = cfg.Bind("Pigmonster", "LoseInterestTime", 8f,
                "Seconds without seeing its target before it gives up.");
            PigChargeRange = cfg.Bind("Pigmonster", "ChargeRange", 11f,
                "It starts a belly charge when it can see you from this close (and has a straight path to you).");
            PigChargeWindup = cfg.Bind("Pigmonster", "ChargeWindup", 0.9f,
                "Seconds it leans back and snorts before charging (your warning to get out of the way).");
            PigChargeSpeed = cfg.Bind("Pigmonster", "ChargeSpeed", 13f,
                "Speed of the charge.");
            PigChargeTime = cfg.Bind("Pigmonster", "ChargeTime", 1.1f,
                "Maximum seconds a charge lasts.");
            PigChargeCooldown = cfg.Bind("Pigmonster", "ChargeCooldown", 4f,
                "Minimum seconds between two charges.");
            PigRecoverTime = cfg.Bind("Pigmonster", "RecoverTime", 2.2f,
                "Seconds it stands bent over, out of breath, after a charge (your chance to hit it).");
            PigSlamDamage = cfg.Bind("Pigmonster", "SlamDamage", 40,
                "Damage when the charge hits you.");
            PigBumpDamage = cfg.Bind("Pigmonster", "BumpDamage", 10,
                "Damage when it simply bumps into you with its belly while chasing.");
            PigKnockback = cfg.Bind("Pigmonster", "Knockback", 22f,
                "How far the charge sends you flying (initial push speed). Bumps push half as hard.");
            PigEatScrap = cfg.Bind("Pigmonster", "EatScrap", true,
                "It looks for scrap lying on the floor inside the facility and eats it.");
            PigEatTime = cfg.Bind("Pigmonster", "EatTime", 3.5f,
                "Seconds it takes to pick up and eat one piece of scrap.");
            PigFoodRange = cfg.Bind("Pigmonster", "FoodRange", 20,
                "How far away it notices scrap on the floor.");
            PigGrowthPerMeal = cfg.Bind("Pigmonster", "GrowthPerMeal", 0.06f,
                "How much bigger it gets with every piece of scrap it eats (0.06 = 6%).");
            PigMaxSize = cfg.Bind("Pigmonster", "MaxSize", 1.4f,
                "It stops growing at this size (1.4 = 40% bigger than when it spawned).");
            PigHealthPerMeal = cfg.Bind("Pigmonster", "HealthPerMeal", 1,
                "Extra hit points for every piece of scrap it eats.");
            PigDropEatenScrap = cfg.Bind("Pigmonster", "DropEatenScrap", true,
                "When it dies, everything it ate comes back out (same items, same value).");
            PigVoiceGap = cfg.Bind("Pigmonster", "VoiceGap", 2f,
                "Seconds of silence between two plays of its voice (it repeats it nonstop).");

            ChichiName = cfg.Bind("Chichimonster", "Name", "Chichimonster",
                "Name of the fourth monster (the dancer) on the scanner and in the bestiary.");
            ChichiPowerLevel = cfg.Bind("Chichimonster", "PowerLevel", 1f,
                "How much of the moon's indoor power budget the Chichimonster uses.");
            ChichiGuaranteedSpawn = cfg.Bind("Chichimonster", "GuaranteedSpawn", true,
                "Spawn exactly one Chichimonster inside the facility every round. It never spawns naturally. Host only.");
            ChichiSpawnDelayMin = cfg.Bind("Chichimonster", "SpawnDelayMin", 40f,
                "Earliest time (seconds after landing) for its spawn.");
            ChichiSpawnDelayMax = cfg.Bind("Chichimonster", "SpawnDelayMax", 140f,
                "Latest time (seconds after landing) for its spawn.");
            ChichiHealth = cfg.Bind("Chichimonster", "Health", 5,
                "Hit points (a shovel hit does 1). Arrows still follow the bow rules: headshot = dead, 2 body shots = dead.");
            ChichiRoamSpeed = cfg.Bind("Chichimonster", "RoamSpeed", 2.3f,
                "Speed while dancing around the facility.");
            ChichiChaseSpeed = cfg.Bind("Chichimonster", "ChaseSpeed", 4.4f,
                "Speed of its crab-leg dance toward a player. It zigzags sideways, so it closes in a bit slower than this.");
            ChichiSightRange = cfg.Bind("Chichimonster", "SightRange", 22,
                "How far it can see players.");
            ChichiLoseInterestTime = cfg.Bind("Chichimonster", "LoseInterestTime", 8f,
                "Seconds without seeing its target before it gives up.");
            ChichiZigzagWidth = cfg.Bind("Chichimonster", "ZigzagWidth", 1.6f,
                "How far it shuffles to each side while dancing toward you (meters). 0 = straight at you.");
            ChichiDanceDamage = cfg.Bind("Chichimonster", "DanceDamage", 12,
                "Damage when it dances into you.");
            ChichiDropHeldItem = cfg.Bind("Chichimonster", "DropHeldItem", true,
                "When it catches you, you put your hands up and drop whatever you are holding.");
            ChichiDizzyTime = cfg.Bind("Chichimonster", "DizzyTime", 4f,
                "Seconds you stay dizzy and slow after it catches you (its dance is contagious).");
            ChichiDizzyStrength = cfg.Bind("Chichimonster", "DizzyStrength", 0.7f,
                "How strongly your view sways while dizzy (0 = not at all, 1 = a lot).");
            ChichiSlowdown = cfg.Bind("Chichimonster", "Slowdown", 2.2f,
                "How much slower you move while dizzy (2 = half speed).");
            ChichiVictoryDanceTime = cfg.Bind("Chichimonster", "VictoryDanceTime", 1.8f,
                "Seconds it stays and does a victory dance next to you after catching you.");
            ChichiCooldown = cfg.Bind("Chichimonster", "Cooldown", 3f,
                "Minimum seconds between two catches.");

            JwName = cfg.Bind("Jwmonster", "Name", "Jwmonster",
                "Name of the fifth monster (the crawler) on the scanner and in the bestiary.");
            JwPowerLevel = cfg.Bind("Jwmonster", "PowerLevel", 1f,
                "How much of the moon's indoor power budget the Jwmonster uses.");
            JwGuaranteedSpawn = cfg.Bind("Jwmonster", "GuaranteedSpawn", true,
                "Spawn exactly one Jwmonster inside the facility every round. It never spawns naturally. Host only.");
            JwSpawnDelayMin = cfg.Bind("Jwmonster", "SpawnDelayMin", 40f,
                "Earliest time (seconds after landing) for its spawn.");
            JwSpawnDelayMax = cfg.Bind("Jwmonster", "SpawnDelayMax", 140f,
                "Latest time (seconds after landing) for its spawn.");
            JwHealth = cfg.Bind("Jwmonster", "Health", 4,
                "Hit points (a shovel hit does 1). Arrows still follow the bow rules: headshot = dead, 2 body shots = dead.");
            JwRoamSpeed = cfg.Bind("Jwmonster", "RoamSpeed", 1.6f,
                "Speed while crawling around the facility.");
            JwWatchedSpeed = cfg.Bind("Jwmonster", "WatchedSpeed", 1.8f,
                "Speed while crawling toward a player who is looking at it (it moves in jerky spider-like bursts).");
            JwUnwatchedSpeed = cfg.Bind("Jwmonster", "UnwatchedSpeed", 5.5f,
                "Speed while crawling toward a player who is NOT looking at it (it skitters up behind you).");
            JwLungeSpeed = cfg.Bind("Jwmonster", "LungeSpeed", 9f,
                "Speed of its final pounce when it is within about 3 m of you.");
            JwSightRange = cfg.Bind("Jwmonster", "SightRange", 25,
                "How far it can see players.");
            JwLoseInterestTime = cfg.Bind("Jwmonster", "LoseInterestTime", 10f,
                "Seconds without seeing its target before it gives up.");
            JwGrabRange = cfg.Bind("Jwmonster", "GrabRange", 1.3f,
                "It grabs your ankle when it gets this close.");
            JwGrabTime = cfg.Bind("Jwmonster", "GrabTime", 2.4f,
                "Seconds it holds your ankle (you cannot walk away). Hitting it makes it let go at once.");
            JwBiteDamage = cfg.Bind("Jwmonster", "BiteDamage", 12,
                "Damage of each bite while it holds your ankle.");
            JwBites = cfg.Bind("Jwmonster", "Bites", 3,
                "Number of bites during one grab.");
            JwRetreatTime = cfg.Bind("Jwmonster", "RetreatTime", 4f,
                "Seconds it crawls away after letting go, before it hunts again.");
            JwGrabCooldown = cfg.Bind("Jwmonster", "GrabCooldown", 6f,
                "Minimum seconds between two grabs.");

            ArrowSpeed = cfg.Bind("Bow", "ArrowSpeed", 45f,
                "Speed of arrows shot by players.");
            BowShotInterval = cfg.Bind("Bow", "ShotInterval", 1.0f,
                "Seconds between two shots of a player's bow: after each shot you pull the next arrow and nock it " +
                "(visible reload motion with a click). You cannot shoot until the arrow is nocked. Minimum 0.65.");
            ArrowsDropped = cfg.Bind("Bow", "ArrowsDropped", 3,
                "Arrows dropped (together with the bow) when a Yangmonster dies.");
        }
    }
}
