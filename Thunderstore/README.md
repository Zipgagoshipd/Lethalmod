# Jeongmonster

Five disturbingly human monsters, exactly as tall as you, each wearing a real face.

- **Jeongmonster** — a laughing scrap thief that eats you, eats other monsters and breeds.
- **Yangmonster** — a blank-faced archer with a bow. Fragile, but it shoots to kill.
- **Pigmonster** — a grinning, morbidly obese glutton in glasses. It eats the scrap you left on the floor and
  body-slams you with its belly.
- **Chichimonster** — hands behind its head as if surrendering, it crab-dances after you. Its dance is contagious.
- **Jwmonster** — it never stands up. It skitters across the floor like a spider and grabs your ankles when you look away.

## Jeongmonster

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

**Every round starts with exactly ONE Jeongmonster** inside the facility (it crawls out of a vent shortly after landing).
It never spawns naturally after that — the only way there can be more of them is if it eats other monsters and breeds.

**Other monsters**
- When no player is around it **hunts the other monsters** in the facility and eats them.
- After a monster meal it **squats down and gives birth** to a baby Jeongmonster.
- The baby is tiny at first, **grows to full size in 3 seconds**, and then acts like any other Jeongmonster.
- Unkillable monsters (Coil-head, Jester...) are left alone unless you enable `EatUnkillableMonsters`.
  At most 8 Jeongmonsters can be alive at once (`MaxJeongmonsters`).
- It **never touches its friends**: Yangmonster, Pigmonster, Chichimonster and Jwmonster.

After eating (scrap or a player) it is full for a while and ignores everyone.
It has 4 HP — a few shovel hits will kill it.

Tip: if it starts *walking* toward you, grab some scrap. Losing your loot beats losing your life.

## Yangmonster

- **Exactly one per round** inside the facility. It never spawns naturally.
- It always carries a **bow**. When it sees you it walks into range, stops, **draws the bow (1 second)** and shoots,
  again and again. Watch for the draw and move.
- It never stops talking: one of its three lines at random, a 2 second pause, then another.
- It has **1 HP**: any hit kills it.
- It only aims at players (and Jeongmonsters leave it alone), but its arrows hit **whatever is in the way**:
  a Jeongmonster or Pigmonster standing between you and the archer takes the arrow instead.
- When it dies it drops a **bow and 3 arrows** that you can use.

## Pigmonster

- **Exactly one per round** inside the facility. It never spawns naturally.
- It never stops grunting: its sound, then a 2 second pause, then again. You will hear it coming.
- **It eats scrap.** It waddles around looking for scrap lying on the floor, picks it up and eats it — the item is gone.
  Every meal makes it a little **bigger** and gives it **+1 HP**.
- When it sees you it waddles after you (slower than you walk). When it gets close with a clear path it **leans back,
  snorts and paws the floor** — that is your warning — then **charges belly-first**. A hit deals **40 damage** and
  sends you flying. Even its walking belly bumps you away (10 damage).
- After a charge it has to **stop and catch its breath** for a couple of seconds, hands on its knees. Hit it then.
- It has **8 HP** (plus what it ate). Arrows follow the bow rules below.
- **When it dies, everything it ate comes back out** — the same items, with the same value.
- Jeongmonsters leave it alone. Yangmonster arrows still hit it if it stands in the way.

## Chichimonster

- **Exactly one per round** inside the facility. It never spawns naturally.
- Both hands rest on the back of its head, like someone surrendering. It is not surrendering: it never stops doing
  the **crab-leg dance** — knees bent wide, flapping its legs in and out to the beat.
- When it sees you it dances toward you **sideways, zigzagging left and right**, always facing you. Hard to hit,
  hard to outrun in a straight line.
- If it reaches you its **dance is contagious**: 12 damage, you **put your hands up and drop what you are holding**,
  and for 4 seconds **your head spins and you move at half speed**. It does a little victory dance next to you,
  then comes for you again.
- It has **5 HP**. Arrows follow the bow rules below.
- It makes no sound yet (its voice will be added in a later update).

