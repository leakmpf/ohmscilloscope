# ohmscilloscope

App for a self-built two-channel oscilloscope. An ESP32-S3 samples both channels at 400 kSPS and streams them over its own WiFi network. The device chooses its input range from the signal; the app triggers on the signal, draws it and sets the coupling. It is a .NET MAUI app, used mainly on Windows and Android tablets.

## Documentation

- [User Manual](DOCUMENTATION/USER_MANUAL.md): connect the device, measure, troubleshoot
- [Developer Guide](DOCUMENTATION/DEVELOPER_GUIDE.md): code structure, UDP protocol, information flows, class diagrams

## Build

```powershell
dotnet build ohmscilloscope.csproj -f net10.0-windows10.0.19041.0
```

```powershell
dotnet build ohmscilloscope.csproj -f net10.0-android
```

## Firmware

[joe-mer/ohmsilloscope_mC](https://github.com/joe-mer/ohmsilloscope_mC)
