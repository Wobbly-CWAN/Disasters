# Disasters

Tornados, floods, tsunamis and a storm sea for Wobbly Life's island. A tornado drags you, lifts you and throws you, and takes loose things and cars with it. A flood raises the sea over the streets, up to the snow village if you ask for it. A tsunami sends one giant wave in from the sea. A power plant meltdown covers the island in green goo, and you help clean it up. In a storm the sea gets big waves, and boats roll on them.

**Single player and split screen only for now.** In an online game the mod stays off.

While a script's game mode runs, there are no disasters. They can come again when it ends.

## What you need

- Wobbly Life on Steam, game version 1.2, 1.1, 1.0 or 0.9.6.5
- BepInEx 5 and [ModdingToolkit](https://github.com/Wobbly-CWAN/ModdingToolkit) 0.9.0 or later. CWAN installs both for you.

Version 0.4.0 has been run in the game on Steam, on game versions 1.2, 1.1, 1.0 and 0.9.6.5.

By hand: unzip the release into `BepInEx/plugins`, so you get `BepInEx/plugins/Disasters/Disasters.dll`.

The release also has a zip for PC Game Pass (`Disasters-IL2CPP-...`). CWAN has both. Version 0.4.0 has been run in the Game Pass game with ModdingToolkit 0.5.0 and 0.7.1.

## What happens in a tornado

1. You get a warning, 40 seconds long. The sky darkens, the wind picks up, rain and thunder start, and air raid sirens sound all over the island.
2. The tornado forms. That takes about a minute, or a minute and a half for a supertornado. It is dangerous already: the wind drags you from about half way on, and just before the funnel touches the ground it starts to lift. Aircraft are thrown as soon as they fly into what hangs from the cloud.
3. It comes across the island. A summoned one reaches you about two and a quarter minutes after you press the button. A supertornado takes about three and a half. Then it travels on, for about six minutes in all. It fades once nobody can see it, or out over the sea.
4. In the open, you are dragged in, lifted and thrown. Press jump after you land to get up. Falls do not hurt.

A normal tornado is about 145 to 325 m tall and throws you from 45 m up at most. A supertornado is about 560 to 805 m tall and throws people from 100 to 140 m.

**Hiding:** go indoors, into a tunnel, or at least two metres in under a real roof. A doorway or a shop ledge is not enough.

**Driving:** a car or boat with someone in it is pulled less. Keep driving and you can get away. Stop close to the tornado and it takes the car with you in it. A boat gets away only from the edge: near the funnel it goes up, however fast it is, and comes down on the water if it can.

**Flying:** planes and helicopters are taken too, parked or in the air: the wind hits them in blows that roll them and tear the nose round, harder the nearer they are. At the edge you can still turn away; close to the funnel you can't. Don't count on just flying past: the wind can draw a passing plane in. Inside you have no control: it whirls you round for 5 to 10 seconds, junk hits you, and it flings you out. Then try to save it. About one in three blows up in a normal tornado and one in two in a supertornado, fewer with a good pilot. A plane whose pilot does nothing usually crashes. You survive that. Parked ones with nobody inside usually end up wrecked. Fly above the funnel's top and you are safe. `config disasters aircraft 2` makes it rougher, `0` leaves aircraft alone.

## The storm sea

Rain and the game's storms, a tornado's storm among them, raise waves on the sea round the island, and clear weather lets it calm down. There is no button for it: the weather decides, and a flood brings its own storm, with the waves you pick on its page.

Nothing but the water moves a boat: its height, slope and speed. Big boats feel heavy and move less than the water. A steep wave from the side can roll a boat over, and an empty one that lies upside down turns up again after a while. A boat that a tornado or another mod has claimed is left to it.

**Big waves on land:** the storm's big waves now run in over flooded land. The deeper the water the higher they are, houses hold them back until the crest goes over the roof, and in a big flood the streets get the full sea.

**People float** in these waves, on this PC's players. You ride them, breakers dunk you, and in a disaster's sea one can now and then drown you. The stick swims at less than half walking speed, someone knocked out wakes after a few seconds in the water or on a deck (longer while holding on to something), and a swimmer at a hull gets "Climb aboard" from any side, on the game's interact key. In calm water you sink as in the game, and with the fine-tuning setting `waveswim` at 0 you do in waves too. Loose things that float near you ride along.

**Climbing out:** a swimmer gets onto a ledge up to about 1.25 m over the water. Face it and jump or grab; holding the button or pressing a moment early works too, and a fixed ledge offers "Climb out". Tired swimmers can as well. `climbreach` sets the height, `waveclimb 0` turns it off.

**Swimming:** a swimmer does a front crawl when moving, treads water when still and swims breaststroke under water, slower when tired. The speed is the same as without. `swimpose 0` turns it off; `swimlean`, `swimrate` and `swimarms` change how it looks.

**The sea plane rides the waves too.** It climbs and leans with them, takes off from them and lands on them, and an empty one is held and anchored like a boat. In a full storm the waves can turn an empty one over, again and again.

**Empty boats lie at anchor.** Get out of a boat on purpose and it stays by where you left it. Fall off and it drifts for up to a minute first. One that a tornado carried off anchors where it comes down in the water. `waveanchor 0` lets them drift.

**Sound:** wind, sea and breaking crests, all from the game's own sounds. `wavesound` sets how loud, 0 for none.

It follows the world's "Disasters on in this world" switch and stays off in online games. Its settings are the "Storm sea" group in the mods menu: `waves` (0 is the game's flat sea), `wavestorm`, `wavefoam`, `wavespray` and the other `wave...` names, each with `config disasters <name> <value>`. `waves` alone in the console prints the sea's state.

