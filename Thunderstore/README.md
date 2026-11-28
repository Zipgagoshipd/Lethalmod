# Jeongmonster

A disturbingly human monster, exactly as tall as you, with a face frozen in a wide, laughing grin.
It wanders the facility giggling to itself... until it notices you.

## What it does

**If you are holding scrap**
- It screams and **sprints** at you.
- When it reaches you it deals **20 damage**, **shoves you away** and **rips the scrap out of your hands**.
- Then it **eats your scrap right in front of you**. The item is gone for good.

**If you are NOT holding scrap**
- It **walks** toward you. Slowly. It does not stop.
- If it reaches you it **picks you up like a bride**, stares down into your eyes, screams in your face and **eats you**.
  You die and no body is left behind.
- While you are being held, **your view is locked onto its face**.
- Teammates can save you: **stunning it** (stun grenade, zap gun) or **killing it** makes it drop you.

It never stops making its sound — you will hear it coming.

**Exactly one Jeongmonster appears inside the facility every round** (it crawls out of a vent shortly after landing).

**Other monsters**
- When no player is around it **hunts the other monsters** in the facility and eats them.
- After a monster meal it **squats down and gives birth** to a baby Jeongmonster.
- The baby is tiny at first, **grows to full size in 3 seconds**, and then acts like any other Jeongmonster.
- Unkillable monsters (Coil-head, Jester...) are left alone unless you enable `EatUnkillableMonsters`.
  At most 8 Jeongmonsters can be alive at once (`MaxJeongmonsters`).

After eating (scrap or a player) it is full for a while and ignores everyone.
It has 4 HP — a few shovel hits will kill it.

Tip: if it starts *walking* toward you, grab some scrap. Losing your loot beats losing your life.

## Installation

Use a mod manager (r2modman / Thunderstore Mod Manager). **Every player in the lobby needs the mod.**

## Configuration

`BepInEx/config/lethalmod.jeongmonster.cfg` (created after the first launch):

| Section | Setting | Default | |
|---|---|---|---|
| Spawning | GuaranteedSpawn | true | always spawn one inside the facility every round |
| Spawning | GuaranteedSpawnDelayMin / Max | 10 / 90 | seconds after landing for the guaranteed spawn |
| Spawning | MaxCount | 1 | max per round (raise it to allow extra natural spawns) |
| Spawning | SpawnWeight | 30 | natural spawn weight on every moon (only matters if MaxCount > 1) |
| Stats | Health | 4 | shovel hits to kill |
| Stats | WalkSpeed / RunSpeed | 3.0 / 9.5 | walking (no scrap) / running (scrap) speed |
| Scrap | ScrapDamage | 20 | damage when it steals your scrap |
| Scrap | EatScrapTime | 4.5 | seconds spent eating the scrap |
| Scrap | SatisfiedTime | 15 | seconds it ignores players after eating |
| Scrap | AnyItemCounts | false | true = flashlights/shovels also count as "holding scrap" |
| Visual | SizeRelativeToPlayer | 1.0 | height compared to a player (1.2 = 20% taller) |
| Monsters | EatMonsters | true | hunts and eats other monsters |
| Monsters | BreedAfterEating | true | gives birth after eating a monster |
| Monsters | GrowTime | 3 | seconds for a newborn to grow to full size |
| Monsters | MaxJeongmonsters | 8 | births stop at this many alive |
| Monsters | EatUnkillableMonsters | false | also eat Coil-heads, Jesters, etc. |
| Audio | VoiceVolume | 2.0 | voice loudness (1.0 = original sound, max 4.0) |
| Audio | ContinuousVoice | true | the voice loops nonstop while it is alive |

The host's AI settings are used, so it is best if everyone uses the same config.

### Custom voice
Put a file named `scream.ogg`, `scream.wav` or `scream.mp3` next to `Jeongmonster.dll` to replace the built-in voice.

## Credits
- Human base model, clothes and skin: [MakeHuman](http://www.makehumancommunity.org) system assets (CC0), generated with MPFB.
- Built with [LethalLib](https://thunderstore.io/c/lethal-company/p/Evaisa/LethalLib/).
