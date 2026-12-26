# Changelog

## Unreleased

- Each flood height is now a range, so the water doesn't stop at the same line every time.
- A new flood height, **Mountain (huge)**: the sea rises over the whole island up to the snow village, in about 9 minutes. Only the summon page and the console (`flood mountain`) start it.
- You can summon a new flood while the last one goes down. It goes on from the water's level.
- Boats and other vehicles no longer stay in the air after a flood or a tornado, also ones no player has been near.
- People in the water swim: a front crawl when moving, treading water when still, a breaststroke under water, slower when tired. As fast as before. Off with the fine-tuning `swimpose`.
- The mud a flood leaves is light brown with a darker middle, lit like the ground, with crisp edges and drops round it.
- The menu's rows are now named Tornado, Supertornado and Flood, so no name is cut off.
- Each summon button opens a page: how high, how big, how many, how long. Floods are named by the place they reach; Farm floods are higher, and a saved "Small" is now City (medium).
- A tornado pulls swimmers in too, also when they hold still.
- The Cheats Menu's No knockouts no longer keeps tornados off you or your vehicle. You are thrown without being knocked out, and get up as soon as you land.
- A car, plane or helicopter loses its drive while it floats or is under water, and has it again half a second after it is out. Boats and sea planes are as before.
- One setting, "How often disasters come", for tornados, supertornados and floods together: Off, Very rare, Rare, Sometimes, Often (the default, about every 45 minutes of play) or Very often (every 15 to 20). Floods can now come by themselves.
- A slider each for how likely a tornado, a supertornado and a flood are. A supertornado now comes alone.
- With the default settings tornados come a little over half as often as before; choose Very often for more. An old choice of your own is carried over: Often becomes Very often, Sometimes becomes Often, Rare becomes Sometimes.
- The time waited is kept for each world. The pause menu and standing still for 5 minutes don't count.
- A natural storm no longer brings a tornado of its own.
- The storm's big waves now run in over flooded land.
- A storm sea: rain and the game's storms raise waves round the island, and clear weather lets them calm down. A tornado's storm raises them too. Boats climb, roll and can tip over; heavy ones feel short waves less, and an empty boat that lies upside down turns up again. In calm water boats handle as in the unmodded game.
- A high sea looks like one: dark fronts, white breaking tops, lines of foam, spray and a longer view through the storm's fog.
- A tornado takes a boat out of the waves' hands while it has it.
- The sea plane rides the waves too.
- Boats tip over more easily in high waves: `wavehighweight` is 0.3 by default.
- People float in the waves and can swim back to their boat and climb aboard from any side (`waveswim`), and loose floating things ride along.
- A swimmer gets out of the water at any ledge up to about 1.25 m: jump or grab at it, or use "Climb out" (`waveclimb`, `climbreach`).
- Empty boats lie at anchor in the waves (`waveanchor`); one a tornado dropped anchors where it comes down.
- The storm sea has its own sound: wind, sea and breaking crests (`wavesound`).
- A "Storm sea" group of settings on the mod's "All worlds" page, `config disasters <name> <value>` for each, and `waves` in the console for the state.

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
