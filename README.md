# Disasters

Tornados for Wobbly Life: they will pull in cars, props and anyone without a roof, with more disasters to come.
Not released yet: the mod does nothing visible in game so far.

## Build

```
dotnet build Disasters/Disasters.csproj -c Release
```

It builds with [WobblyCWAN.Sdk](https://github.com/Wobbly-CWAN/WobblyCWAN.Sdk) for Steam (`bin/Release/net472/`) and PC Game Pass (`bin/Release/net6.0/`).

## Self-test

Copy `local.env.example` to `local.env`, fill it in, then run `DisastersSelfTest/run.sh`. It needs a ModdingToolkit checkout with its test kit built.

## Thanks

The sirens and the deep wind are made from recordings that their authors gave away as CC0 on Freesound:

- [Tornado Warning Siren](https://freesound.org/people/qvantor/sounds/882920/) by Qvantor
- [Air raid siren (Prague)](https://freesound.org/people/nooly/sounds/382611/) by nooly
- [Alarm, Air Raid Siren, Test, Devonport](https://freesound.org/people/audiojacked/sounds/336640/) by audiojacked
- [BoardwalkSurround](https://freesound.org/people/conradhughes/sounds/165512/) by conradhughes: Typhoon Samba, South Korea, 2012

## License

[LGPL-3.0](LICENSE).