## Jwmonster

- **Exactly one per round** inside the facility. It never spawns naturally.
- It **never stands up**: it scuttles **like a spider** on its hands and the tips of its toes, body hanging low,
  elbows and knees jutting up. It moves in jerky bursts — freeze, snap its head sideways, dart forward.
  It is low and easy to miss behind furniture. **Look down.**
- **It is shy.** While someone is looking at it, it creeps slowly. The moment nobody is looking, it **skitters across
  the floor terrifyingly fast**, and within about 3 m it **pounces**.
- If it reaches you it **grabs your ankle**: you cannot walk away for a couple of seconds and it **bites** (3 bites,
  12 damage each). **Hit it and it lets go at once.**
- After a grab it crawls away for a few seconds, then hunts again.
- It has **4 HP**. Arrows follow the bow rules below (aim for the head, close to the floor).
- It makes no sound yet (its voice will be added in a later update).

## Bow & arrows

| Hit | Any monster | Any player |
|---|---|---|
| **Head** | dies instantly (even "unkillable" ones are removed) | dies instantly |
| **Body** | loses exactly half of its max health — **2 body shots kill** | takes 50 damage — **2 body shots kill** |

- The same rules apply to the Yangmonster's arrows and to yours. Yes, you can shoot your friends.
- **Left click** to shoot where you are looking. The number of loaded arrows is shown in the control tips and on the scanner.
- **Reloading is visible**: a loaded bow has an arrow nocked on the string. After each shot the string snaps, you pull the
  next arrow up and slide it onto the string (click). You can only shoot once it is nocked — the control tips say
  `(ready)`, `(nocking...)` or `(empty)`.
- Picking up an arrow **loads it into the bow in your inventory** (it does not take a slot). If you have no bow,
  the arrow is carried like a normal item and gets loaded as soon as you pick up a bow.
- The bow and arrows **never spawn as scrap and are not sold** — the only way to get them is to kill a Yangmonster.
  They are saved like normal items if you keep them in the ship.

## Installation

Use a mod manager (r2modman / Thunderstore Mod Manager). **Every player in the lobby needs the mod.**

## Configuration

`BepInEx/config/lethalmod.jeongmonster.cfg` (created after the first launch):

