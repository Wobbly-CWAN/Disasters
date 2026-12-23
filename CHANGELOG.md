# Changelog

## 0.1.0 (unreleased)

- A tornado is warned of 40 s before it starts to form, whether you summon it or it comes by itself: the sky darkens, wind rises, rain and thunder begin and loose things start to move. It then takes about a minute to form, a minute and a half for a supertornado, so a summoned one reaches you after about two and a quarter minutes, a supertornado after about three and a half. `config disasters warning` changes the warning time; 0 is none, and then no sirens.
- Tornados last two to three times as long: about six and a half minutes from touchdown to the last wisp, seven and a half for a supertornado. One comes by you once, then travels on across the island. After four to six and a half minutes it dies as soon as nobody has seen it for 8 seconds; as long as someone watches, it goes on until its path leads out over the sea, and dies there. A supertornado is seen from nearly everywhere, so it usually leaves over the sea. `config disasters lifetime` makes them stay longer or shorter.
- Every Disasters entry in the mods menu has an icon.
- The funnel, dust and flying bits no longer show inside buildings. You still see them through windows and doors. `config disasters rooms 0` shows them everywhere again.
- A ledge over a shop front or the very edge of a roof no longer keeps a tornado from lifting you. Go at least two metres in under a roof, or indoors.
- A tornado no longer turns the air round you brown, which looked like a sandstorm. It whips up dust along the ground instead: low streaks that run round it and in toward it, thick at the foot, in the colour of the grass, road, sand or snow under them, and spray over the sea.
- More and larger paper, leaves and cardboard blow past in the wind.
- Loose things thrown by a tornado fall no faster than you do, so they don't go through the ground.
- Air raid sirens sound all over the island during the warning and wind down as the tornado starts to form. Then they stay quiet for 5 minutes, so not every new tornado sets them off (`config disasters sirenpause`; 0 is sirens every time). Switch them off per world, or set how loud they are with `config disasters sirens`.
- A deep rumble under the wind, heard from farther off than anything else (`config disasters rumble`).
- Tornados lift players, loose things and vehicles. Normal ones throw you from 45 m up at most. Supertornados throw people from 100 to 140 m and cars with a driver from 70 to 100 m.
