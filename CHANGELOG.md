# Changelog

## 0.5.0 (unreleased)

- While a script's game mode is running, there are no disasters. One that's under way stops when the mode starts and doesn't come back afterwards. Water from a flood needs half a minute to a bit over a minute to go down.
- The time until the next disaster stands still during a game mode.
- A game mode can leave disasters on.
- Needs ModdingToolkit 0.9.0. CWAN updates it for you.

## 0.4.0 (2026-12-31)

- New: the power plant meltdown. Summon it from the menu, in three sizes. The plant sounds its alarm from its own speakers, and the alarm carries across town. It never comes by itself.
- New: the plant really erupts. Its chimneys clog, swell and shiver, then blow like a volcano: fountains of glowing green goo, thick green smoke, goo running down the cooling towers, and a shaking ground near the plant.
- New: goo all over the island, thickest at the plant and thinner farther away. It runs together into big blobs on roads and roofs and drips down walls. Green vapour rises from it and a green fog hangs about.
- New: a ring on the ground shows where a big blob is about to land, so you can run.
- New: the goo turns you and your car green. Run into it and you slip, drive into it and you slide and leave more behind.
- New: clean it up with green mops or a fire engine's hose. A small bar shows how far the clean-up is. The goo dries up in about 7 to 8 minutes on its own, and faster with your help.
- New: the power plant has its own green fire engines, "as if it knew this would happen". They turn up once the chimneys have blown. One drives up to wherever you are, and more crews get to work where goo has landed with mops and hoses, most of them near the plant.
- New: the goo has its own sounds. It splats, splashes, squelches under your feet, and quietly pops around you. New fine-tuning: `goosound`, how loud they are.
- Tsunamis now come by themselves, like tornados and floods. Rarely: about one disaster in fifteen. They always reach the city; the farm and the mountain stay dry. Never during a job.
- New settings per world: Tsunamis (on) and Chance of a tsunami (0.1). Existing worlds get them switched on.
- Once a tsunami's wave is through, the water drains as calmly as a flood's.
- A tsunami always sounds the sirens, also when they sounded for something else a moment ago.

## 0.3.2 (2026-12-29)

- Fixed: helicopters lost their rotor when they only touched the sea or a flood's shallows, and could not take off again. Now the water has to be above the middle of the helicopter.
- Where Disasters is off for the world, its rule that water stops engines is off too.

## 0.3.1 (2026-12-29)

- Fixed: the city tunnel looked flooded in a storm and after a flood, and cars lost their engine in it.
- Tsunamis run about two and a half times as fast. On foot you can't outrun the wave any more, in a car you might. Go when the sirens sound: once it is at the shore it's mostly too late.
- Tsunamis come from the south, the east or the west, and each one runs a bit slower or faster. The warning says where it comes from.
- New fine-tuning: `tsunamisea` and `tsunamiland`, the wave's speed.
- Tsunamis roll boats over when they are hit side-on. Whoever is in one that turns over ends up in the water.
- Big ships heel and stay up.
- Swimmers at sea are no longer thrown out of a tsunami's crest.
- A strong current sweeps everything along: out toward the wave before it arrives, inland with it, and back as the water drains.
- Bumper boats and pool toys float up when a flood covers their pool. The bumper boats go back into it afterwards.
- New fine-tuning: `tsunamiroll` and `tsunamicurrent`.

## 0.3.0 (2026-12-28)

- New: tsunamis. Start one from the Disasters menu, in three sizes: Beach (small), City (medium) or Farm (big).
- The sirens sound and the sea pulls back. Then one giant breaking wave comes in and turns into a flood. Time to run!
- The wave knocks you down and sweeps you off. You can't drown until the water has got as far as it goes.
- Boats ride the wave, and can flip.
- Known limits: tsunamis don't come by themselves yet, and the wave has no sound of its own yet. A Farm (big) one can't be outrun from everywhere.

Game versions: 1.2, 1.1, 1.0 and 0.9.6.5.

## 0.2.0 (2026-12-27)

