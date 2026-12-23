# Changelog

## Unreleased

- Tornados are much taller: normal ones 145 to 325 m (they were 80 to 180), supertornados 560 to 805 m (they were 360 to 520). They reach as far, pull as hard, throw as high and move as fast as before. Only planes and helicopters notice: the funnel takes them right up to the new top.
- A tornado no longer sinks when it goes out over the sea or down into a valley: its cloud stays up while its foot goes down.
- Over lakes and rivers it stands on the water, not on the bed, and throws up spray there.
- `tornado [seed] [height]` takes the height it really stands at.
- Tornados during jobs. They come by themselves and take the vehicle, with you in it, and the goods during pizza, jelly and furniture deliveries, the hospital and air rescue, taxi, races, the fire brigade, plowing and seeding. Being late or losing the pizza fails the job, and you can start it again.
- During garbage collection, harvesting, wood cutting and building they come too, but loose things stay where they are.
- All other jobs, and any job a story task asks for, are left alone as before.
- No job gets stuck, also when a cheat has stopped its clock. What a job needs and lies out of reach for 20 seconds (on a roof, in a tree, in a closed room, under the ground, behind the edge of the world) comes back to where the tornado took it: goods, patients, garbage bags, bricks, crops, wood and tools, and the taxi or race vehicle with you in it. If that fails three times, the job fails. A player standing beside it only makes it wait a minute.
- The vehicles that stand in the world for the jobs come back the same way, also when nobody is on a job: fire engines, ambulances, garbage trucks, furniture trucks, combine harvesters, tractors with their trailers, and the rescue helicopter. Other parked cars stay where they land.
- One of those that a tornado wrecks or sinks is replaced: half a minute later another one stands where the tornado took it, so there is always an ambulance, fire engine, garbage truck or tractor for the job. The game itself only did that after you had been a few hundred metres away.
- A pizza, patient or other delivery that sinks in the sea is lost and the job fails. Garbage bags, wood, crops, bricks and tools are fished out.
- A new setting for each world, "Tornados during jobs". Off is how it was: none by themselves during a job, and a summoned one takes only traffic and players.

## 0.1.1 (unreleased)

- Tornados work everywhere on and around the island: on every beach, at sea, in a boat, on a roof, in the air. Only caves and closed rooms are left out. In 0.1.0 the outer beaches said "Go outside first" (about a tenth of the shore), and people there were dragged but not lifted.
- Boats fly. A boat with someone in it was let go at once far out at sea, and fast ones such as the jet ski could pull away from right beside the funnel. Now every boat near the funnel is lifted out of the water and thrown, back onto the water if there is any in reach. At the edge, full speed still gets you away.
- Empty boats go up and come down as fast as cars do.
- Near the edge of the world nothing is thrown at the walls or through them, also with Playable Area Expansion.
- A greyed out button gives the real reason, and the log says where you were.

## 0.1.0 (2026-12-23)

The first release: tornados on Wobbly Life's island. Single player and split screen; the mod stays off in online games.

Game versions: 1.2, 1.1, 1.0 and 0.9.6.5. Needs ModdingToolkit 0.4.8.

- Two sizes, normal and supertornado. They come by themselves in free roam, or you summon them from the mods menu or the console (`tornado`, `tornado super`, `tornado stop`). Up to five at once.
- Each one starts with a 40 s warning: dark sky, rising wind, rain, thunder and air raid sirens. Then it forms, dangerous from half way on, and crosses the island for about six minutes. It fades out of sight or over the sea, not in front of you.
- They drag, lift and throw players, loose things and vehicles, planes and helicopters too. Flying near one is a fight; in the funnel you are whirled round without control and flung out, and can try to save it. About one in three aircraft blows up, half in a supertornado; the pilot survives. Indoors, in tunnels and well under a roof you are safe.
- Dust, litter and spray blow round them, with their own wind sound and a deep rumble. The funnel and dust stay out of buildings.
- Settings for each world, and fine-tuning with `config disasters`.
- The world save is backed up before the first tornado each time you load it.
