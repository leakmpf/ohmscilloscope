# Developer Guide

How the app is built, how data flows through it and how it talks to the device. The diagrams are written in [Mermaid](https://mermaid.js.org). GitHub renders them directly; in an editor you may need a Mermaid extension.

The firmware lives in its own repository: [joe-mer/ohmsilloscope_mC](https://github.com/joe-mer/ohmsilloscope_mC). Everything said about it here refers to its `main` branch at commit `0c97b96` (2026-12-10).

## Contents

1. [System overview](#1-system-overview)
2. [Getting started](#2-getting-started)
3. [Code structure](#3-code-structure)
4. [UDP protocol](#4-udp-protocol)
5. [Information flows](#5-information-flows)
6. [Acquisition engine](#6-acquisition-engine)
7. [Threading](#7-threading)
8. [Class diagrams](#8-class-diagrams)
9. [Extending the app](#9-extending-the-app)
10. [Known limitations](#10-known-limitations)

## 1. System overview

```mermaid
flowchart LR
    subgraph device["Device"]
        probe["Analog board<br/>coupling mux, gain potis"] --> adc["ADS7853 ADC<br/>2 x 14 bit, 400 kSPS"]
        adc -- "I2S / DMA" --> esp["ESP32-S3<br/>WiFi access point"]
        esp -- "GPIO, I2C" --> probe
    end
    subgraph client["Windows PC or Android tablet"]
        app["OhmScilloscope app"]
    end
    esp -- "sample stream, UDP 12345" --> app
    app -- "configuration, UDP 12346" --> esp
    esp -- "acknowledgement" --> app
```

The device samples and streams without interpreting the signal. Trigger, scaling and drawing all happen in the app. Only gain and coupling are set on the device.

## 2. Getting started

Requirements: a .NET SDK with the MAUI workloads that can build `net10.0`.

```powershell
dotnet build ohmscilloscope.csproj -f net10.0-windows10.0.19041.0
```

```powershell
dotnet build ohmscilloscope.csproj -f net10.0-android
```

Always pass `-f`, otherwise all target platforms are built. The Windows build does not compile `#if ANDROID` code or `Platforms/Android`, so build Android as well after changing either.

There is no test project. Errors are written to `results/errors.log` in the app data directory (`FileSystem.AppDataDirectory`).

### Test without the analog board

The firmware can generate its own signals. The switches are in `ohmszi/main/build_flags.h`:

| Flag | Effect |
|---|---|
| `ADC_SIM` | Streams generated samples: a sine on channel 1, a square wave on channel 2. |
| `SIM_DIODE_CURVE` | With `ADC_SIM`: a diode curve instead, for X-Y mode. |
| `NO_HARDWARE_FLAG` | Skips the access to the gain potis, so RECONFIG succeeds without the board. |
| `STATS` | Prints throughput and drop counters to the serial console once per second. |

All four are switched on in the referenced commit. For real measurements, switch off the first three.

## 3. Code structure

The app follows MVVM and uses the source generators of CommunityToolkit.Mvvm.

```mermaid
flowchart TB
    subgraph view["View layer"]
        Views["Views<br/>MainPage, ChannelBadge, OutlinedSlider"]
        Converters["Converters<br/>state to color"]
        Drawing["Drawing<br/>OscilloscopeDrawable, TraceDecimator"]
    end
    subgraph vm["ViewModel layer"]
        ViewModels["ViewModels<br/>OscilloscopeViewModel, ChannelViewModel,<br/>CursorViewModel, MeasureViewModel"]
    end
    subgraph service["Service layer"]
        Services["Services<br/>UDP, acquisition engine,<br/>measurements, math, calibration, dialogs"]
    end
    Models["Models<br/>plain data"]
    Helpers["Helpers<br/>UnitFormat, DisplayWindow, ErrorLogger, AppRes"]

    Views -- "bindings, commands" --> ViewModels
    Views --> Converters
    Views --> Drawing
    Drawing -- "reads" --> Models
    ViewModels --> Services
    ViewModels -- "fills" --> Models
    Services --> Models
    Converters --> Models
    view --> Helpers
    vm --> Helpers
    service --> Helpers
```

| Folder | Content | Rule |
|---|---|---|
| `Models/` | Enums, records and simple data classes | No UI, no logic |
| `Services/` | Network, trigger, measurements, math trace, calibration file, dialogs, file launcher | Knows neither ViewModels nor Views |
| `ViewModels/` | State and commands | Never colors, never a `Page` |
| `Views/` | XAML with minimal code-behind | Only wiring |
| `Converters/` | Turns state into colors | Registered in `App.xaml` |
| `Drawing/` | Renders the display | Reads `ChannelData` and `DisplaySettings`, owns no state |
| `Helpers/` | Formatting, visible window, logging, resources | `AppRes` only for the view layer |
| `Platforms/` | Platform entry points and platform code | Shared code uses `partial` methods or small `#if` blocks |
| `Resources/` | Colors, styles, fonts, icons | All colors are in `Styles/Colors.xaml` |

### Startup

```mermaid
sequenceDiagram
    participant P as Platform entry point
    participant M as MauiProgram
    participant DI as DI container
    participant VM as OscilloscopeViewModel
    participant Page as MainPage
    participant UDP as OscilloscopeUdpService

    P->>M: CreateMauiApp()
    M->>M: OutlinedSlider.RegisterOutline()
    M->>DI: IDialogService, CalibrationStore, IFileLauncher and OscilloscopeViewModel (singleton)
    M->>DI: MainPage (transient)
    Note over P,DI: App creates the window with AppShell, which requests MainPage
    DI->>VM: new OscilloscopeViewModel(dialogService, calibrationStore)
    VM->>VM: CalibrationStore.Load(), SetGainCorrection() per channel and range
    VM->>VM: create AcquisitionEngine
    VM->>UDP: new, SetGainCorrection(), subscribe to events, Start()
    DI->>Page: new MainPage(viewModel)
    Page->>Page: create OscilloscopeDrawable(Data, Display)
```

The connection is opened once and lives as long as the app. The ViewModel creates engine and UDP service itself; they are not in the DI container.

## 4. UDP protocol

This section describes the wire format as implemented on both sides. The relevant files are:

| Topic | App | Firmware (`ohmszi/main/`) |
|---|---|---|
| Sample stream | `FrameAssembler.cs`, `OscilloscopeUdpService.cs` | `udp_outstream.c/.h`, `adc_streaming.c` |
| Configuration | `OscilloscopeUdpService.cs` | `ohmszi_config.c`, `ohmszi_config_types.h` |
| Access point | – | `wifi_ap.c/.h` |

### 4.1 Network

| Property | Value |
|---|---|
| WiFi | Access point of the device, SSID `ohmscilloscope`, WPA2, channel 6, one client |
| Device address | `192.168.4.1` |
| Client address | Assigned by DHCP |
| Byte order | Little-endian, packed structures |

| Port | Direction | Content |
|---|---|---|
| 12345 on the client | Device to app | [Sample frames](#42-sample-frame) |
| 12346 on the device | App to device | [Configuration packet](#43-configuration-packet) |
| Source port of the configuration packet | Device to app | [Acknowledgement](#44-acknowledgement) |

There is no handshake or keep-alive. UDP does not guarantee delivery: lost sample frames are detected but never sent again.

### 4.2 Sample frame

1468 bytes: a 12-byte header and 364 sample pairs. With the UDP and IP headers this makes 1496 bytes, so a frame fits into one 1500-byte MTU and is never fragmented.

```mermaid
packet-beta
title Sample frame, bit offsets
0-31: "magic = 0xADCD0004"
32-63: "frame_id"
64-79: "n_pairs = 364"
80-95: "flags"
96-111: "pair 0: CH1"
112-127: "pair 0: CH2"
128-143: "pair 1: CH1"
144-159: "pair 1: CH2"
160-191: "... up to pair 363"
```

| Offset | Size | Field | Meaning |
|---|---|---|---|
| 0 | 4 | `magic` | `0xADCD0004`. Identifies the format version. |
| 4 | 4 | `frame_id` | Counts up by 1 for every frame sent. Starts at 0 only when the device boots. |
| 8 | 2 | `n_pairs` | Number of sample pairs. The device sends 364, the app accepts 1 to 368. |
| 10 | 2 | `flags` | Bit 0: discontinuity. All other bits are reserved. |
| 12 | 4 × n_pairs | samples | Alternating CH1 and CH2, each a `uint16` |

**Samples** are 14-bit offset-binary ADC codes. The app normalizes them:

| ADC code | Normalized value | Voltage at the ADC |
|---|---|---|
| 0 | −1.0 | −2.5 V |
| 8192 | 0.0 | 0 V |
| 16383 | just under +1.0 | just under +2.5 V |

`normalized = (code − 8192) / 8192`

**Example**, the first frame after boot: `04 00 CD AD` `00 00 00 00` `6C 01` `01 00` …, which is magic, frame 0, 364 pairs and the discontinuity flag.

**Data rate:** at 400 000 pairs per second the device sends about 1099 frames per second, one every 0.91 ms. That is 12.9 Mbit/s of UDP payload.

**The sample rate is not part of the protocol.** The app uses the constant `OscilloscopeUdpService.SampleRateHz`, which must match `SAMPLE_RATE` in the firmware (`adc_com_interface.h`). See [Known limitations](#10-known-limitations).

### 4.3 Configuration packet

9 bytes, sent when the user presses RECONFIG.

```mermaid
packet-beta
title Configuration packet, bit offsets
0-31: "magic = 0xCF000001"
32-47: "range1"
48-63: "range2"
64-71: "mux_flags"
```

| Offset | Size | Field | Meaning |
|---|---|---|---|
| 0 | 4 | `magic` | `0xCF000001` |
| 4 | 2 | `range1` | Input range of channel 1 in volts |
| 6 | 2 | `range2` | Input range of channel 2 in volts |
| 8 | 1 | `mux_flags` | Bits 1:0 coupling of channel 1, bits 3:2 coupling of channel 2 |

Coupling is `0` for DC and `2` for AC. The values 1 and 3 were the former 50 Ω modes; the device rejects them. This leaves four valid values for `mux_flags`:

| `mux_flags` | Channel 1 | Channel 2 |
|---|---|---|
| `0x00` | DC | DC |
| `0x02` | AC | DC |
| `0x08` | DC | AC |
| `0x0A` | AC | AC |

The app offers nine input ranges (`ChannelViewModel.GainRanges`) and sends the range itself:

| Range | 1 V | 2 V | 3 V | 5 V | 8 V | 10 V | 12 V | 16 V | 24 V |
|---|---|---|---|---|---|---|---|---|---|
| Sent | `01 00` | `02 00` | `03 00` | `05 00` | `08 00` | `0A 00` | `0C 00` | `10 00` | `18 00` |

The firmware maps each range to the setting of its analog front end. So the app holds no board-specific gain values, and a new board only needs a new firmware table. Each range has its own gain correction.

**Example**, ranges 1 V and 24 V, channel 1 DC, channel 2 AC: `01 00 00 CF` `01 00` `18 00` `08`.

### 4.4 Acknowledgement

5 bytes, sent to the address and port the configuration packet came from.

```mermaid
packet-beta
title Acknowledgement, bit offsets
0-31: "magic = 0xCF000002"
32-39: "status"
```

| Status | Firmware | App (`ConfigStatus`) | Meaning |
|---|---|---|---|
| 0 | `CFG_OK` | `Ok` | Settings applied |
| 1 | `CFG_ERR_INVALID` | `Invalid` | Range the device does not support, or invalid coupling bits |
| 2 | `CFG_ERR_BUSY` | `Busy` | The ADC task did not pause within 500 ms. Nothing was changed. |
| 3 | `CFG_ERR_POTI` | `PotiFailed` | Writing or reading back a poti failed after three tries |
| 4 | `CFG_ERR_MUX` | `MuxFailed` | Setting the coupling switch failed |
| 5 | `CFG_ERR_NO_HW` | `NoHardware` | Potis or coupling switch were not found at boot |

The app adds three results of its own that never appear on the wire: `NoAck` (100), `SendFailed` (101) and `AlreadyRunning` (102).

Older firmware sends only the 4-byte magic. The app treats this as `Ok`.

### 4.5 Connection and streaming

```mermaid
sequenceDiagram
    participant App
    participant ESP as ESP32-S3

    Note over App: listens on UDP 12345 from startup
    App->>ESP: the PC or tablet joins the WiFi network
    ESP->>App: IP address by DHCP
    Note over ESP: stream target = this address, start ADC
    ESP->>App: frame n, discontinuity = 1
    loop about every 0.91 ms
        ESP->>App: frame n+1, n+2, ...
    end
    Note over App: live as soon as a frame arrived within the last 500 ms
    App--xESP: client leaves the network
    Note over ESP: stop sending, stop the ADC after 5 s
    Note over App: no frame for 500 ms: not live, red border
```

- The device streams as soon as a client has an IP address. The app does not need to ask for it.
- Every configuration packet with the right size and magic also makes its sender the stream target, even if its values are rejected. This covers clients with a static IP address.
- `frame_id` keeps counting across reconnects and RECONFIG.

States of the streaming task on the device:

```mermaid
stateDiagram-v2
    [*] --> Waiting
    Waiting --> Streaming: client got an IP address<br/>or sent a configuration
    Streaming --> Waiting: client left
    Streaming --> Streaming: new configuration, or more than 200 ms behind<br/>drop old samples, set discontinuity
```

If the WiFi transmit buffers are full, the device repeats the same frame with the same `frame_id`.

### 4.6 RECONFIG

```mermaid
sequenceDiagram
    actor User
    participant VM as OscilloscopeViewModel
    participant UDP as OscilloscopeUdpService
    participant Cfg as ESP config task
    participant ADC as ESP ADC task

    User->>VM: RECONFIG
    VM->>UDP: SendConfigAndWaitAckAsync(...)
    UDP->>Cfg: configuration packet (9 bytes) to port 12346
    Note over UDP: waits up to 3 s
    alt wrong size or magic
        Note over Cfg: ignored, no answer
        UDP-->>VM: NoAck after 3 s
    else values invalid or hardware missing
        Cfg->>UDP: ACK with status 1 or 5
        UDP-->>VM: Invalid or NoHardware
    else valid
        Cfg->>ADC: request pause
        alt ADC task paused within 500 ms
            ADC-->>Cfg: at checkpoint
            Note over Cfg: mark old samples as outdated,<br/>write potis, set coupling, settle for 5 ms
            Cfg->>ADC: resume
            Cfg->>UDP: ACK with status 0, 3 or 4
        else timeout
            Cfg->>ADC: cancel request
            Cfg->>UDP: ACK with status 2
        end
        Note over UDP: on Ok: FrameAssembler.Reset()
        UDP-->>VM: ConfigStatus
    end
    VM-->>User: unlock RUN and SINGLE, or show the error
```

- Only one RECONFIG runs at a time. A second one returns `AlreadyRunning` at once.
- Each RECONFIG uses a new source port, so a late answer to an earlier one cannot be mistaken for the current one.
- The app does not retry. After `NoAck` the settings may have been applied, because the answer itself can get lost. Sending the same configuration again is safe.

### 4.7 How the app checks the stream

`FrameAssembler` checks every packet. A direct WiFi connection delivers packets in order, so there is no reorder buffer: a gap counts as lost at once.

```mermaid
flowchart TD
    packet["Packet received"] --> valid{"Magic, n_pairs<br/>and length valid?"}
    valid -- no --> invalid["Invalid + 1, drop"]
    valid -- yes --> first{"First frame since<br/>start or reset?"}
    first -- yes --> discontinuity["Discontinuity"]
    first -- no --> delta{"delta = frame_id − last id"}
    delta -- "1" --> accept["Contiguous, unless<br/>the device set the flag"]
    delta -- "greater than 1" --> lost["Lost + (delta − 1)"] --> discontinuity
    delta -- "0 to −999" --> late["Late + 1, drop"]
    delta -- "−1000 or less" --> restart["Device was restarted"] --> discontinuity
    accept --> out["FrameReady(RawFrame)"]
    discontinuity --> out
```

A discontinuity makes the engine discard the running capture, so a picture never contains a gap.

Frames that the device skips on purpose leave no gap in `frame_id`, because only sent frames are counted. The discontinuity flag is the only sign of them.

## 5. Information flows

### 5.1 From the signal to the screen

```mermaid
flowchart TD
    subgraph esp["ESP32-S3"]
        dma["I2S DMA<br/>blocks of 512 samples"] -- "adc_buffer_copy_task" --> ring["Ring buffer in PSRAM<br/>2 M samples"]
        ring -- "udp_server_task" --> frame["Sample frame"]
    end
    subgraph receive["Receive task"]
        socket["UdpReceiver<br/>socket buffer 4 MB"]
    end
    subgraph process["Process task"]
        assembler["FrameAssembler<br/>validate, check order"]
        service["OscilloscopeUdpService<br/>normalize to ±1.0,<br/>apply gain correction"]
        engine["AcquisitionEngine<br/>trigger and capture"]
        assembler -- "RawFrame" --> service
        service -- "ReceivedFrame" --> engine
    end
    subgraph main["Main thread"]
        vm["OscilloscopeViewModel"]
        models["ChannelData<br/>DisplaySettings"]
        drawable["OscilloscopeDrawable"]
        vm -- "fills" --> models
        vm -- "DisplayInvalidated" --> page["MainPage"]
        page -- "Invalidate, Draw" --> drawable
        drawable -- "reads" --> models
    end
    frame -- "UDP 12345" --> socket
    socket -- "byte[], queue of 4096 packets" --> assembler
    engine -- "AcquisitionResult, only the newest" --> vm
```

| Type | Content | Lifetime |
|---|---|---|
| `byte[]` | One datagram | New for every packet |
| `RawFrame` | ADC codes of both channels | New for every packet |
| `ReceivedFrame` | Normalized samples, gain correction applied | **Reused.** Valid only during the event call |
| `AcquisitionResult` | One finished capture | New for every capture, owns its arrays |
| `ChannelData` | The samples on the display | Lives as long as the ViewModel |

### 5.2 From a control to the screen

Example: the user moves the trigger level.

```mermaid
sequenceDiagram
    actor User
    participant Slider
    participant VM as OscilloscopeViewModel
    participant DS as DisplaySettings
    participant Eng as AcquisitionEngine
    participant Page as MainPage
    participant D as OscilloscopeDrawable

    User->>Slider: drag
    Slider->>VM: TriggerLevel (two-way binding)
    VM->>VM: OnTriggerLevelChanged
    VM->>DS: TriggerLevel
    VM->>Eng: Configure(AcquisitionSettings)
    Note over Eng: applies at the start of the next cycle
    VM->>Page: DisplayInvalidated
    Page->>D: Invalidate, then Draw
    D->>DS: read
    Note over D: the trigger line moves at once,<br/>the waveform follows with the next capture
```

Where each setting goes:

| Setting | Display | Engine | Device |
|---|:---:|:---:|:---:|
| Display mode, X and Y channel | ✓ | | |
| Visibility, position, Volt/Div | ✓ | | |
| H-Pos | ✓ | | |
| Time/Div, trigger channel, trigger level | ✓ | ✓ | |
| Edge, holdoff | | ✓ | |
| Gain, coupling | | | ✓ with RECONFIG |
| Gain correction | | | |
| Cursor positions | ✓ | | |
| Math operation, sources, scale, position | ✓ | | |
| Cursor and measure source | | | |

The cursor and measure sources only change readouts in the control panel. The gain correction goes to `OscilloscopeUdpService` and acts on the samples before the engine sees them, see [Gain calibration](#gain-calibration).

### 5.3 Acquisition mode and border color

```mermaid
stateDiagram-v2
    direction LR
    [*] --> Stop
    Stop --> Run: button, after<br/>a successful RECONFIG
    Run --> Single: button
    Single --> Stop: button, or first<br/>triggered capture
```

`AcquisitionDisplayState` is what the display shows. `DisplayBorderColorConverter` turns it into the border color.

```mermaid
stateDiagram-v2
    [*] --> NoData
    NoData --> Stopped: data arrives, mode Stop
    NoData --> Searching: data arrives, mode Run or Single
    Stopped --> Searching: Run
    Searching --> TriggerFound: capture with trigger
    Searching --> NoTriggerFound: capture without trigger
    TriggerFound --> NoTriggerFound: capture without trigger
    NoTriggerFound --> TriggerFound: capture with trigger
    TriggerFound --> Stopped: Stop
    NoTriggerFound --> Stopped: Stop
    Searching --> Stopped: Stop
    TriggerFound --> Searching: Run switched to Single
    NoTriggerFound --> Searching: Run switched to Single
    note right of NoData
        Entered from every state when
        no frame arrives for 500 ms
    end note
```

## 6. Acquisition engine

`AcquisitionEngine` works like the deep memory of a digital oscilloscope. It fills three buffers of the same size: 100 divisions, at least 128 samples and at most 5 seconds.

```mermaid
stateDiagram-v2
    [*] --> PreFilling
    PreFilling --> Searching: pre buffer full
    Searching --> PostCapture: trigger edge found
    Searching --> Searching: search buffer full, no edge<br/>NoTriggerFound, search buffer becomes pre buffer
    PostCapture --> PreFilling: post buffer full<br/>TriggerFound
    note right of PreFilling
        Entered from every state after a discontinuity,
        a reset request or a new buffer size
    end note
```

Layout of a triggered result in `AcquisitionResult.DisplaySamples`:

```mermaid
flowchart LR
    pre["Pre buffer<br/>100 div"] --- search["Search buffer<br/>up to the trigger sample<br/>0 to 100 div"] --- trigger(["TriggerPointIndex"]) --- post["Post buffer<br/>100 div"]
```

- **Edge detection** is a strategy: `RisingEdgeDetector` looks for `previous <= level && current > level`, `FallingEdgeDetector` for the opposite.
- **Sub-sample offset:** the signal crosses the level between two samples. The engine interpolates the exact position (`TriggerSubSampleOffset`), and the drawable shifts the waveform by it. Without this, the picture would jitter by up to one sample.
- **Holdoff** runs on the whole stream, also while a capture fills its buffers. Each edge after the holdoff starts the next holdoff. This keeps captures at the same point of a repeating signal.
- **`NoTriggerFound`** is reported only if the trigger was armed for the whole search buffer.
- **`ShouldBuildResult`** lets the ViewModel skip results it could not show anyway. The limit is about 60 results per second. SINGLE never skips.

### Drawing

`OscilloscopeDrawable` converts a sample into a vertical position:

`y = center − sample × 2.5 V / VoltDiv × height / 10 − offset × height / 10`

Every path point is a native call on Android. With more than two samples per pixel column, `TraceDecimator` therefore keeps only the minimum and maximum of each column, so that short peaks stay visible. The X-Y trace is limited to 8000 points.

### Soft keys, measure, cursor and math menus

The soft keys under the display set `OscilloscopeViewModel.ActivePanel` (`ControlPanel`). The control panel shows exactly one menu: `Main`, `Measure`, `Cursor`, `Math`, `Calibration`, `AskAi` or `Connection`. Pressing the key of the open menu returns to `Main`. The `Connection` menu shows the receive counters that `OscilloscopeUdpService.StatsUpdated` publishes once per second.

The `AskAi` menu ("✦ Ask AI") lets the user ask the scope assistant anything. `AskAiViewModel` keeps the conversation and answers with `AskAI.mp4` from `Resources/Raw`, opened through `IFileLauncher` in the system player. The answer ships with the app, so it works on the scope's WiFi without internet.

- **`DisplayWindow.Visible()`** computes which samples the Y-T display shows. The drawable and the measurements both use it, so a measurement always covers exactly the visible trace.
- **`MeasureViewModel`** calls `WaveformMeasurement.Measure()` on the visible samples of its source channel. Voltages are at the ADC (`sample × ChannelData.ReferenceVolts`), like Volt/Div. Frequency, period and widths use the crossings of the middle level with a hysteresis of 10 % of the peak-to-peak value. Rise and fall time run from 10 % to 90 % of the range. Time values need at least 16 LSB peak-to-peak; frequency needs two rising edges on screen.
- **`CursorViewModel`** keeps the cursor positions in screen divisions. X readouts are times relative to H-Pos, Y readouts are `(position − channel offset) × Volt/Div` of the source channel, chosen with one button per channel (`Choices`, `SelectChannelCommand`). Each cursor has its own switch (`IsX1Visible` … `IsY2Visible`, all off at start) and stays on screen when the menu closes, so the drawable reads one `ShowCursor…` flag per cursor. A hidden cursor has no readout; a difference needs both cursors of its pair.
- **`MathViewModel`** computes the math trace with `WaveformMath.Compute()` into `ChannelData.MathSamples`. Unlike the channels these samples are in volts (V² for a product), so the drawable scales them only by the math scale (`DisplaySettings.MathUnitsPerDiv`). The trace is computed again for each new capture (`OscilloscopeViewModel.LoadAcquisitionResult`) and when operation, source or the on/off switch change. Scale and position only redraw. The buffer is reused while its length stays the same, and nothing is computed while math is off. Any channel can be a source, also a hidden one. Like the cursors, the trace stays on screen after the menu closes.
- Measure and cursor menus work in Y-T mode only. Both sources can only be visible channels (`ChannelSourceViewModel`).
- `OscilloscopeViewModel.Invalidate()` refreshes both readouts together with each redraw. The measurement runs only while its menu is open, because it runs on the main thread.

### Gain calibration

Component tolerances make each board read its inputs a little too high or too low, and the error differs between the input ranges. The **Gain Cal** soft key opens the `Calibration` menu with one factor per channel and input range (`ChannelViewModel.GainCorrections`, ×0.500 to ×2.000 in steps of 0.001). The menu edits `GainCorrection`, the factor of the selected range (`GainIndex`), and changes the range with the same commands as the main menu.

- **Which factor acts.** The samples use `AppliedGainCorrection`, the factor of `ConfiguredGainIndex`: the range the device runs with. `ReconfigAsync()` sets it after an `Ok`, to the range that was sent. Before the first RECONFIG the factor is 1.0, because the device's range is unknown. `IsGainReconfigPending` shows a note while the selected range differs.
- **Where it acts.** `OscilloscopeUdpService.Normalise()` multiplies every sample by the applied factor of its channel. Trigger, display, cursors and measurements therefore all see the corrected values, and the trigger level stays consistent with the trace. The factor is never sent to the device.
- **Threading.** `SetGainCorrection()` writes the factor with `Volatile.Write`. The process task reads it once per frame. A new factor applies from the next frame on; a stopped trace is not rescaled.
- **Storage.** `CalibrationStore` writes `GainCalibration` as indented JSON to `calibration.json` in `FileSystem.AppDataDirectory`:

  ```json
  {
    "Channels": [
      {
        "Steps": [
          { "RangeVolts": 1, "Factor": 1.025 },
          { "RangeVolts": 2, "Factor": 0.998 },
          ...
          { "RangeVolts": 24, "Factor": 1 }
        ]
      },
      { "Steps": [ ... ] }
    ]
  }
  ```

  Channels are in order. Steps are matched by `RangeVolts`, not by their index, so the file does not depend on the order of the steps. Steps missing from the file keep ×1.000. A file in the first format (`ChannelGainFactors`, one factor per channel) is read as empty.

  The ViewModel reads the file once in its constructor, before it subscribes to the channels, so loading does not write it again. Each change saves the whole file. `SaveAsync()` writes a temporary file and then replaces the old one, and when several saves wait, only the newest state is written. A missing or broken file means ×1.000 for all channels; a broken file is logged. Loaded values are clamped with `ChannelViewModel.ClampGainCorrection()`. Serialization uses the source-generated `CalibrationJsonContext`, so trimming on Android cannot remove what it needs.

## 7. Threading

| Thread | Runs | Rules |
|---|---|---|
| Receive task | `UdpReceiver.ReceiveLoop` | Only receives and queues. Never waits for processing. |
| Process task | `ProcessPacket`, `FrameReceived`, `FeedSamples`, `ResultReady` | No UI access. An escaping exception would end the stream. |
| Monitor task | `MonitorDataLiveStatus` | Checks for live data every 100 ms, publishes statistics every second (`StatsUpdated`, shown in the connection menu) |
| Main thread | ViewModels, views, drawing | Never runs the engine |

```mermaid
sequenceDiagram
    participant P as Process task
    participant Slot as _latestResult
    participant M as Main thread

    P->>Slot: store result 1
    P->>M: queue ShowLatestResult
    Note over M: busy
    P->>Slot: SINGLE only: newer result replaces the old one
    Note over P: no second call is queued
    M->>Slot: take the newest result
    M->>M: update models, redraw
```

- The ViewModel talks to the engine only through `Configure()` and `RequestReset()`. Both leave a request that the process task picks up.
- `_feedMode` is the copy of the acquisition mode for the process task. In SINGLE the process task sets it to Stop itself, so no later capture can replace the triggered one.
- If processing falls behind, the queue drops its oldest packets. `QueueDrops` counts them.

## 8. Class diagrams

`+` is public, `-` private and `$` static (underlined). Properties and commands generated by CommunityToolkit.Mvvm are shown like written ones. Private members are shown only where they help to understand the class.

### 8.1 Overview

```mermaid
classDiagram
    direction TB
    MainPage --> OscilloscopeViewModel : BindingContext
    MainPage --> OscilloscopeDrawable : creates
    MainPage *-- ChannelBadge
    MainPage *-- OutlinedSlider
    OscilloscopeViewModel *-- "2" ChannelViewModel
    OscilloscopeViewModel *-- CursorViewModel
    OscilloscopeViewModel *-- MeasureViewModel
    OscilloscopeViewModel *-- MathViewModel
    OscilloscopeViewModel *-- AskAiViewModel
    OscilloscopeViewModel *-- ChannelData
    OscilloscopeViewModel *-- DisplaySettings
    OscilloscopeViewModel --> IDialogService
    OscilloscopeViewModel --> CalibrationStore
    AskAiViewModel --> IFileLauncher
    OscilloscopeViewModel --> OscilloscopeUdpService : creates
    OscilloscopeViewModel --> AcquisitionEngine : creates
    OscilloscopeDrawable --> ChannelData : reads
    OscilloscopeDrawable --> DisplaySettings : reads
    OscilloscopeUdpService *-- UdpReceiver
    OscilloscopeUdpService *-- FrameAssembler
    AcquisitionEngine --> ITriggerDetector
    AcquisitionEngine ..> AcquisitionResult : raises
    MeasureViewModel ..> WaveformMeasurement : uses
    MathViewModel ..> WaveformMath : uses
```

### 8.2 App and views

```mermaid
classDiagram
    class MauiProgram {
        <<static>>
        +CreateMauiApp()$ MauiApp
    }
    class App {
        #CreateWindow(IActivationState) Window
    }
    class AppShell
    class MainPage {
        -OscilloscopeViewModel _viewModel
        +MainPage(OscilloscopeViewModel viewModel)
        #OnAppearing()
        #OnDisappearing()
        -OnDisplayInvalidated()
    }
    class ChannelBadge {
        +BindableProperty ChannelProperty$
        +BindableProperty CommandProperty$
        +ChannelViewModel Channel
        +ICommand Command
    }
    class OutlinedSlider {
        <<partial>>
        +BindableProperty OutlineColorProperty$
        +BindableProperty IsOnProperty$
        +Color OutlineColor
        +bool IsOn
        +RegisterOutline()$
        -ApplyOutline(ISliderHandler, OutlinedSlider)$
    }
    class FocusOnVisibleBehavior {
        #OnAttachedTo(Entry)
        #OnDetachingFrom(Entry)
    }
    Application <|-- App
    Shell <|-- AppShell
    ContentPage <|-- MainPage
    ContentView <|-- ChannelBadge
    Slider <|-- OutlinedSlider
    Behavior~Entry~ <|-- FocusOnVisibleBehavior
    MauiProgram ..> App : starts
    MauiProgram ..> OutlinedSlider : RegisterOutline
    App ..> AppShell : creates
    AppShell ..> MainPage : route
    MainPage *-- ChannelBadge
    MainPage *-- OutlinedSlider
    MainPage *-- FocusOnVisibleBehavior
```

`ApplyOutline` is implemented only for Windows, in `Platforms/Windows/OutlinedSlider.Windows.cs`. It strokes two parts of the WinUI slider template. These parts exist only once the slider is laid out, so for a slider in a menu that is hidden at start it waits for the first `SizeChanged`.

Every slider that can be switched off is an `OutlinedSlider`: the channel position (hidden channel), the cursors (hidden cursor) and the math position (math off). Switched off, it is grey with a thin outline in its own color and stays usable. `SliderColors` defines these colors once. The channel sliders get them through `BoolToChannelColorConverter`, the cursor and math sliders through their styles `OscCursorSlider` and `OscMathSlider`. These styles bind the colors to the slider's own `IsOn` (`RelativeSource Self`), so a slider in XAML only sets `IsOn`. `IsEnabled` is not used, because the WinUI disabled state paints over the colors.

- The two `BoolToSliderColorConverter` instances are declared in `App.xaml` in a merged dictionary between `Colors.xaml` and `Styles.xaml`, because the styles look them up while they load.
- The project sets `MauiEnableXamlCBindingWithSourceCompilation`, so these bindings with `Source` are compiled like all others.

### 8.3 ViewModels

```mermaid
classDiagram
    class OscilloscopeViewModel {
        +int ChannelCount$
        +float[] TimeDivSteps$
        +float[] HoldoffSteps$
        +ChannelData Data
        +DisplaySettings Display
        +ObservableCollection~ChannelViewModel~ Channels
        +AcquisitionMode AcquisitionMode
        +AcquisitionDisplayState AcquisitionDisplayState
        +bool IsReconfigDone
        +bool IsDataLive
        +ControlPanel ActivePanel
        +string CalibrationFilePath
        +CursorViewModel Cursors
        +MeasureViewModel Measurements
        +MathViewModel MathTrace
        +AskAiViewModel AskAi
        +MeasurementReadout[] ConnectionReadouts
        +DisplayMode DisplayMode
        +int XChannelIndex
        +int YChannelIndex
        +float TimeDivSeconds
        +float TimeDivSliderLogValue
        +int TriggerChannel
        +float TriggerLevel
        +TriggerEdgeMode TriggerEdgeMode
        +float TriggerHorizPosition
        +float HoldoffSeconds
        +event DisplayInvalidated
        +CycleAcquisitionModeCommand
        +ReconfigCommand
        +TogglePanelCommand
        +SetDisplayModeCommand
        +CycleXChannelCommand
        +CycleYChannelCommand
        +IncreaseTimeDivCommand
        +DecreaseTimeDivCommand
        +ShowTimeDivEntryCommand
        +CommitTimeDivEntryCommand
        +CycleTriggerChannelCommand
        +SetTriggerEdgeCommand
        +IncreaseHoldoffCommand
        +DecreaseHoldoffCommand
        +ShowHoldoffEntryCommand
        +CommitHoldoffEntryCommand
        -ConnectToOscilloscope()
        -SaveCalibrationAsync() Task
        -PushEngineSettings()
        -CanShowResult() bool
        -OnResultReady(AcquisitionResult)
        -ShowStats(UdpStreamStats stats)
        -ShowLatestResult()
    }
    class ChannelViewModel {
        +int Index
        +string DisplayNumber
        +bool IsVisible
        +float PositionOffset
        +float OffsetSliderValue
        +CouplingMode Coupling
        +int GainIndex
        +int ConfiguredGainIndex
        +ushort GainRangeVolts
        +IReadOnlyList~ushort~ GainRanges$
        +float VoltDivVolts
        +float VoltDivSliderLogValue
        +float GainCorrection
        +IReadOnlyList~float~ GainCorrections
        +float AppliedGainCorrection
        +ToggleVisibilityCommand
        +OffsetDragCompletedCommand
        +SetCouplingCommand
        +IncreaseGainCommand
        +DecreaseGainCommand
        +IncreaseVoltDivCommand
        +DecreaseVoltDivCommand
        +ShowVoltDivEntryCommand
        +CommitVoltDivEntryCommand
        +IncreaseGainCorrectionCommand
        +DecreaseGainCorrectionCommand
        +ShowGainCorrectionEntryCommand
        +CommitGainCorrectionEntryCommand
        +ResetGainCorrectionCommand
        +SetGainCorrection(int gainIndex, float factor)
        +GainIndexOf(float rangeVolts)$ int
        +ClampGainCorrection(float factor)$ float
        +NextVisibleIndex(IReadOnlyList~ChannelViewModel~ channels, int start)$ int?
        -QuantizeVoltDiv(float volts, bool roundUp)$ float
    }
    class ChannelSourceViewModel {
        <<abstract>>
        +int ChannelIndex
        +ChannelViewModel SelectedChannel
        +IReadOnlyList~ChannelChoice~ Choices
        +CycleChannelCommand
        +SelectChannelCommand
        +EnsureVisibleChannel()
        #OnSourceChanged()*
    }
    class CursorViewModel {
        +double XMinimumDiv$
        +double XMaximumDiv$
        +double YMinimumDiv$
        +double YMaximumDiv$
        +bool IsX1Visible
        +bool IsX2Visible
        +bool IsY1Visible
        +bool IsY2Visible
        +float X1Div
        +float X2Div
        +float Y1Div
        +float Y2Div
        +ToggleX1Command
        +ToggleX2Command
        +ToggleY1Command
        +ToggleY2Command
        +Refresh()
    }
    class MeasureViewModel {
        +bool IsActive
        +MeasurementReadout[] VoltageReadouts
        +MeasurementReadout[] TimeReadouts
        +Refresh()
    }
    class MathViewModel {
        +double OffsetMinimumDiv$
        +double OffsetMaximumDiv$
        +bool IsEnabled
        +MathOperation Operation
        +int SourceAIndex
        +int SourceBIndex
        +ChannelViewModel SourceA
        +ChannelViewModel SourceB
        +int ScaleIndex
        +float OffsetDiv
        +ToggleEnabledCommand
        +SetOperationCommand
        +CycleSourceACommand
        +CycleSourceBCommand
        +IncreaseScaleCommand
        +DecreaseScaleCommand
        +ResetOffsetCommand
        +Recompute()
    }
    class AskAiViewModel {
        +string AnswerFileName$
        +ObservableCollection~AskAiMessage~ Messages
        +string EntryText
        +SendCommand
    }
    class MeasurementReadout {
        +string Name
        +string ValueText
    }
    class ChannelChoice {
        +ChannelViewModel Channel
        +bool IsSelected
    }
    ObservableObject <|-- OscilloscopeViewModel
    ObservableObject <|-- ChannelViewModel
    ObservableObject <|-- ChannelSourceViewModel
    ObservableObject <|-- MeasurementReadout
    ObservableObject <|-- ChannelChoice
    ChannelSourceViewModel *-- "2" ChannelChoice : Choices
    ObservableObject <|-- MathViewModel
    ObservableObject <|-- AskAiViewModel
    ChannelSourceViewModel <|-- CursorViewModel
    ChannelSourceViewModel <|-- MeasureViewModel
    OscilloscopeViewModel *-- "2" ChannelViewModel : Channels
    OscilloscopeViewModel *-- CursorViewModel : Cursors
    OscilloscopeViewModel *-- MeasureViewModel : Measurements
    OscilloscopeViewModel *-- MathViewModel : MathTrace
    OscilloscopeViewModel *-- AskAiViewModel : AskAi
    AskAiViewModel *-- AskAiMessage : Messages
    AskAiViewModel --> IFileLauncher
    MeasureViewModel *-- "12" MeasurementReadout
    OscilloscopeViewModel *-- "6" MeasurementReadout : ConnectionReadouts
    OscilloscopeViewModel --> IDialogService
    OscilloscopeViewModel --> CalibrationStore
    OscilloscopeViewModel --> OscilloscopeUdpService
    OscilloscopeViewModel --> AcquisitionEngine
```

Not shown: properties that only derive a text or flag for the view, such as `TimeDivText`, `IsYTMode`, `IsCursorPanelActive` or `CanIncreaseHoldoff`, the readout texts of `CursorViewModel`, `Expression` and `ScaleText` of `MathViewModel` and the state of the tap-to-edit fields.

### 8.4 Services: receiving and configuration

```mermaid
classDiagram
    class OscilloscopeUdpService {
        +int SampleRateHz$
        +int DataPort$
        +uint AckMagic$
        +bool IsDataLive
        +event FrameReceived(ReceivedFrame)
        +event ConnectionError(string)
        +event DataLiveStatusChanged(bool)
        +event StatsUpdated(UdpStreamStats)
        +Start()
        +Stop()
        +SetGainCorrection(int channelIndex, float factor)
        +SendConfigAndWaitAckAsync(ushort ch1RangeVolts, ushort ch2RangeVolts, CouplingMode ch1, CouplingMode ch2) Task~ConfigStatus~
        +Dispose()
        -HandleFrameReady(RawFrame)
        -MonitorDataLiveStatus(CancellationToken) Task
    }
    class UdpReceiver {
        +long QueueDrops
        +long SocketErrors
        +event PacketReceived(byte[])
        +UdpReceiver(int port)
        +Start()
        +Stop()
        +Dispose()
        -ReceiveLoop(CancellationToken) Task
        -ProcessLoop(CancellationToken) Task
    }
    class FrameAssembler {
        +long Lost
        +long Late
        +long Invalid
        +event FrameReady(RawFrame)
        +ProcessPacket(byte[] data)
        +Reset()
    }
    class UdpStreamStats {
        <<record struct>>
        +int PacketsPerSecond
        +long Lost
        +long QueueDrops
        +long Late
        +long Invalid
        +long SocketErrors
    }
    class WifiStreamLock {
        <<static, Android>>
        +Acquire()$
        +Release()$
    }
    IDisposable <|.. OscilloscopeUdpService
    IDisposable <|.. UdpReceiver
    OscilloscopeUdpService *-- UdpReceiver
    OscilloscopeUdpService *-- FrameAssembler
    UdpReceiver ..> FrameAssembler : PacketReceived
    OscilloscopeUdpService ..> UdpStreamStats : publishes
    OscilloscopeUdpService ..> WifiStreamLock : while live
    FrameAssembler ..> RawFrame : creates
    OscilloscopeUdpService ..> ReceivedFrame : reuses one
    OscilloscopeUdpService ..> ConfigStatus : returns
```

### 8.5 Services: acquisition and dialogs

```mermaid
classDiagram
    class AcquisitionEngine {
        -AcquisitionPhase _phase
        -float[][] _preBuffer
        -float[][] _searchBuffer
        -float[][] _postBuffer
        +event ResultReady(AcquisitionResult)
        +Func~bool~ ShouldBuildResult
        +AcquisitionEngine(int channelCount, int sampleRateHz, AcquisitionSettings settings)
        +Configure(AcquisitionSettings settings)
        +RequestReset()
        +FeedSamples(ReceivedFrame frame)
        -FeedPreFilling(...) int
        -FeedSearching(...) int
        -FeedPostCapture(...) int
        -TrackTriggerEvents(...)
    }
    class WaveformMeasurement {
        <<static>>
        +Measure(ReadOnlySpan~float~ samples, int sampleRateHz)$ MeasurementResult?
    }
    class WaveformMath {
        <<static>>
        +Compute(MathOperation operation, ReadOnlySpan~float~ sourceA, ReadOnlySpan~float~ sourceB, Span~float~ result)$
    }
    class AcquisitionPhase {
        <<enumeration>>
        PreFilling
        Searching
        PostCapture
    }
    class AcquisitionSettings {
        <<record>>
        +float TimeDivSeconds
        +int TriggerChannelIndex
        +float TriggerLevel
        +ITriggerDetector Detector
        +float HoldoffSeconds
    }
    class ITriggerDetector {
        <<interface>>
        +FindEdge(ReadOnlySpan~float~ samples, float previous, float triggerLevel) int
    }
    class RisingEdgeDetector
    class FallingEdgeDetector
    class CalibrationStore {
        +string FilePath
        +Load() GainCalibration?
        +SaveAsync(GainCalibration calibration) Task~bool~
    }
    class IDialogService {
        <<interface>>
        +ShowAlertAsync(string title, string message, string cancel) Task
    }
    class DialogService
    class IFileLauncher {
        <<interface>>
        +OpenPackageFileAsync(string fileName) Task~bool~
    }
    class FileLauncher
    ITriggerDetector <|.. RisingEdgeDetector
    ITriggerDetector <|.. FallingEdgeDetector
    IDialogService <|.. DialogService
    IFileLauncher <|.. FileLauncher
    AcquisitionEngine *-- AcquisitionPhase
    AcquisitionEngine ..> AcquisitionSettings : applies
    AcquisitionSettings --> ITriggerDetector
    AcquisitionEngine --> ITriggerDetector : uses
    AcquisitionEngine ..> ReceivedFrame : consumes
    AcquisitionEngine ..> AcquisitionResult : creates
    WaveformMeasurement ..> MeasurementResult : creates
    WaveformMath --> MathOperation
    CalibrationStore ..> GainCalibration : reads, writes
```

### 8.6 Models

```mermaid
classDiagram
    class RawFrame {
        +bool Discontinuity
        +short[] Channel0
        +short[] Channel1
    }
    class ReceivedFrame {
        +int Rate
        +float[][] Samples
        +int Count
        +bool Discontinuity
    }
    class AcquisitionResult {
        <<record>>
        +AcquisitionDisplayState State
        +float[][] DisplaySamples
        +bool DisplayFromEnd
        +int TriggerPointIndex
        +float TriggerSubSampleOffset
    }
    class ChannelData {
        +float ReferenceVolts$
        +int ChannelCount
        +int RateHz
        +float[] MathSamples
        +this[int channel] float[]
    }
    class DisplaySettings {
        +int GridDivisions$
        +DisplayMode Mode
        +int XChannel
        +int YChannel
        +float TimeDivSeconds
        +bool DisplayFromEnd
        +int TriggerChannel
        +float TriggerLevel
        +float TriggerHorizPosition
        +int TriggerPointIndex
        +float TriggerSubSampleOffset
        +bool[] ChannelVisible
        +float[] ChannelOffset
        +float[] ChannelVoltScale
        +bool ShowCursorX1
        +bool ShowCursorX2
        +bool ShowCursorY1
        +bool ShowCursorY2
        +float CursorX1Div
        +float CursorX2Div
        +float CursorY1Div
        +float CursorY2Div
        +bool ShowMath
        +float MathUnitsPerDiv
        +float MathOffsetDiv
    }
    class MeasurementResult {
        <<record>>
        +double MaximumVolts
        +double MinimumVolts
        +double PeakToPeakVolts
        +double MeanVolts
        +double RmsVolts
        +double? FrequencyHz
        +double? PeriodSeconds
        +double? RiseTimeSeconds
        +double? FallTimeSeconds
        +double? PositiveWidthSeconds
        +double? NegativeWidthSeconds
        +double? DutyCyclePercent
    }
    class GainCalibration {
        +List~ChannelGainCalibration~ Channels
    }
    class ChannelGainCalibration {
        +List~GainStepCalibration~ Steps
    }
    class GainStepCalibration {
        +float RangeVolts
        +float Factor
    }
    class ControlPanel {
        <<enumeration>>
        Main
        Measure
        Cursor
        Math
        Calibration
        AskAi
        Connection
    }
    class AskAiMessage {
        <<record>>
        +string Text
        +bool IsFromUser
    }
    class MathOperation {
        <<enumeration>>
        Add
        Subtract
        Multiply
    }
    class AcquisitionDisplayState {
        <<enumeration>>
        NoData
        Stopped
        Searching
        NoTriggerFound
        TriggerFound
    }
    class AcquisitionMode {
        <<enumeration>>
        Stop
        Run
        Single
    }
    class DisplayMode {
        <<enumeration>>
        YT
        XY
    }
    class TriggerEdgeMode {
        <<enumeration>>
        Rising
        Falling
    }
    class CouplingMode {
        <<enumeration>>
        DC = 0
        AC = 2
    }
    class ConfigStatus {
        <<enumeration>>
        Ok = 0
        Invalid = 1
        Busy = 2
        PotiFailed = 3
        MuxFailed = 4
        NoHardware = 5
        NoAck = 100
        SendFailed = 101
        AlreadyRunning = 102
    }
    RawFrame ..> ReceivedFrame : normalized into
    ReceivedFrame ..> AcquisitionResult : captured into
    AcquisitionResult ..> ChannelData : samples
    AcquisitionResult ..> DisplaySettings : trigger position
    AcquisitionResult --> AcquisitionDisplayState
    DisplaySettings --> DisplayMode
    GainCalibration *-- ChannelGainCalibration
    ChannelGainCalibration *-- GainStepCalibration
```

### 8.7 Drawing, converters and helpers

```mermaid
classDiagram
    direction LR
    class OscilloscopeDrawable {
        +OscilloscopeDrawable(ChannelData data, DisplaySettings display)
        +Draw(ICanvas canvas, RectF dirtyRect)
        -DrawGrid(...)
        -DrawTrace(...)
        -DrawTriggerLine(...)
        -DrawTriggerPositionMarker(...)
        -DrawCursors(...)
        -DrawZeroMarkers(...)
        -DrawZeroMarker(...)$
        -DrawXYGrid(...)
        -DrawXYTrace(...)
    }
    class DisplayWindow {
        <<static>>
        +Visible(int sampleCount, int sampleRateHz, DisplaySettings display)$ (int, int)
    }
    class TraceDecimator {
        <<static>>
        +SelectMinMax(ReadOnlySpan~float~ samples, int columns, Span~int~ indices)$ int
    }
    class AppRes {
        <<static>>
        +Color(string key)$ Color
        +ChannelColor(int channelIndex)$ Color
    }
    class ConverterColor {
        <<static>>
        +ForTarget(Color color, Type targetType)$ object
    }
    class BoolToColorConverter {
        +Color TrueColor
        +Color FalseColor
    }
    class InvertedBoolConverter
    class AcquisitionModeColorConverter
    class BoolToChannelColorConverter
    class BoolToSliderColorConverter {
        +Color Color
    }
    class SliderColors {
        <<static>>
        +float OffOutlineAlpha$
        +For(string part, bool isOn, Color color)$ Color?
    }
    class DisplayBorderColorConverter
    class UnitFormat {
        <<static>>
        +FormatTimeDiv(float seconds)$ string
        +FormatHoldoff(float seconds)$ string
        +FormatVoltDiv(float volts)$ string
        +FormatSquareVoltDiv(float squareVolts)$ string
        +FormatSi(double value, string unit)$ string
        +FormatPercent(double percent)$ string
        +FormatRangeVolts(float volts)$ string
        +FormatFactor(float factor)$ string
        +ParseFactor(string text)$ float?
        +ParseSeconds(string text)$ float?
        +ParseVolts(string text)$ float?
    }
    class ErrorLogger {
        <<static>>
        +LogErrorAsync(string message, Exception exception)$ Task
    }
    IDrawable <|.. OscilloscopeDrawable
    OscilloscopeDrawable ..> TraceDecimator
    OscilloscopeDrawable ..> DisplayWindow
    OscilloscopeDrawable ..> AppRes
    IValueConverter <|.. BoolToColorConverter
    IValueConverter <|.. InvertedBoolConverter
    IValueConverter <|.. AcquisitionModeColorConverter
    IValueConverter <|.. BoolToSliderColorConverter
    IMultiValueConverter <|.. BoolToChannelColorConverter
    IMultiValueConverter <|.. DisplayBorderColorConverter
    AcquisitionModeColorConverter ..> AppRes
    BoolToChannelColorConverter ..> AppRes
    BoolToChannelColorConverter ..> ConverterColor
    BoolToChannelColorConverter ..> SliderColors
    BoolToSliderColorConverter ..> SliderColors
    BoolToSliderColorConverter ..> ConverterColor
    SliderColors ..> AppRes
    DisplayBorderColorConverter ..> AppRes
    DisplayBorderColorConverter ..> ConverterColor
```

`UnitFormat` is used by the ViewModels, `DisplayWindow` by the drawable and `MeasureViewModel`, `ErrorLogger` by the services and the main ViewModel.

### 8.8 Platform entry points

These classes come from the MAUI template. Each one only starts `MauiProgram.CreateMauiApp()`.

```mermaid
classDiagram
    direction LR
    class MainActivity {
        <<Android>>
    }
    class MainApplication {
        <<Android>>
        #CreateMauiApp() MauiApp
    }
    class WinUIApp["WinUI.App"] {
        <<Windows>>
        #CreateMauiApp() MauiApp
    }
    class AppDelegate {
        <<iOS, Mac Catalyst>>
        #CreateMauiApp() MauiApp
    }
    class Program {
        <<iOS, Mac Catalyst>>
        -Main(string[] args)$
    }
    MauiAppCompatActivity <|-- MainActivity
    MauiApplication <|-- MainApplication
    MauiWinUIApplication <|-- WinUIApp
    MauiUIApplicationDelegate <|-- AppDelegate
    Program ..> AppDelegate : starts
    MainApplication ..> MauiProgram
    WinUIApp ..> MauiProgram
    AppDelegate ..> MauiProgram
```

`MainActivity` locks the app to landscape.

## 9. Extending the app

### Add a display setting

1. Add a property to `DisplaySettings`.
2. Add an `[ObservableProperty]` field to `OscilloscopeViewModel`.
3. Pass the value on in its change hook and request a redraw:

   ```csharp
   partial void OnXChannelIndexChanged(int value)
   {
       Display.XChannel = value;
       Invalidate();
   }
   ```

4. Read it in `OscilloscopeDrawable`.
5. Add the control to `MainPage.xaml`. Use the styles and colors from `Resources/Styles`.

### Add a command

Put `[RelayCommand]` on a private method. The generator creates the command from its name, here `SetTriggerEdgeCommand`:

```csharp
[RelayCommand]
private void SetTriggerEdge(TriggerEdgeMode mode) => TriggerEdgeMode = mode;
```

### Add a trigger type

1. Implement `ITriggerDetector`. Keep the class stateless, because instances are shared between threads.
2. Add a value to `TriggerEdgeMode`.
3. Choose the detector in `OscilloscopeViewModel.CurrentEngineSettings()`.
4. Add a button next to **Rising** and **Falling**.

The sub-sample interpolation in `FeedSearching` assumes that the signal crosses `TriggerLevel` at the trigger sample. Adjust it if this is not true for the new type.

### Add a trigger setting

Extend the `AcquisitionSettings` record, apply it in the constructor and in `ApplyPendingSettings()` of the engine, and call `PushEngineSettings()` from the change hook.

### Change the protocol

Always change app and firmware together. If the frame layout changes, also change `FRAME_MAGIC` and `FrameAssembler.FrameMagic`. Old versions then show up as `invalid` packets instead of wrong pictures.

### Add more channels

Changing `ChannelCount` is not enough. Two channels are fixed in the frame layout, the configuration packet, `RawFrame`, `FrameAssembler`, `OscilloscopeUdpService` and `ReconfigAsync()`. Engine, models, drawing and the channel list already work with any number, and colors for four channels exist.

## 10. Known limitations

- **Sample rate mismatch is not detected.** The frame does not contain the rate. The firmware branch `dev_500ksps` samples at 500 kSPS with the same frame magic. The app would accept its frames and show all times 25 % too long, until `SampleRateHz` is changed to match.
- **Some losses inside the device are invisible.** If the device drops a DMA block because its queue or ring buffer is full, it only counts this (`dma_queue_drops`, `ring_overflow_count`). The stream then contains a gap without a discontinuity flag.
- **Short dropout after a quick device restart.** If the device restarts before it has sent 1000 frames, the app treats the new frames as late until they pass the last known `frame_id`. This takes less than a second.
- **Measurements run on the main thread.** At slow time bases the screen holds millions of samples. With the measure menu open, every new capture and every change of Time/Div or H-Pos measures all of them again.
- **The math trace is computed on the main thread.** While math is on, every new capture computes it over the whole capture buffer, not only the visible part. At 1 s/div these are 4 million samples per capture.
- **No measurements, cursors or trigger on the math trace.** Their sources are channels only.
- **No offset correction.** The calibration corrects the gain per channel and input range, but not a zero offset.
- **Voltages are at the ADC.** Volt/Div, cursors and measurements show the voltage at the converter. They do not scale it to the selected input range.
- **Port conflict at startup.** If UDP port 12345 is already in use, the app only logs the error and shows a red border. It does not try again.
- **`python_helper/config_test.py` in the firmware repository is outdated.** It expects the old frame magic `0xADCD0003`, so its stream monitor sees no frames. It also offers the 50 Ω modes that the device rejects. `udp_reader.py` is up to date.
