# User Manual

OhmScilloscope shows the signals of the ohmscilloscope hardware, a two-channel oscilloscope based on an ESP32-S3. The device opens its own WiFi network and streams its samples to the app. The app runs on Windows and on Android tablets.

## Contents

1. [Quick start](#1-quick-start)
2. [The screen](#2-the-screen)
3. [Acquisition: RUN, SINGLE, STOP](#3-acquisition-run-single-stop)
4. [RECONFIG](#4-reconfig)
5. [Display mode](#5-display-mode)
6. [Time/Div](#6-timediv)
7. [Trigger](#7-trigger)
8. [Channels](#8-channels)
9. [Typical measurements](#9-typical-measurements)
10. [Troubleshooting](#10-troubleshooting)

## 1. Quick start

1. Power the device and wait until it has started.
2. Connect the computer or tablet to the WiFi network **`ohmscilloscope`**. The default password is `12345678`. The device accepts one client at a time.
3. Start the app. The red border around the display disappears as soon as data arrives.
4. Set coupling and gain of both channels, then press **RECONFIG**.
5. Press the mode button once, so that it shows **RUN**.
6. Adjust **Time/Div**, **Volt/Div** and the trigger level until the signal stands still.

The network has no internet access. If the system asks whether to stay connected, confirm it.

## 2. The screen

The display is on the left, the control panel on the right. The grid has 10 × 10 divisions.

### Border color

| Border | Meaning |
|---|---|
| Red | No data arrives from the device. |
| Grey | Data arrives. The acquisition is stopped or waits for the first capture. |
| Orange | The last capture found no trigger edge. The picture is not aligned. |
| Green | The last capture is aligned on a trigger edge. |

In X-Y mode the border is grey, or red without data.

### Markers

- **Dashed line with `T`:** the trigger level.
- **Triangle at the top:** the horizontal trigger position.
- **Numbered triangles on the left:** the zero line of each visible channel. If a zero line is outside the display, an arrow at the edge points to it.

### Receive counters

The line below the display is updated once per second.

| Counter | Meaning |
|---|---|
| `pkt/s` | Valid packets in the last second. About 1100 is normal. |
| `lost` | Packets that never arrived. A rising value means a weak WiFi connection. |
| `too slow` | Packets dropped because the app could not keep up. |
| `late` | Late or duplicate packets. |
| `invalid` | Packets in an unknown format, for example from a different firmware version. |
| `socket errors` | Errors reported by the operating system. |

All counters except `pkt/s` count from the start of the app.

## 3. Acquisition: RUN, SINGLE, STOP

One button switches through the modes: **STOP → RUN → SINGLE → STOP**. It works only after the first successful [RECONFIG](#4-reconfig).

| Mode | Meaning |
|---|---|
| **STOP** | The last picture stays on the display. New samples are ignored. |
| **RUN** | Captures continuously. On Android the screen stays on. |
| **SINGLE** | Waits for one trigger, shows that capture and returns to STOP. |

A capture contains much more than the visible part: 100 divisions before and 100 divisions after the trigger, each limited to 5 seconds. At slow time bases it therefore takes a while until a new picture appears, up to 10 seconds plus the wait for the trigger.

## 4. RECONFIG

**RECONFIG** sends the gain and coupling of both channels to the device and waits for its answer. Changes to **Gain** and **Coupling** have no effect until you press it. All other settings act on the display only and need no RECONFIG.

If something goes wrong, the app shows one of these messages:

| Message | What to do |
|---|---|
| The device rejected the settings. | App and firmware do not match. Update both. |
| The device was busy. Please try again. | Press RECONFIG again. |
| The gain potentiometer did not respond. | Check the analog board, then try again. |
| The coupling switch failed. | Restart the device. |
| Device hardware not ready (check the ESP boot log). | The analog board was not found at startup. Check it and restart the device. |
| No answer from the device. | Check the WiFi connection. The settings may have been applied anyway, so press RECONFIG again. |
| RECONFIG is already running. | Wait for the running RECONFIG to finish. |
| Could not send the settings. | Check the WiFi connection. |

## 5. Display mode

- **Y-T** shows the visible channels over time.
- **X-Y** plots one channel against the other, for example for Lissajous figures or diode curves. Tap the **X** and **Y** badges to choose the channels. Time/Div and the trigger controls are hidden in this mode, but their last settings still control the capture.

## 6. Time/Div

Sets how much time one horizontal division covers, from 1 µs to 1 s.

- **`<` and `>`** step through 1, 10, 100, 200, 500 µs, 1, 10, 100, 200, 500 ms and 1 s.
- **The slider** sets any value in between.
- **Tap the value** to type it, for example `250us`, `1.5ms` or `0,5 s`. A number without a unit is in seconds.

The device takes a sample every 2.5 µs. At 1 µs/div only about four samples are visible, so fast signals look angular.

## 7. Trigger

The trigger keeps a repeating signal in place. It looks for the moment at which the signal crosses the trigger level.

- **Channel badge:** tap it to switch to the next visible channel.
- **Level slider:** moves the dashed trigger line.
- **Rising / Falling:** the direction in which the signal has to cross the level.
- **H-Pos:** where the trigger point appears: 0 % is left, 50 % is the center, 100 % is right.
- **Holdoff:** ignores further edges for a time after a trigger. Use it for signals with several edges per period, such as bursts. Set it to about the length of one repetition. Choose a step from **Off** to 1 s with `<` and `>`, or tap the value and type it, for example `14.3ms`. Typing `off` or `0` switches it off.

## 8. Channels

Each channel has its own color.

### Visibility and position

- **Tap the number badge** to hide or show the channel. A hidden channel keeps its settings, but they are folded away. If the trigger was on this channel, it moves to a visible one.
- **The slider next to the badge** moves the zero line. Drag it to one end and release it to move on by half a screen. This reaches up to ±15 divisions.

### Coupling

- **DC** shows the complete signal.
- **AC** removes the constant part, for example to see ripple on a supply voltage.

### Gain

Sets the input amplifier in ten steps. The number is the raw value for the hardware (0 to 1023), not a factor.

### Volt/Div

Sets the vertical scale from 10 mV to 2 V per division.

- **`<` and `>`** step through 10, 20, 50, 100, 200, 500 mV, 1 and 2 V.
- **The slider** allows finer steps.
- **Tap the value** to type it, for example `500mV` or `0,5 V`. A number without a unit is in volts.

Volt/Div refers to the voltage at the analog-to-digital converter. It does not take the gain setting into account.

## 9. Typical measurements

### Watch a repeating signal

1. Set coupling and gain, then press **RECONFIG**.
2. Switch to **RUN**.
3. Move the trigger level into the signal, until the border turns green.
4. Adjust Time/Div so that two or three periods are visible.

### Capture a single event

1. Choose trigger channel, edge and level.
2. Set **H-Pos** to about 20 % to see more of what follows the event.
3. Press the mode button until it shows **SINGLE**.
4. Trigger the event. The app switches to **STOP** and keeps the picture.

### Show a characteristic curve

1. Connect the two signals to channel 1 and channel 2.
2. Press **RECONFIG** and switch to **RUN**.
3. Switch to **X-Y** and choose the X and Y channels.
4. Adjust Volt/Div and position of both channels.

## 10. Troubleshooting

| Problem | Solution |
|---|---|
| Border stays red | Check that the computer or tablet is connected to the `ohmscilloscope` network and that no other client is. On Windows, allow the app through the firewall. Only one program at a time can receive the data (UDP port 12345), so close other copies of the app and restart it. |
| `invalid` keeps rising | App and firmware versions do not match. |
| `lost` keeps rising | Move closer to the device or away from other WiFi networks. |
| `too slow` keeps rising | Close other programs. |
| Mode button only shows a message | Press **RECONFIG** first. |
| Border is orange | Move the trigger level into the signal. Check trigger channel and edge. |
| No new picture in RUN | Slow time bases need up to 10 seconds. Otherwise reduce the holdoff. |
| Picture jumps although the border is green | The signal has several matching edges per period. Use **Holdoff**. |
| Flat line, or no line | Check that the channel is visible. Reduce Volt/Div and check the zero line marker. |
| Gain or coupling changes nothing | Press **RECONFIG**. |
| A curve appears without a connected probe | The firmware was built with its signal simulator. See the [Developer Guide](DEVELOPER_GUIDE.md#test-without-the-analog-board). |