| Section | Setting | Default | |
|---|---|---|---|
| Spawning | GuaranteedSpawn | true | spawn the first Jeongmonster every round (false = it never appears) |
| Spawning | GuaranteedSpawnDelayMin / Max | 10 / 90 | seconds after landing for that first spawn |
| Stats | Health | 4 | shovel hits to kill a Jeongmonster |
| Stats | WalkSpeed / RunSpeed | 3.0 / 9.5 | walking (no scrap) / running (scrap) speed |
| Scrap | ScrapDamage | 20 | damage when it steals your scrap |
| Scrap | EatScrapTime | 4.5 | seconds spent eating the scrap |
| Scrap | SatisfiedTime | 15 | seconds it ignores players after eating |
| Scrap | AnyItemCounts | false | true = flashlights/shovels also count as "holding scrap" |
| Visual | SizeRelativeToPlayer | 1.0 | height of all monsters compared to a player (1.2 = 20% taller) |
| Monsters | EatMonsters | true | hunts and eats other monsters |
| Monsters | BreedAfterEating | true | gives birth after eating a monster |
| Monsters | GrowTime | 3 | seconds for a newborn to grow to full size |
| Monsters | MaxJeongmonsters | 8 | births stop at this many alive |
| Monsters | EatUnkillableMonsters | false | also eat Coil-heads, Jesters, etc. |
| Audio | VoiceVolume | 2.0 | voice loudness of all monsters (1.0 = original sound, max 4.0) |
| Audio | ContinuousVoice | true | the Jeongmonster voice loops nonstop while it is alive |
| Yangmonster | GuaranteedSpawn | true | spawn one Yangmonster every round |
| Yangmonster | SpawnDelayMin / Max | 20 / 100 | seconds after landing for its spawn |
| Yangmonster | Health | 1 | hit points |
| Yangmonster | ShootRange | 22 | it stops and shoots from this distance |
| Yangmonster | DrawTime / ShootInterval | 1.0 / 2.6 | seconds to draw the bow / between shots |
| Yangmonster | ArrowSpeed | 30 | speed of its arrows |
| Yangmonster | AimSpread | 1.6 | random aiming error in degrees |
| Yangmonster | VoiceGap | 2 | seconds of silence between its voice lines |
| Pigmonster | GuaranteedSpawn | true | spawn one Pigmonster every round |
| Pigmonster | SpawnDelayMin / Max | 30 / 110 | seconds after landing for its spawn |
| Pigmonster | Health | 8 | hit points (+1 per scrap eaten, `HealthPerMeal`) |
| Pigmonster | ChaseSpeed / ChargeSpeed | 3.4 / 13 | waddling / charging speed |
| Pigmonster | ChargeRange / ChargeWindup | 11 / 0.9 | it charges from this close, after this warning |
| Pigmonster | SlamDamage / BumpDamage | 40 / 10 | damage of the charge / of a belly bump |
| Pigmonster | RecoverTime | 2.2 | seconds it stays out of breath after a charge |
| Pigmonster | EatScrap / EatTime | true / 3.5 | eats scrap from the floor, seconds per item |
| Pigmonster | GrowthPerMeal / MaxSize | 0.06 / 1.4 | how much it grows per meal / maximum size |
| Pigmonster | DropEatenScrap | true | eaten scrap comes back out when it dies |
| Pigmonster | VoiceGap | 2 | seconds of silence between two plays of its sound |
| Chichimonster | GuaranteedSpawn | true | spawn one Chichimonster every round |
| Chichimonster | SpawnDelayMin / Max | 40 / 140 | seconds after landing for its spawn |
| Chichimonster | Health | 5 | hit points |
| Chichimonster | ChaseSpeed / ZigzagWidth | 4.4 / 1.6 | dancing speed / how far it zigzags to each side |
| Chichimonster | DanceDamage / DropHeldItem | 12 / true | damage when it catches you / you drop your item |
| Chichimonster | DizzyTime / DizzyStrength / Slowdown | 4 / 0.7 / 2.2 | how long, how strongly and how slow you are afterwards |
| Chichimonster | VictoryDanceTime / Cooldown | 1.8 / 3 | its victory dance / minimum time between catches |
| Jwmonster | GuaranteedSpawn | true | spawn one Jwmonster every round |
| Jwmonster | SpawnDelayMin / Max | 40 / 140 | seconds after landing for its spawn |
| Jwmonster | Health | 4 | hit points |
| Jwmonster | WatchedSpeed / UnwatchedSpeed | 1.8 / 5.5 | crawling speed while someone looks at it / while nobody does |
| Jwmonster | LungeSpeed | 9 | speed of its final pounce (within about 3 m) |
| Jwmonster | GrabRange / GrabTime | 1.3 / 2.4 | it grabs your ankle from this close, for this long |
| Jwmonster | BiteDamage / Bites | 12 / 3 | damage per bite / bites per grab |
| Jwmonster | RetreatTime / GrabCooldown | 4 / 6 | seconds it crawls away after a grab / between grabs |
| Bow | ArrowSpeed | 45 | speed of arrows shot by players |
| Bow | ShotInterval | 1.0 | seconds to nock the next arrow after a shot (min 0.65) |
| Bow | ArrowsDropped | 3 | arrows dropped with the bow when a Yangmonster dies |

The host's AI settings are used, so it is best if everyone uses the same config.

### Custom voice
Put a file named `scream.ogg`, `scream.wav` or `scream.mp3` next to `Jeongmonster.dll` to replace the built-in Jeongmonster voice.

## Credits
- Human base models, clothes and skin: [MakeHuman](http://www.makehumancommunity.org) system assets (CC0), generated with MPFB.
- Built with [LethalLib](https://thunderstore.io/c/lethal-company/p/Evaisa/LethalLib/).