## Summon and stop

Open the mods menu with R3 (click the right stick), Tab or F2, then choose **Disasters**.

- **Tornado**
- **Supertornado**
- **Flood**
- **Tsunami**
- **Plant meltdown**
- **Stop all** ends every tornado over a few seconds, and a flood or tsunami over about half a minute (from the mountain's height, a bit over a minute). It also stops a meltdown and clears its goo.

You can summon a new flood while the last one goes down, during **Stop all** too. It goes on from the water's level: a higher one rises again after 20 seconds of warning, a lower one goes down to its own height and stays.

**Tornado**, **Supertornado**, **Flood**, **Tsunami** and **Plant meltdown** each open a page. **Start** is its first row, so two presses summon one as before. The rows under it set up this one summon, with left and right:

| Page | Rows |
|---|---|
| Tornado, supertornado | Size; How many (up to "Most tornados at once"); Stays (at least how long) |
| Flood | How high; Waves (Low, Normal, Huge); Water rises (Slow, Normal, Fast); Stays high (1.5 to 10 minutes) |
| Tsunami | How high: Beach (small), City (medium) or Farm (big) |
| Plant meltdown | How much: A small one, A meltdown or A big meltdown |

A flood is named by the place it reaches:

| Height | What goes under |
|---|---|
| Beach (small) | The resort and the docks. The city stays dry |
| City (medium) | Over the first floors in the city. The village goes under |
| Farm (big) | Up to the farm. Only towers stick out |
| Mountain (huge) | Nearly the whole island: the snow village and the peak stay dry. About 17 minutes. Only when you ask for it |
| Random | Mostly City, sometimes Farm, never only the beach |

Each flood comes out a bit higher or lower: a height is a range, not one line on the walls.

Your picks stay until you close the game, **Back to normal** clears them, and each player in split screen has their own. They don't change the world's settings, or the disasters that come by themselves.

If a button is greyed out, the text under it says why. Both work on the island and the sea round it. A tornado can't be summoned in a cave or a closed room. A flood can.

In the console (F6): `tornado`, `tornado super`, `tornado stop`, `tornado info`, `flood`, `tsunami` (`tsunami beach`, `city` or `farm`), and `goo` (`goo small`, `goo big` or `goo stop`).

Tornados and supertornados also come by themselves, in free roam and during many jobs. Floods and tsunamis come by themselves too, but never during a job. A meltdown only comes when you summon it.

## In a flood

A minute of warning, then the sea rises, stays high for a while and goes down again. Climb, get on a roof or take a boat. Swimmers tire after 40 seconds in a flood's water (a setting); holding on to something or standing rests you.

Cars, planes and helicopters lose their drive while they float or are under water, and have it again half a second after they are out. Boats, sea planes and the flying car drive on. Afterwards the streets are left with mud and litter, which gets cleaned up over time, and things that drifted off are brought back.

## In a tsunami

The sirens sound for half a minute while the sea pulls back. Then it goes quiet, and one giant breaking wave comes in from the south, the east or the west and turns into a flood. The warning says which. No two run at quite the same speed. You have a bit over a minute and a half until it reaches the shore, so run for high ground. Once the wave is on land you can't outrun it on foot. In a car on a clear road, maybe.

The wave knocks you down and sweeps you off. You can't drown until the water has got as far as it goes, which leaves time to swim to a roof. Boats ride the wave and can flip.

A tsunami also comes by itself now and then, about one disaster in fifteen, and that one is a City (medium) one. Tsunamis start only while no flood is under way. The wave has no sound of its own yet. From a Farm (big) one you can't run from everywhere.

## Power plant meltdown

The power plant's alarm sounds from speakers at the plant, and its chimneys clog, swell and shiver. After about 40 seconds they erupt like a volcano. Green smoke rises over the plant, and balls of glowing green goo fly out over the island. A green ring shows where a big drop will land. Stand too close and you turn green, or get knocked over.

The goo lands in blobs that run together. It lies thickest round the plant and thinner farther away, on the ground, on roofs, and on walls, where it drips. A green fog hangs about, and green smoke rises from the goo.

Walk into it and you turn green. Run into it and you slip. Drive into it and your car turns green, slides and leaves more goo behind. Nobody drowns in it and nothing breaks.

### Cleaning up

When the plant stops spitting, green mops lie near you. Wipe the goo with a mop, or wash it off with a fire engine's hose. The power plant has its own green fire engines, as if it knew this would happen. No engine or worker turns up before the chimneys blow. After that they come with workers who help.

Other crews get to work around the island where goo has landed, most of them near the plant.

A small **Cleanup progress** bar shows how far you are, and "+5% cleaned up!" pops up as you go. Left alone, the goo dries up in about 7 to 8 minutes. Help out and it goes faster.

### Meltdown settings

It has no world settings of its own. It follows "Disasters on in this world", and with "Air raid sirens" off the plant's alarm stays silent. `goosound` sets how loud the goo is, and `sirens` how loud the alarm is.

You can't summon one while a tornado, flood or tsunami is here. If a friend joins your game, the meltdown ends.

## How often they come

One timer for all disasters. "How often disasters come" sets the average play time from the start of one to the start of the next; the real time is random, from about a third of it to not quite twice. When one is due, the four chance sliders decide which: a higher number comes up more often than a lower one, and they don't change how often disasters come.

| Level | Average |
|---|---|
| Very often | 15 to 20 minutes |
| Often (default) | 45 minutes |
| Sometimes | 2 hours |
| Rare | 8 hours |
| Very rare | 36 hours |
| Off | only when you summon one |

Only play time counts: on the island, not in the pause menu or options, and not after 5 minutes without anyone moving. After a disaster there are 5 quiet minutes, and after loading a world 2. The time is kept for each world.

## Tornados during jobs

| Jobs | What happens |
|---|---|
| Pizza, jelly and furniture delivery, hospital, air rescue, taxi, races, fire brigade, plowing, seeding | As in free roam. Your vehicle flies with you in it, and so do pizzas and patients |
| Garbage, harvesting, wood cutting, all building jobs | Vehicles and players fly, loose things stay |
| All other jobs, and any job a story task asks for | None come by themselves. A summoned one takes only traffic and players |

You can lose a pizza in the sea or run out of time. Then the job fails and you can start it again. What lands where nobody gets to it comes back after 20 seconds to where the tornado took it: goods, tools, and your taxi or race vehicle when it's stuck on a roof or on its side. Fire engines, ambulances, garbage and furniture trucks and farm vehicles do too, job or not. If you stand beside it, it takes a minute. So every job can still be finished or fails by itself, also with its clock stopped by a cheat. When a tornado wrecks or sinks one of those vehicles, another one stands where the tornado took it about half a minute later.

With several players on different jobs, the strictest one counts for everyone. You can turn all this off with the setting "Tornados during jobs".

## Settings for each world

Pause, choose **Mods**, then on the **This world** tab pick **Disasters**.

| Setting | Default | What it does |
|---|---|---|
| Disasters on in this world | on | Off: the mod does nothing in this world |
| How often disasters come | Often | Off, Very rare, Rare, Sometimes, Often or Very often, see above |
| Chance of a tornado | 1 | 0 to 1. 0: never by itself, but its button still works |
| Chance of a supertornado | 0.1 | As above. A supertornado comes alone |
| Chance of a flood | 0.3 | As above |
| Chance of a tsunami | 0.1 | As above. Always a City one |
| Tornados | on | Off: no tornados, not even from the buttons |
| Tornados during jobs | on | Off: none come during a job, and a summoned one takes only traffic and players |
| Most tornados at once | 5 | 1 to 5, supertornados included |
| Supertornados | on | Off: no supertornados, not even from the button |
| Air raid sirens | on | Off: the warning comes without sirens, and the power plant's alarm is silent |
| Floods | on | Off: no floods, not even from the button |
| Flood size | Random | Random, Beach (small), City (medium) or Farm (big), see above |
| Flood length | 1 | 0.5 to 2. 1 is about 12 minutes from the sirens to dry land |
| Swimming in a flood | 40 s | How long you swim before you tire: 20 to 120 s, or never tired |
| Floating things | Normal | Normal, Few or None. Fewer is lighter on a slow PC |
| Tsunamis | on | Off: no tsunamis, not even from the button |

## Fine-tuning

These are for all your worlds on this PC. Each one for tornados is a multiplier, and 1 is the normal game. Change them in the mods menu or with `config disasters <name> <value>` in the console.

| Name | Range | What it changes |
|---|---|---|
| `warning` | 0 to 4 | Length of the warning. 0: no warning and no sirens |
| `sirens` | 0 to 2 | Siren loudness. 0: silent |
| `sirenpause` | 0 to 4 | Quiet time after the sirens. 1 is 5 minutes, 0 sounds them for every tornado. A tsunami always sounds them |
| `sound` | 0 to 1.4 | Wind loudness |
| `rumble` | 0 to 2 | The deep rumble under the wind |
| `goosound` | 0 to 2 | How loud the goo's own sounds are (not the alarm). 0: silent |
| `shake` | 0 to 3 | Camera shake. 0: none |
| `size`, `supersize` | 0.3 to 2, 0.3 to 1.5 | How tall tornados are. In the console write `global:size`, because the flood has a Size setting too |
| `strength` | 0.2 to 3 | How hard they drag and lift |
| `aircraft` | 0 to 2 | How rough they are on planes and helicopters. 0 leaves them alone |
| `speed` | 0.3 to 3 | How fast they travel |
| `props`, `debris` | 0 to 3 | Flying junk and dust. Lower them if your frame rate drops |
| `objects` | 0.3 to 2 | How many real things they can hold. More costs frame rate |
| `rooms` | 0 or 1 | 1 keeps dust and funnel out of buildings, 0 shows them everywhere |
| `tsunamisea`, `tsunamiland` | 26 to 80, 20 to 40 | How fast a tsunami's wave runs over the sea and over level land, in metres a second. Each one runs at 0.85 to 1.25 times this. Uphill it slows down, but never under 14. 60 and 28 |
| `tsunamiroll` | 0 to 2 | How easily a tsunami rolls boats over. 0 is how it was in 0.3.0. 1 |
| `tsunamicurrent` | 0 to 2 | How strongly a tsunami's water pulls everything along. 1 |

`config disasters` lists all of them.

## Your save

The mod backs up your world before the first disaster each time you load it. The backup goes to `CWAN-backups`, next to your saves. A new world that was never saved has nothing to back up yet, so that happens at its first save.

## Known limits

- No online games yet.
- Island only. Nothing happens in Space.
- People and animals in the game are not picked up.
- Hot air balloons, UFOs, space ships, hovercraft and bumper boats stay where they are.
- Some things are left alone on purpose, such as puzzle pieces, money and finds.
- Buildings are not damaged.
- You can still see the storm from inside, through windows and doors.
- After a flood a few loose props may be missing or moved until the game brings them back.
- You can't climb out of the water while you hold something.
- If you drown very deep, coming back can take over a minute.
- A boat left hanging in the air with nobody near is put back where it belongs, or set down.
- With the Cheats Menu's "No knockouts" on, a tornado still lifts and throws you. You are not knocked out: you go limp while it has you and get up when you land.

## Building

```
dotnet build Disasters/Disasters.csproj -c Release
```

It uses [WobblyCWAN.Sdk](https://github.com/Wobbly-CWAN/WobblyCWAN.Sdk) and builds for Steam (`bin/Release/net472/`) and PC Game Pass (`bin/Release/net6.0/`). Tests that need no game: `dotnet run --project DisastersTests -c Release`.

For the in-game self-test, copy `local.env.example` to `local.env`, fill it in, and run `DisastersSelfTest/run.sh`. It needs a ModdingToolkit checkout with its test kit built.

## Thanks

The sirens, the plant's alarm, the deep wind and the goo's sounds come from recordings that their authors shared as CC0 on Freesound. Thank you.

- [Tornado Warning Siren](https://freesound.org/people/qvantor/sounds/882920/) by Qvantor
- [Air raid siren (Prague)](https://freesound.org/people/nooly/sounds/382611/) by nooly
- [Alarm, Air Raid Siren, Test, Devonport](https://freesound.org/people/audiojacked/sounds/336640/) by audiojacked
- [BoardwalkSurround](https://freesound.org/people/conradhughes/sounds/165512/) by conradhughes, recorded during Typhoon Samba in South Korea, 2012
- [Alarm](https://freesound.org/people/randomwizkid/sounds/706111/) by randomwizkid
- [Epic_Hit_rhapsodize](https://freesound.org/people/Rhapsodize/sounds/688612/) by rhapsodize
- [Ship_Hit_Shields](https://freesound.org/people/lambich/sounds/350602/) by Lambich
- [Slime Jump 1](https://freesound.org/people/qubodup/sounds/751341/), [Slime Jump 2](https://freesound.org/people/qubodup/sounds/751342/), [Meat Slime Hit Layer 3](https://freesound.org/people/qubodup/sounds/877027/) and [Big Water Splash](https://freesound.org/people/qubodup/sounds/442773/) by qubodup
- [boiling eggs water bubbling slime slime-sound venom monster alien creature liquid squish foley horror zoom-h5 xy-microphone](https://freesound.org/people/dimapain/sounds/865644/) by dimapain
- [gretzos2](https://freesound.org/people/ady_vornicu/sounds/200288/) by ady_vornicu
- [Bubbles 001](https://freesound.org/people/ristooooo1/sounds/539823/) by ristooooo1
- [Bubble bursting, popping](https://freesound.org/people/ianslattery/sounds/168861/) by ianslattery

## License

[LGPL-3.0](LICENSE).
