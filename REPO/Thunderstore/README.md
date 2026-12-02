# Jeongmonster (R.E.P.O.)

Five disturbingly human monsters, as tall as a real person, each wearing a real face.
The same five monsters and the same rules as the Lethal Company version of Jeongmonster.

- **Jeongmonster**: a laughing valuable thief that eats you, eats other monsters and breeds.
- **Yangmonster**: a blank-faced archer with a bow. Fragile, but its arrows kill.
- **Pigmonster**: a grinning, morbidly obese glutton in glasses. It eats the valuables you left on the floor and
  body-slams you with its belly.
- **Chichimonster**: hands behind its head as if surrendering, it crab-dances after you. Its dance is contagious.
- **Jwmonster**: it never stands up. It skitters across the floor like a spider and grabs your ankles when you look away.

Every level gets **exactly one of each** (from a spot far away from the players, some time after the level starts).
They are not added to the game's normal enemy spawns. Each one can be switched off in the config.

## Jeongmonster

**If you are holding a valuable**
- It **sprints** at you.
- When it reaches you it deals **20 damage**, **knocks you over** and **rips the valuable out of your hands**.
- Then it **eats your valuable right in front of you**. The valuable is gone for good.

**If your hands are empty**
- It **walks** toward you. Slowly. It does not stop.
- If it reaches you it **picks you up like a bride**, stares down into your eyes, screams in your face and **eats you**.
  You die.
- While you are being held, **your view is locked onto its face**.
- Teammates can save you: **stunning it**, **grabbing it** with the physics beam or **killing it** makes it drop you.

It never stops making its sound, so you will hear it coming.

**Other monsters**
- When no player is around it **hunts the other monsters** in the level and eats them.
- After a monster meal it **squats down and gives birth** to a baby Jeongmonster.
- The baby is tiny at first, **grows to full size in 3 seconds**, and then acts like any other Jeongmonster.
- At most 8 Jeongmonsters can be alive at once (`MaxJeongmonsters`).
- It **never touches its friends**: Yangmonster, Pigmonster, Chichimonster and Jwmonster.

After eating (a valuable or a player) it is full for a while and ignores everyone.

Tip: if it starts *walking* toward you, grab a valuable. Losing your loot beats losing your life.

## Yangmonster

- It always carries a **bow**. When it sees you it walks into range, stops, **draws the bow (1 second)** and shoots,
  again and again. Watch for the draw and move.
- It never stops talking: one of its three lines at random, a 2 second pause, then another.
- It is **fragile** (40 health).
- It only aims at players, but its arrows hit **whatever is in the way**: a Jeongmonster or Pigmonster standing
  between you and the archer takes the arrow instead.
- When it dies it drops a **bow with 3 arrows** that you can use.

## Pigmonster

- It never stops grunting: its sound, then a 2 second pause, then again.
- **It eats valuables.** It waddles around looking for valuables lying on the floor, picks one up and eats it.
  Every meal makes it a little **bigger** and gives it **more health**.
- When it sees you it waddles after you. When it gets close with a clear path it **leans back, snorts and paws the
  floor** (your warning), then **charges belly-first**. A hit deals **40 damage** and sends you flying.
  Even its walking belly bumps you away (10 damage).
- After a charge it has to **stop and catch its breath** for a couple of seconds, hands on its knees. Hit it then.
- **When it dies, everything it ate comes back out**: the same valuables, with the same value.

## Chichimonster

- Both hands rest on the back of its head, like someone surrendering. It is not surrendering: it never stops doing
  the **crab-leg dance**, knees bent wide, flapping its legs in and out to the beat.
- When it sees you it dances toward you **sideways, zigzagging left and right**, always facing you.
- If it reaches you its **dance is contagious**: 12 damage, you **drop what you are holding**, and for 4 seconds
  **your head spins and you move at half speed**. It does a little victory dance next to you, then comes for you again.

## Jwmonster

- It **never stands up**: it scuttles **like a spider** on its hands and the tips of its toes, body hanging low,
  elbows and knees jutting up. It moves in jerky bursts: freeze, snap its head sideways, dart forward.
  **Look down.**
- **It is shy.** While someone is looking at it, it creeps slowly. The moment nobody is looking, it **skitters across
  the floor terrifyingly fast**, and within about 3 m it **pounces**.
- If it reaches you it **grabs your ankle**: you cannot walk away for a couple of seconds and it **bites**
  (3 bites, 12 damage each). **Hit it and it lets go at once.**
- After a grab it crawls away for a few seconds, then hunts again.

## Bow & arrows

| Hit | Any monster | Any player |
|---|---|---|
| **Head** | dies instantly | dies instantly |
| **Body** | loses half of its max health, so **2 body shots kill** | takes 50 damage, so **2 body shots kill** |

- The same rules apply to the Yangmonster's arrows and to yours. Yes, you can shoot your friends.
- The bow is used like the handgun: pick it up and press the same button you fire the handgun with.
  The arrow flies the way the bow points. The item name shows how many arrows are left, e.g. `Bow (3)`.
- The bow only comes from dead Yangmonsters (one bow per level).

## Installation

Use a mod manager (r2modman, Gale or Thunderstore Mod Manager). Requires **REPOLib**.
**Every player in the lobby needs the mod.** Use the same config for everyone (mod manager profile codes share it).

## Configuration

`BepInEx/config/jeongmonster.repo.cfg` (created after the first launch). One section per monster:

- `GuaranteedSpawn`, `SpawnDelayMin`, `SpawnDelayMax`: one per level, and when.
- `Health`, `Size`.
- Speeds, ranges, damage and timings of every attack (`RunSpeed`, `ValuableDamage`, `ShootRange`, `SlamDamage`,
  `DizzyTime`, `UnwatchedSpeed`, `BiteDamage`...).
- Jeongmonster: `EatMonsters`, `BreedAfterEating`, `GrowTime`, `MaxJeongmonsters`.
- Pigmonster: `EatValuables`, `DropEatenValuables`, `GrowthPerMeal`, `HealthPerMeal`.
- `[Bow]`: `ArrowSpeed`, `ShotInterval`, `ArrowsDropped`.
- `[General]`: `VoiceVolume`, `TemplateEnemies`.

## How it works

The monsters are built when the game starts, on top of a vanilla enemy (by default the Robe; see `TemplateEnemies`),
so they use the game's own physics body, health, stun and grab handling. Their looks, animation and behaviour are
this mod's. The bow is built the same way on top of the handgun item.
If a monster does not appear, look at `BepInEx/LogOutput.log` for lines from `Jeongmonster`.
