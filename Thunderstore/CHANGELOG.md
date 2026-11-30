# Changelog

## 1.4.2
- **Chichimonster and Jwmonster faces reshaped to look like the real people.** The 3D shape of the face is now
  measured from all five photos (front, left, right, top and bottom) and the head is fitted to it: a higher nose,
  fuller lips and chin, round full cheeks, and a soft jaw that runs smoothly into a thicker neck. Before, only the
  outline seen from the front was matched, so from any other angle they had flat noses, hollow cheeks and a long,
  square jaw.
- The face photo is now pinned to the head with hundreds of face points instead of about twenty, and the side photos
  line up with the new shape, so the faces also match the photos from the side.

## 1.4.1
- **Jwmonster now crawls like a spider**: on its hands and the tips of its toes, body hanging low, elbows and knees jutting
  up like spider legs. It skitters in jerky bursts (freeze, snap its head sideways, dart forward), lifts its legs high,
  and pounces when it gets within about 3 m (`LungeSpeed`). It still creeps slowly while you look at it.
- When Jwmonster dies it flips onto its back and curls its legs up like a dead spider.

## 1.4.0
- New faces for **Jeongmonster** and **Yangmonster**, made from new front-facing photos. The head shape is now fitted
  to the photo (eye distance, nose/mouth height, face outline) so they look much more like the real people.
- New monster: **Chichimonster**. Hands behind its head like it is surrendering, it crab-dances toward you sideways in a
  zigzag. If it catches you: 12 damage, you drop what you are holding and you are dizzy and slow for 4 seconds.
  5 HP, exactly one per round. Wears round metal glasses and a black "C'EST LA VIE" hoodie like the real person.
- New monster: **Jwmonster**. It never stands up and crawls across the floor; slow while you watch it, very fast when
  nobody looks. It grabs your ankle (you cannot walk away) and bites 3 times. Hitting it makes it let go.
  4 HP, exactly one per round. Round gold glasses, mustache, grey zip hoodie.
- The two new monsters have no sound yet (it will be added later).
- Chichimonster and Jwmonster faces use photos from several angles (front, left, right, top) for the face, ears,
  sides of the head and hair.
- Jeongmonster never attacks or eats Chichimonsters or Jwmonsters either.
- New config sections `Chichimonster` and `Jwmonster`.

## 1.3.0
- New monster: **Pigmonster**, a morbidly obese glutton in glasses with a toothy grin. Exactly one spawns every round.
  It repeats its sound nonstop with a 2 second pause (same loudness as the other monsters).
  - Eats scrap lying on the floor inside the facility (the item is gone); every meal makes it bigger and gives +1 HP.
  - Waddles after players, then leans back, snorts and charges belly-first: 40 damage and a big knockback.
    Walking into you bumps you away (10 damage). After a charge it stops to catch its breath.
  - 8 HP. When it dies, all the scrap it ate drops back out with the same value.
  - Jeongmonster never attacks or eats Pigmonsters.
- **Bow reload motion**: a loaded bow now shows an arrow nocked on the string. After every shot you can see the
  string snap and the next arrow being pulled up and nocked (with a click); you can shoot again once it is nocked.
  The control tips show `(ready)`, `(nocking...)` or `(empty)`. `ShotInterval` (the reload time) now defaults to 1.0.
- Yangmonster arrows hit whatever is in the line of fire again, including Jeongmonsters and Pigmonsters
  (reverts the 1.2.4 change; the friendly fire is intended).

## 1.2.4
- Yangmonster's arrows now fly straight through Jeongmonsters (and other Yangmonsters) instead of hitting them,
  so the two monsters really never hurt each other. Arrows shot by players still hit every monster.

## 1.2.3
- Yangmonster has a higher nose bridge (the 3D nose was too flat compared to the real person).

## 1.2.2
- Yangmonster's face is now made from a front-facing photo (plus a side photo for the ears and the sides of the
  head), so it finally looks like a real person instead of a stretched low-angle selfie. Its expression is now a calm,
  closed-mouth stare.

## 1.2.1
- Rebuilt the Yangmonster's face. The source photo was taken from below at a steep angle, which made the old face
  look badly distorted (huge nostrils, smeared eyes, a black hole for a mouth). The photo is now straightened into a
  frontal face first (face-mesh fitting, with the hidden side filled in from the visible side), and the open mouth
  now shows the teeth from the photo.

## 1.2.0
- New monster: **Yangmonster**, a fragile archer (1 HP). Exactly one spawns every round; it walks into range,
  draws its bow and shoots. It talks nonstop: one of its three lines at random, a 2 second pause, then another.
- New items: **Bow** and **Arrow**. They never spawn as scrap and are not sold; a Yangmonster drops a bow and
  three arrows when it dies. Arrows you pick up are loaded into your bow automatically.
- Arrow rules (monster and player arrows alike): a headshot kills any monster or player instantly,
  a body shot takes exactly half of the max health (players: 50), so two body shots kill.
- Jeongmonster never attacks or eats Yangmonsters.
- Jeongmonster now plays a birth sound when it gives birth.
- Both monsters now wear a T-shirt with a photo printed on the front and back.
- New config sections `Yangmonster` and `Bow`.

## 1.1.1
- Each round now starts with exactly one Jeongmonster, and it no longer spawns naturally at all:
  the only way there can be more is by eating other monsters and breeding.
- Removed config `SpawnWeight` and `MaxCount` (no longer used).

## 1.1.0
- Jeongmonster now hunts other monsters inside the facility and eats them (killable monsters by default).
- After eating a monster it squats down and gives birth to a baby Jeongmonster. The baby grows from tiny to full size
  in 3 seconds and then behaves like any other Jeongmonster.
- New config section `Monsters`: `EatMonsters`, `EatUnkillableMonsters`, `BreedAfterEating`, `GrowTime`,
  `MaxJeongmonsters`, `PreyRange`.

## 1.0.3
- The monster voice now loops nonstop while it is alive (it starts again as soon as it ends).
- Voice is twice as loud by default. Config `ScreamVolume` replaced by `VoiceVolume` (1.0 = original, default 2.0)
  and new `ContinuousVoice` toggle.

## 1.0.2
- Jeongmonster is now normal human size: it is automatically scaled to the same height as a player (eye to eye).
- Config `ModelScale` replaced by `SizeRelativeToPlayer` (1.0 = same height as a player).

## 1.0.1
- One Jeongmonster is now guaranteed to spawn inside the facility every round (exactly one by default).
- New config: `GuaranteedSpawn`, `GuaranteedSpawnDelayMin`, `GuaranteedSpawnDelayMax`. `MaxCount` now defaults to 1.

## 1.0.0
- First release: Jeongmonster, an indoor monster with a custom human model, custom voice and two behaviours
  (scrap thief / player eater).
