# Developer Guide

How the app is built, how data flows through it and how it talks to the device. The diagrams are written in [Mermaid](https://mermaid.js.org). GitHub renders them directly; in an editor you may need a Mermaid extension.

The app knows the device only through the [UDP protocol](#4-udp-protocol). How the device is built and how it measures is not part of this project: any device that follows the protocol works. The [Hardware Guide](HARDWARE_GUIDE.md) explains how to build one.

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
    device["Device<br/>WiFi access point"]
    subgraph client["Windows PC or Android tablet"]
        app["OhmScilloscope app"]
    end
    device -- "sample stream, UDP 12345" --> app
    app -- "configuration, UDP 12346" --> device
    device -- "acknowledgement" --> app
```

The device sends samples together with their scale in volts and seconds. Trigger, scaling to the display and drawing all happen in the app. The app sets only the coupling and the [calibration](#calibration) factors on the device.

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
        Services["Services<br/>UDP, acquisition engine,<br/>measurements, math, dialogs"]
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
| `Services/` | Network, trigger, measurements, math trace, dialogs, file launcher | Knows neither ViewModels nor Views |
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
    M->>DI: IDialogService, IFileLauncher and OscilloscopeViewModel (singleton)
    M->>DI: MainPage (transient)
    Note over P,DI: App creates the window with AppShell, which requests MainPage
    DI->>VM: new OscilloscopeViewModel(dialogService, fileLauncher)
    VM->>VM: create AcquisitionEngine
    VM->>UDP: new, subscribe to events, Start()
    DI->>Page: new MainPage(viewModel)
    Page->>Page: create OscilloscopeDrawable(Data, Display)
```

The connection is opened once and lives as long as the app. The ViewModel creates engine and UDP service itself; they are not in the DI container.

## 4. UDP protocol

This section is the specification the device has to follow. In the app, `FrameAssembler.cs` and `OscilloscopeUdpService.cs` implement the sample stream, `OscilloscopeUdpService.cs` the configuration and the calibration.

### 4.1 Network

| Property | Value |
|---|---|
| WiFi | Access point of the device, SSID `ohmscilloscope`, WPA2, one client |
| Device address | `192.168.4.1` |
| Client address | Assigned by DHCP |
| Byte order | Little-endian, packed structures |

| Port | Direction | Content |
|---|---|---|
| 12345 on the client | Device to app | [Sample frames](#42-sample-frame) |
| 12346 on the device | App to device | [Configuration packet](#43-configuration-packet), [calibration requests](#48-calibration-requests) |
| Source port of the request | Device to app | [Acknowledgement](#44-acknowledgement), [calibration reply](#48-calibration-requests) |

There is no handshake or keep-alive. UDP does not guarantee delivery: lost sample frames are detected but never sent again.

### 4.2 Sample frame

1472 bytes: a 32-byte header and 360 sample pairs. With the UDP and IP headers this makes 1500 bytes, so a frame fits exactly into one 1500-byte MTU and is never fragmented.

```mermaid
packet-beta
title Sample frame, bit offsets
0-31: "magic = 0xADCD0005"
32-63: "frame_id"
64-79: "n_pairs = 360"
80-95: "flags"
96-127: "x_increment"
128-159: "y_increment CH1"
160-191: "y_increment CH2"
192-223: "y_origin CH1"
224-255: "y_origin CH2"
256-271: "pair 0: CH1"
272-287: "pair 0: CH2"
288-319: "... up to pair 359"
```

| Offset | Size | Field | Meaning |
|---|---|---|---|
| 0 | 4 | `magic` | `0xADCD0005`. Identifies the format version. |
| 4 | 4 | `frame_id` | Counts up by 1 for every frame sent. Starts at 0 only when the device boots. |
| 8 | 2 | `n_pairs` | Number of sample pairs. The device sends 360, the app accepts 1 to 360. |
| 10 | 2 | `flags` | Bit 0: discontinuity. All other bits are reserved. |
| 12 | 4 | `x_increment` | `float32`, seconds between two samples of a channel |
| 16 | 4 | `y_increment[0]` | `float32`, volts per count of channel 1 |
| 20 | 4 | `y_increment[1]` | `float32`, volts per count of channel 2 |
| 24 | 4 | `y_origin[0]` | `float32`, volts at count 0 of channel 1 |
| 28 | 4 | `y_origin[1]` | `float32`, volts at count 0 of channel 2 |
| 32 | 4 × n_pairs | samples | Alternating CH1 and CH2, each a `uint16` count |

**The preamble** (`x_increment`, `y_increment`, `y_origin`) works like the waveform preamble of a lab scope (Rigol `:WAV:PRE?`, Tektronix `WFMOutpre?`). It is in physical units, so the app needs to know nothing about the device:

`volts at the input = count × y_increment + y_origin`

The device sends the preamble that is valid for the samples of the same frame, with all its own corrections and the calibration factor included. It may change from frame to frame: a trace keeps its height in volts, only Volt/Div sizes it.

The app converts every sample to volts as soon as it arrives, so trigger, drawing, cursors and measurements all work in volts.

**The sample rate is part of the preamble** (`x_increment`). The app takes it from every frame and has no default of its own.

**Example**, a first frame after boot with 1 µs between samples: `05 00 CD AD` `00 00 00 00` `68 01` `01 00` `BD 37 86 35` …, which is magic, frame 0, 360 pairs, the discontinuity flag and 1 µs.

### 4.3 Configuration packet

5 bytes. It holds the coupling only. The app sends it when the user changes the coupling, at startup, after every connect, and again until the device confirms it (see [4.6](#46-configuration)).

```mermaid
packet-beta
title Configuration packet, bit offsets
0-31: "magic = 0xCF000006"
32-39: "coupling"
```

| Offset | Size | Field | Meaning |
|---|---|---|---|
| 0 | 4 | `magic` | `0xCF000006` |
| 4 | 1 | `coupling` | Bits 1:0 coupling of channel 1, bits 3:2 coupling of channel 2 |

Coupling is `0` for DC and `2` for AC; `1` and `3` are invalid. This leaves four valid values:

| `coupling` | Channel 1 | Channel 2 |
|---|---|---|
| `0x00` | DC | DC |
| `0x02` | AC | DC |
| `0x08` | DC | AC |
| `0x0A` | AC | AC |

**Example**, channel 1 DC, channel 2 AC: `06 00 00 CF` `08`.

The magics `0xCF000001` and `0xCF000003` to `0xCF000005` belonged to earlier packets. Do not use them again.

### 4.4 Acknowledgement

5 bytes, sent to the address and port the configuration packet came from.

```mermaid
packet-beta
title Acknowledgement, bit offsets
0-31: "magic = 0xCF000002"
32-39: "status"
```

| Status | App (`ConfigStatus`) | Meaning |
|---|---|---|
| 0 | `Ok` | Settings applied |
| 1 | `Invalid` | Invalid coupling bits |
| 2 | `Busy` | The device was busy. Nothing was changed. |
| 3 | `ApplyFailed` | The device could not apply the settings |
| 4 | `CouplingFailed` | The device could not switch the coupling |
| 5 | `NotReady` | The device did not start up correctly |
| 6 | `StorageFailed` | Only in the [calibration reply](#48-calibration-requests): the factor could not be read or stored |

The app adds three results of its own that never appear on the wire: `NoAck` (100), `SendFailed` (101) and `AlreadyRunning` (102).

### 4.5 Connection and streaming

```mermaid
sequenceDiagram
    participant App
    participant Device

    Note over App: listens on UDP 12345 from startup
    App->>Device: the PC or tablet joins the WiFi network
    Device->>App: IP address by DHCP
    Note over Device: stream target = this address
    Device->>App: frame n, discontinuity = 1
    loop stream
        Device->>App: frame n+1, n+2, ...
    end
    Note over App: live as soon as a frame arrived within the last 500 ms
    App--xDevice: client leaves the network
    Note over Device: stop sending
    Note over App: no frame for 500 ms: not live, red border
```

- The device streams as soon as a client has an IP address. The app does not need to ask for it.
- Every configuration packet with the right size and magic makes its sender the stream target, even if its values are rejected. This covers clients with a static IP address.
- `frame_id` keeps counting across reconnects and configurations.

The device sets the discontinuity flag on the first frame of a stream, after a configuration, and whenever samples are missing before a frame. It may send a frame twice with the same `frame_id`; the app drops the second one.

### 4.6 Configuration

```mermaid
sequenceDiagram
    actor User
    participant VM as OscilloscopeViewModel
    participant UDP as OscilloscopeUdpService
    participant Device

    alt user
        User->>VM: presses AC or DC
    else app
        Note over VM: startup, data is back,<br/>or not confirmed for 5 s
    end
    VM->>UDP: SendConfigAndWaitAckAsync(...)
    UDP->>Device: configuration packet (5 bytes) to port 12346
    Note over UDP: waits up to 3 s
    alt wrong size or magic
        Note over Device: ignored, no answer
        UDP-->>VM: NoAck after 3 s
    else
        Note over Device: check and apply the settings
        Device->>UDP: ACK with status
        Note over UDP: on Ok: FrameAssembler.Reset()
        UDP-->>VM: ConfigStatus
    end
    Note over VM: Ok: coupling is confirmed
```

`OscilloscopeViewModel` keeps the coupling in the device equal to the buttons (`SyncCouplingAsync`):

- **When it sends.** At startup, when the user presses AC or DC, when data arrives again after a loss, and every 5 s while no data arrives or the coupling is not confirmed. So the device gets the coupling again after a restart, and a client with a static IP address becomes the stream target without any action of the user.
- **One at a time.** A change made while a packet waits for its answer is sent right after it. The newest coupling wins.
- **Temporary failures** (`NoAck`, `Busy`, `SendFailed`, `AlreadyRunning`) are repeated once at once while data arrives, then every 5 s. The same configuration can arrive several times, so applying it again must be safe.
- **Refusals** (`Invalid`, `ApplyFailed`, `CouplingFailed`, `NotReady`) are not repeated until the user presses a button or the connection was lost. The buttons go back to the coupling confirmed last.
- **Messages.** One per problem, not one per attempt. Without data and without an answer there is none, because the red border already shows it.
- **Pauses of the stream** within 3 s after a configuration do not count as a lost connection. Otherwise each configuration could cause the next one.
- Each configuration uses a new source port, so a late answer to an earlier one cannot be mistaken for the current one.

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

A preamble with `x_increment ≤ 0`, `y_increment = 0` or a value that is not finite also counts as invalid.

A discontinuity makes the engine discard the running capture, so a picture never contains a gap.

Frames that the device skips on purpose leave no gap in `frame_id`, because only sent frames are counted. The discontinuity flag is the only sign of them.

### 4.8 Calibration requests

The device stores one factor per channel and multiplies it into `y_increment` and `y_origin` of the frame preamble. Factors are thousandths: `1000` = ×1.000, valid from `500` to `2000`. A device without a stored factor uses and reports `1000`.

**CAL_GET**, 5 bytes: read the factor of one channel.

| Offset | Size | Field | Meaning |
|---|---|---|---|
| 0 | 4 | `magic` | `0xCF000007` |
| 4 | 1 | `channel` | `0` = channel 1, `1` = channel 2 |

**CAL_SET**, 7 bytes: store the factor of one channel.

| Offset | Size | Field | Meaning |
|---|---|---|---|
| 0 | 4 | `magic` | `0xCF000008` |
| 4 | 1 | `channel` | `0` or `1` |
| 5 | 2 | `factor` | Thousandths, 500 to 2000 |

**Reply** to both, 8 bytes, sent to the address and port the request came from:

| Offset | Size | Field | Meaning |
|---|---|---|---|
| 0 | 4 | `magic` | `0xCF000009` |
| 4 | 1 | `status` | `0` Ok, `1` invalid channel or factor, `6` storage failed |
| 5 | 1 | `channel` | As requested |
| 6 | 2 | `factor` | The factor stored now |

A new factor applies from the next frame on and survives a restart of the device. A calibration request does not interrupt the stream and does not make its sender the stream target.

**Example**, store ×1.025 for channel 1: `08 00 00 CF` `00` `01 04`; reply `09 00 00 CF` `00` `00` `01 04`.

## 5. Information flows

### 5.1 From the signal to the screen

```mermaid
flowchart TD
    frame["Sample frame<br/>from the device"]
    subgraph receive["Receive task"]
        socket["UdpReceiver<br/>socket buffer 4 MB"]
    end
    subgraph process["Process task"]
        assembler["FrameAssembler<br/>validate, check order"]
        service["OscilloscopeUdpService<br/>counts to volts<br/>with the preamble"]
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
| `RawFrame` | Counts and preamble of both channels | New for every packet |
| `ReceivedFrame` | Samples in volts and the sample rate | **Reused.** Valid only during the event call |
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
    Slider->>VM: TriggerLevelSliderValue (two-way binding)
    VM->>VM: TriggerLevel = field center + slider value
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
| Coupling | | | ✓ at once |
| Calibration factor | | | ✓ at once |
| Cursor positions | ✓ | | |
| Math operation, sources, scale, position | ✓ | | |
| Cursor and measure source | | | |

The cursor and measure sources only change readouts in the control panel.

### 5.3 Acquisition mode and border color

```mermaid
stateDiagram-v2
    direction LR
    [*] --> Stop
    Stop --> Run: button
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

`y = center − sample / VoltDiv × height / 10 − offset × height / 10`

Every path point is a native call on Android. With more than two samples per pixel column, `TraceDecimator` therefore keeps only the minimum and maximum of each column, so that short peaks stay visible. The X-Y trace is limited to 8000 points.

### Soft keys, measure, cursor and math menus

The soft keys under the display set `OscilloscopeViewModel.ActivePanel` (`ControlPanel`). The control panel shows exactly one menu: `Main`, `Measure`, `Cursor`, `Math`, `Calibration`, `AskAi` or `Connection`. Pressing the key of the open menu returns to `Main`. The `Connection` menu shows the receive counters that `OscilloscopeUdpService.StatsUpdated` publishes once per second.

The `AskAi` menu ("✦ Ask AI") lets the user ask the scope assistant anything. `AskAiViewModel` keeps the conversation and answers with `AskAI.mp4` from `Resources/Raw`, opened through `IFileLauncher` in the system player. The answer ships with the app, so it works on the scope's WiFi without internet.

- **`DisplayWindow.Visible()`** computes which samples the Y-T display shows. The drawable and the measurements both use it, so a measurement always covers exactly the visible trace.
- **`MeasureViewModel`** calls `WaveformMeasurement.Measure()` on the visible samples of its source channel. Voltages are at the input, like Volt/Div. Frequency, period and widths use the crossings of the middle level with a hysteresis of 10 % of the peak-to-peak value. Rise and fall time run from 10 % to 90 % of the range. Time values need at least 5 mV peak-to-peak; frequency needs two rising edges on screen.
- **Vpp avg** is the mean Vpp of the last 32 captures (`PeakToPeakAverageCount`), shown with four significant digits. The main ViewModel calls `NotifyNewCapture()` before it redraws a new capture, so other redraws of the same capture (time base, H-Pos, Volt/Div) do not count it twice. The average starts again when the menu opens, or when the source channel, the number of visible samples or the sample rate changes. The start of the visible part is not checked, because it moves with the trigger point of every capture.
- **`CursorViewModel`** keeps the cursor positions in screen divisions. X readouts are times relative to H-Pos, Y readouts are `(position − channel offset) × Volt/Div` of the source channel, chosen with one button per channel (`Choices`, `SelectChannelCommand`). Each cursor has its own switch (`IsX1Visible` … `IsY2Visible`, all off at start) and stays on screen when the menu closes, so the drawable reads one `ShowCursor…` flag per cursor. A hidden cursor has no readout; a difference needs both cursors of its pair.
- **`MathViewModel`** computes the math trace with `WaveformMath.Compute()` into `ChannelData.MathSamples`. The samples are in volts (V² for a product) and drawn with their own scale (`DisplaySettings.MathUnitsPerDiv`). The trace is computed again for each new capture (`OscilloscopeViewModel.LoadAcquisitionResult`) and when operation, source or the on/off switch change. Scale and position only redraw. The buffer is reused while its length stays the same, and nothing is computed while math is off. Any channel can be a source, also a hidden one. Like the cursors, the trace stays on screen after the menu closes.
- Measure and cursor menus work in Y-T mode only. Both sources can only be visible channels (`ChannelSourceViewModel`).
- `OscilloscopeViewModel.Invalidate()` refreshes both readouts together with each redraw. The measurement runs only while its menu is open, because it runs on the main thread.

### Calibration

The **Calibration** soft key opens a menu with one correction factor per channel (`ChannelViewModel.CalibrationFactor`), from ×0.500 to ×2.000 in steps of 0.001. It matches the display to a known signal. A device that needs no correction stays at ×1.000.

- **Where it is stored and acts.** In the device, see [4.8](#48-calibration-requests). The app stores nothing and never applies a factor itself; it converts every frame with its preamble. Trigger, display, cursors and measurements therefore all see the corrected values, and the calibration stays with the device, whichever tablet connects. A stopped trace is not rescaled.
- **Reading.** While the menu is open, `OscilloscopeViewModel.PollCalibrationAsync()` reads the factors every 500 ms. Until a factor is known it shows `—` and its < > buttons are off. A failed request shows why in `CalibrationStatusText` and is retried with the next poll.
- **Writing.** < >, Reset and the entry show the new factor at once and raise `CalibrationFactorRequested`. The main ViewModel writes it (`WriteCalibrationAsync()`) and shows the factor of the reply, which is what the device stored. If a write fails, the factor shows `—`. A reply that is older than the newest write of the channel is ignored, and the poll skips a channel while one of its writes is in flight.
- **Requests and configurations** share one lock in `OscilloscopeUdpService`, so a reply always belongs to the request in flight. A calibration request waits up to 5 s for the lock and 1 s for its reply; a configuration waits up to 1.5 s for the lock, so a poll in flight does not reject it.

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
        +bool IsDataLive
        +ControlPanel ActivePanel
        +string CalibrationStatusText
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
        +float TriggerLevelSliderValue
        +TriggerLevelDragCompletedCommand
        +TriggerEdgeMode TriggerEdgeMode
        +float TriggerHorizPosition
        +float HoldoffSeconds
        +event DisplayInvalidated
        +CycleAcquisitionModeCommand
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
        -KeepCouplingSyncedAsync() Task
        -SyncCouplingAsync() Task
        -PollCalibrationAsync(CancellationToken) Task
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
        +float VoltDivVolts
        +float VoltDivSliderLogValue
        +float CalibrationFactor
        +bool IsCalibrationFactorKnown
        +event CouplingRequested()
        +event CalibrationFactorRequested(ChannelViewModel, float)
        +ToggleVisibilityCommand
        +OffsetDragCompletedCommand
        +SetCouplingCommand
        +IncreaseVoltDivCommand
        +DecreaseVoltDivCommand
        +ShowVoltDivEntryCommand
        +CommitVoltDivEntryCommand
        +IncreaseCalibrationFactorCommand
        +DecreaseCalibrationFactorCommand
        +ShowCalibrationFactorEntryCommand
        +CommitCalibrationFactorEntryCommand
        +ResetCalibrationFactorCommand
        +SetCalibrationFactor(float factor)
        +ClampCalibrationFactor(float factor)$ float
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
        +int PeakToPeakAverageCount$
        +Refresh()
        +NotifyNewCapture()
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
    MeasureViewModel *-- "13" MeasurementReadout
    OscilloscopeViewModel *-- "6" MeasurementReadout : ConnectionReadouts
    OscilloscopeViewModel --> IDialogService
    OscilloscopeViewModel --> OscilloscopeUdpService
    OscilloscopeViewModel --> AcquisitionEngine
```

Not shown: properties that only derive a text or flag for the view, such as `TimeDivText`, `IsYTMode`, `IsCursorPanelActive` or `CanIncreaseHoldoff`, the readout texts of `CursorViewModel`, `Expression` and `ScaleText` of `MathViewModel` and the state of the tap-to-edit fields.

### 8.4 Services: receiving and configuration

```mermaid
classDiagram
    class OscilloscopeUdpService {
        +int DataPort$
        +uint AckMagic$
        +bool IsDataLive
        +event FrameReceived(ReceivedFrame)
        +event ConnectionError(string)
        +event DataLiveStatusChanged(bool)
        +event StatsUpdated(UdpStreamStats)
        +Start()
        +Stop()
        +SendConfigAndWaitAckAsync(CouplingMode ch1, CouplingMode ch2) Task~ConfigStatus~
        +ReadCalibrationAsync(int channelIndex) Task~CalibrationReply~
        +WriteCalibrationAsync(int channelIndex, float factor) Task~CalibrationReply~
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
    OscilloscopeUdpService ..> CalibrationReply : returns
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
        +AcquisitionEngine(int channelCount, AcquisitionSettings settings)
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
```

### 8.6 Models

```mermaid
classDiagram
    class RawFrame {
        +uint FrameId
        +bool Discontinuity
        +float XIncrement
        +float[] YIncrement
        +float[] YOrigin
        +ushort[] Channel0
        +ushort[] Channel1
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
        +int SampleRateHz
        +bool DisplayFromEnd
        +int TriggerPointIndex
        +float TriggerSubSampleOffset
    }
    class ChannelData {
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
    class CalibrationReply {
        <<record struct>>
        +ConfigStatus Status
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
        ApplyFailed = 3
        CouplingFailed = 4
        NotReady = 5
        StorageFailed = 6
        NoAck = 100
        SendFailed = 101
        AlreadyRunning = 102
    }
    RawFrame ..> ReceivedFrame : converted to volts
    ReceivedFrame ..> AcquisitionResult : captured into
    AcquisitionResult ..> ChannelData : samples
    AcquisitionResult ..> DisplaySettings : trigger position
    AcquisitionResult --> AcquisitionDisplayState
    DisplaySettings --> DisplayMode
    CalibrationReply --> ConfigStatus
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

Always change app and device together. If the frame layout changes, also change `FrameAssembler.FrameMagic`. Old versions then show up as `invalid` packets instead of wrong pictures. The [Hardware Guide](HARDWARE_GUIDE.md#5-changing-the-protocol) lists the files to adapt.

### Add more channels

Changing `ChannelCount` is not enough. Two channels are fixed in the frame layout, the configuration packet, `RawFrame`, `FrameAssembler`, `OscilloscopeUdpService` and `SyncCouplingAsync()`. Engine, models, drawing and the channel list already work with any number, and colors for four channels exist.

## 10. Known limitations

- **The app relies on the discontinuity flag.** If the device loses samples without setting the discontinuity flag, the app cannot see the gap.
- **Short dropout after a quick device restart.** If the device restarts before it has sent 1000 frames, the app treats the new frames as late until they pass the last known `frame_id`. This takes less than a second.
- **Measurements run on the main thread.** At slow time bases the screen holds millions of samples. With the measure menu open, every new capture and every change of Time/Div or H-Pos measures all of them again.
- **The math trace is computed on the main thread.** While math is on, every new capture computes it over the whole capture buffer, not only the visible part. At slow time bases these are millions of samples per capture.
- **No measurements, cursors or trigger on the math trace.** Their sources are channels only.
- **No offset correction.** The calibration scales a channel, but does not correct a zero offset.
- **Calibration needs the device.** Without a connection the calibration menu shows `—` and cannot change anything.
- **Port conflict at startup.** If UDP port 12345 is already in use, the app only logs the error and shows a red border. It does not try again.
