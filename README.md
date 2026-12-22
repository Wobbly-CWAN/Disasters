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

## License

[LGPL-3.0](LICENSE).