- New: floods. Choose how high: the beach, the city, the farm, or Mountain (huge), which leaves little more than the snow village dry. Your world is backed up first, as before a tornado.
- New: a storm sea. Rain and storms raise big waves that run over flooded land, and boats climb, roll and can tip over.
- People swim in the waves, and can climb aboard boats and out onto ledges.
- Each summon button now opens a page of choices: how high or how big, how many, how long.
- One new setting says how often disasters come, and a slider each says how likely each one is.
- Floods can now come by themselves. Tornados come less often by default (your old choice is carried over), and a supertornado comes alone.
- With the Cheats Menu's No knockouts on, tornados still take you and your vehicle.
- Cars, planes and helicopters have no drive while they float or are under water.
- A flood leaves mud and litter behind, and it gets cleaned up over time.
- A boat left hanging in the air with nobody near is put back or set down.
- Known limits: you can't climb out while holding something, and if you drown very deep, coming back can take over a minute.

Game versions: 1.2, 1.1, 1.0 and 0.9.6.5.

## 0.1.2 (2026-12-24)

- Needs ModdingToolkit 0.5.0. CWAN updates it for you.
- Plays better beside other mods. A tornado tells them what it is carrying, so they can leave it alone, and it leaves alone what another mod is holding.
- A tornado that is still forming takes low planes again.

Game versions: 1.2, 1.1, 1.0 and 0.9.6.5.

## 0.1.1 (2026-12-23)

- Tornados come during jobs too: deliveries, hospital and air rescue, taxi, races, fire brigade, plowing and seeding. They take your vehicle, with you in it, and the goods. Lose the pizza or run out of time and the job fails; you can start it again.
- During garbage collection, harvesting, wood cutting and building, loose things stay where they are. Other jobs, and jobs for a story task, are left alone.
- No job gets stuck. What it needs and lies out of reach for 20 seconds comes back to where the tornado took it. The world's ambulances, fire engines, garbage trucks and tractors come back too, and a wrecked one is replaced after half a minute.
- A new setting for each world, "Tornados during jobs", turns this off.
- Tornados are much taller, but reach, pull and move as before. Only planes and helicopters are carried higher.
- Over the sea and in valleys a tornado's cloud stays up, and on lakes and rivers it stands on the water and throws up spray.
- Tornados work everywhere on and around the island: every beach, at sea, in a boat, on a roof, in the air. Only caves and closed rooms are left out.
- Boats fly. Near the funnel every boat is lifted and thrown, back onto the water if there is any in reach. At the edge, full speed still gets you away.
- Nothing is thrown at the walls at the edge of the world or through them, also with Playable Area Expansion.
- Once you have the controls of a thrown plane or helicopter back, the mod no longer slows its fall.
- A greyed out button gives the real reason.
- In a new world that was never saved, the backup is made at the first save, instead of an error in the log.
- `tornado [seed] [height]` takes the height it really stands at.

## 0.1.0 (2026-12-23)

The first release: tornados on Wobbly Life's island. Single player and split screen; the mod stays off in online games.

Game versions: 1.2, 1.1, 1.0 and 0.9.6.5. Needs ModdingToolkit 0.4.8.

- Two sizes, normal and supertornado. They come by themselves in free roam, or you summon them from the mods menu or the console (`tornado`, `tornado super`, `tornado stop`). Up to five at once.
- Each one starts with a 40 s warning: dark sky, rising wind, rain, thunder and air raid sirens. Then it forms, dangerous from half way on, and crosses the island for about six minutes. It fades out of sight or over the sea, not in front of you.
- They drag, lift and throw players, loose things and vehicles, planes and helicopters too. Flying near one is a fight; in the funnel you are whirled round without control and flung out, and can try to save it. About one in three aircraft blows up, half in a supertornado, and most planes whose pilot does nothing; the pilot survives. Indoors, in tunnels and well under a roof you are safe.
- Dust, litter and spray blow round them, with their own wind sound and a deep rumble. The funnel and dust stay out of buildings.
- Settings for each world, and fine-tuning with `config disasters`.
- The world save is backed up before the first tornado each time you load it.
