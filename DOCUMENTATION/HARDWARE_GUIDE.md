# Hardware Guide

What a device must do to work with the OhmScilloscope app, and a rough guide for building a new one.

The app knows a device only through the UDP protocol. Which parts you use and how you measure is up to you. The exact packet layouts are in the [Developer Guide, chapter 4](DEVELOPER_GUIDE.md#4-udp-protocol). That chapter is the specification. This document explains what it means for your hardware and firmware.

## Contents

1. [Who does what](#1-who-does-what)
2. [Hardware requirements](#2-hardware-requirements)
3. [Firmware requirements](#3-firmware-requirements)
4. [Building a new device step by step](#4-building-a-new-device-step-by-step)
5. [Changing the protocol](#5-changing-the-protocol)
6. [Checklist](#6-checklist)

## 1. Who does what

| Device | App |
|---|---|
| Samples two channels without a pause | Trigger, holdoff, single shot |
| Sends every sample with its scale in volts and seconds | Time/Div, Volt/Div, position |
| Switches the coupling | Drawing, X-Y mode, math |
| Stores and applies the calibration factors | Measurements, cursors |

The device needs no trigger, no display settings and no deep memory. It streams all the time and does not wait for the app.

## 2. Hardware requirements

### Inputs

| Property | Requirement |
|---|---|
| Channels | Exactly two. With one input, send a constant value for the other channel. |
| Sampling | Both channels at the same moment, or close to it. The app treats each sample pair as simultaneous; a delay shows up as a phase error in X-Y mode and math. |
| Resolution | Up to 16 bits. Samples travel as unsigned 16-bit counts. |
| Negative voltages | Possible through the scale: `volts = count × y_increment + y_origin`. An inverting input is fine too, because `y_increment` may be negative. |
| Voltage range | Free. The display covers at most ±25 V around its center (5 V/div), the trigger level ±25 V. |
| Coupling | DC is required. AC is optional, see [Optional features](#optional-features). |

Protect the inputs yourself. The app does not know their limits and cannot warn the user.

### Sample rate

The rate is free, but it has to be constant: the app takes it from every frame and restarts the capture when it changes. It is rounded to whole hertz.

Two limits matter in practice:

- **WiFi.** Each sample pair is 4 bytes. With full frames the load is:

  | Quantity | Formula | Example: 100,000 samples/s per channel |
  |---|---|---|
  | Packets per second | `rate / 360` | 278 |
  | Data rate including UDP and IP headers | `rate × 33.3 bit` | 3.3 Mbit/s |

  Measure what your WiFi sustains without loss and stay well below it.
- **App memory.** The app buffers up to 5 s before and after the trigger. At slow time bases the memory use grows with the sample rate.

A useful picture needs about 10 samples per signal period, so the highest signal frequency is about a tenth of the rate.

### Controller and memory

- WiFi access point mode, with a DHCP server and UDP.
- Enough buffer to keep sampling while WiFi is busy. If it can stall for 20 ms, the buffer has to hold 20 ms of samples: `rate × 4 bytes × 0.02`.
- Sampling that does not depend on the WiFi code, for example through DMA or a core of its own.
- Non-volatile memory for two calibration factors, if you support calibration.

## 3. Firmware requirements

### Network

- Open an access point. The device address must be `192.168.4.1`, because it is fixed in the app. The app does not check the SSID or the password.
- Send the stream to UDP port 12345 of the client.
- Listen on UDP port 12346 for requests. Answer to the address and port the request came from.
- Start streaming as soon as a client has an IP address. Also make the sender of every configuration packet with the right size and magic the stream target. This covers clients with a static IP address.
- Stop sending when the client leaves.

### Sample stream

See [Sample frame](DEVELOPER_GUIDE.md#42-sample-frame) for the layout.

- All values are little-endian, the structure is packed.
- Send 1 to 360 sample pairs per frame. 360 pairs fill one 1500-byte MTU, so the packet is never fragmented. The packet length must match `n_pairs` exactly.
- Send at least one frame every 500 ms, otherwise the app reports "no data". At low sample rates send smaller frames.
- Raise `frame_id` by 1 for every frame sent. Do not reset it on a reconnect or a configuration.
- Fill in the scale for the samples of the same frame, with your own corrections and the calibration factor included. It may change from frame to frame.
- **Set the discontinuity flag** on the first frame of a stream, after a configuration, and whenever samples are missing before a frame. The app cannot see samples you drop before sending. Without the flag it draws a wrong picture.

### Requests from the app

| Request | Answer within | Notes |
|---|---|---|
| [Configuration](DEVELOPER_GUIDE.md#43-configuration-packet) | 3 s | Sets the coupling of both channels. |
| [CAL_GET, CAL_SET](DEVELOPER_GUIDE.md#48-calibration-requests) | 1 s | Reads or stores one factor. Must not interrupt the stream. |

- The app sends the configuration at startup, after every connect and every 5 s until it is confirmed. Applying the same one again must be safe.
- Send the acknowledgement after the settings are applied, with the real result as status.
- Ignore packets with a wrong size or magic.
- While the calibration menu is open, the app reads both factors about twice per second.

### Optional features

| Not supported | What to do |
|---|---|
| AC coupling | Answer a configuration that asks for AC with status `1` (`Invalid`). The app shows a message and returns to the last confirmed coupling. Always accept `0x00` (both DC), the app sends it at startup. |
| Calibration | Answer `CAL_GET` with status `0` and factor `1000`, and `CAL_SET` with status `6` (`StorageFailed`). Without any answer the calibration menu shows `—`; everything else works. |

The configuration itself is not optional. Without an answer the app shows a message and keeps asking.

## 4. Building a new device step by step

The **Connection** menu of the app shows the receive counters. Use it in every step.

1. **Send a test signal.** Open the access point and stream a computed sine on both channels, without any measuring hardware. The app starts in **STOP**; press the button until it shows **RUN**. Done when the app shows two steady traces (equal signals cover each other; move one with its position slider), and **Invalid** stays at 0.

   You can also test the app without any device. This Python script sends a 1 kHz sine of ±1 V on both channels to an app on the same PC. The app still reports that nobody answers its configuration:

   ```python
   import math, socket, struct, time

   RATE, PAIRS = 100_000, 360
   SCALE, ORIGIN = 0.001, -2.0             # volts per count, volts at count 0
   sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
   start, frame_id = time.perf_counter(), 0

   while True:
       header = struct.pack("<IIHH5f", 0xADCD0005, frame_id, PAIRS, 1 if frame_id == 0 else 0,
                            1 / RATE, SCALE, SCALE, ORIGIN, ORIGIN)
       counts = []
       for i in range(PAIRS):
           volts = math.sin(2 * math.pi * 1000 * (frame_id * PAIRS + i) / RATE)
           counts += [round((volts - ORIGIN) / SCALE)] * 2
       sock.sendto(header + struct.pack(f"<{2 * PAIRS}H", *counts), ("127.0.0.1", 12345))
       frame_id += 1
       time.sleep(max(0, start + frame_id * PAIRS / RATE - time.perf_counter()))
   ```

2. **Answer the configuration.** Receive the packet on port 12346 and acknowledge it. Done when the app no longer shows a message and AC/DC can be pressed.
3. **Connect the inputs.** Replace the test signal with real samples. Apply a known DC voltage and set `y_increment` and `y_origin` until the app shows it. Check zero, a positive and a negative voltage.
4. **Check the time axis.** Apply a signal of known frequency and compare it with the Measure menu. A wrong value means that `x_increment` does not match the real sample rate.
5. **Switch the coupling.** Apply a signal with a DC offset. With AC the offset has to disappear.
6. **Add the calibration.** Store the factors, multiply them into `y_increment` and `y_origin`, and check that they survive a restart.
7. **Test the limits.** Let it run for an hour. **Lost** should hardly rise. Then disconnect, reconnect and restart the device; the picture has to come back on its own each time. Block the sending for a moment as well, to check the discontinuity flag.

### Reading the counters

| Counter | Likely cause |
|---|---|
| Packets/s is 0 | Wrong target address or port, or a firewall on the PC blocks UDP port 12345 |
| Packets/s is lower than `rate / n_pairs` | The device drops samples or sends too slowly |
| Invalid rises | Wrong magic, length or byte order, or a scale that is zero or not finite |
| Lost rises | WiFi too weak or sample rate too high |
| Late rises | `frame_id` does not count up, or frames are sent twice |
| Too slow rises | The PC or tablet cannot keep up with the rate |

## 5. Changing the protocol

Stay with the existing protocol if you can: then the app needs no change at all. If a new firmware version needs different packets, a new software version will be required.

Adaptions to the app would be needed in these two files:

| File | Responsible for |
|---|---|
| [`Services/FrameAssembler.cs`](../Services/FrameAssembler.cs) | Sample frames: magic, header, number of pairs, flags, validity checks, frame order |
| [`Services/OscilloscopeUdpService.cs`](../Services/OscilloscopeUdpService.cs) | Device address, ports and timeouts, configuration, acknowledgement, calibration, conversion from counts to volts |

Some changes reach a little further:

| Change | Also adapt |
|---|---|
| New field in the sample frame | `RawFrame` (as received) and `ReceivedFrame` (as handed to the rest of the app) |
| New status or coupling value | `ConfigStatus` or `CouplingMode`, and the message texts in `OscilloscopeViewModel` |
| New setting for the device | `OscilloscopeViewModel` and a control in `MainPage.xaml` |
| More than two channels | See [Add more channels](DEVELOPER_GUIDE.md#add-more-channels) |

As long as `OscilloscopeUdpService` delivers volts and a sample rate, trigger, drawing and measurements need no change.

Rules for a new version:

1. **Give every changed packet a new magic.** An old app then counts the frames as invalid instead of drawing wrong pictures. Do not reuse old magics, see [Configuration packet](DEVELOPER_GUIDE.md#43-configuration-packet).
2. **Change app and device together.** The app supports one version at a time. To support two, let `FrameAssembler` choose the layout by the magic.
3. **Keep a full frame within 1472 bytes.** Larger packets are fragmented, and one lost fragment loses the whole frame. A longer header leaves room for fewer pairs.
4. **Update chapter 4 of the Developer Guide** in the same commit.

## 6. Checklist

- [ ] Access point with DHCP, device address `192.168.4.1`
- [ ] Stream to port 12345 starts without a request
- [ ] Two channels, sampled together at a constant rate
- [ ] At least one frame every 500 ms, at most 360 pairs each
- [ ] `frame_id` counts up by 1 and is not reset while the device runs
- [ ] Scale matches the samples of the same frame
- [ ] Discontinuity flag set whenever samples are missing
- [ ] Configuration acknowledged within 3 s, repeating it is safe
- [ ] `0x00` (both DC) accepted
- [ ] Calibration answered within 1 s and stored permanently, or answered as described under [Optional features](#optional-features)
- [ ] Reconnect and restart work without touching the app
