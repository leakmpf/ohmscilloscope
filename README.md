# ohmscilloscope

App for a two-channel oscilloscope that streams its samples over its own WiFi network. The app triggers on the signal, draws and measures it and sets the coupling. It knows the device only through the UDP protocol in the Developer Guide. It is a .NET MAUI app, used mainly on Windows and Android tablets.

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
