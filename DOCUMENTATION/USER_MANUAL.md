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
9. [Measure](#9-measure)
10. [Cursor](#10-cursor)
11. [Math](#11-math)
12. [Gain calibration](#12-gain-calibration)
13. [Connection](#13-connection)
14. [Ask AI](#14-ask-ai)
15. [Typical measurements](#15-typical-measurements)
16. [Troubleshooting](#16-troubleshooting)

## 1. Quick start

1. Power the device and wait until it has started.
2. Connect the computer or tablet to the WiFi network **`ohmscilloscope`**. The default password is `12345678`. The device accepts one client at a time.
3. Start the app. The red border around the display disappears as soon as data arrives.
4. Set coupling and gain of both channels, then press **RECONFIG**.
5. Press the mode button once, so that it shows **RUN**.
6. Adjust **Time/Div**, **Volt/Div** and the trigger level until the signal stands still.

The network has no internet access. If the system asks whether to stay connected, confirm it.

## 2. The screen

The display is on the left, the control panel on the right, the soft keys below the display. The grid has 10 × 10 divisions.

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
- **Numbered triangles on the left:** the zero line of each visible channel, and with `M` the zero line of the math trace. If a zero line is outside the display, an arrow at the edge points to it.

### Soft keys

The keys under the display open a menu in the control panel. From left to right: **Connection**, **Gain Cal**, **✦ Ask AI**, **Math**, **Measure** and **Cursor**. The open key is red. Only one menu is shown at a time. Press the key again to return to the normal menu with display mode, time base, trigger and channels. RUN/STOP and RECONFIG stay at the top in every menu.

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

Sets the input range in nine steps: 1, 2, 3, 5, 8, 10, 12, 16 and 24 V. Each range has its own [gain correction](#12-gain-calibration).

### Volt/Div

Sets the vertical scale from 10 mV to 2 V per division.

- **`<` and `>`** step through 10, 20, 50, 100, 200, 500 mV, 1 and 2 V.
- **The slider** allows finer steps.
- **Tap the value** to type it, for example `500mV` or `0,5 V`. A number without a unit is in volts.

Volt/Div refers to the voltage at the analog-to-digital converter. It does not take the gain setting into account.

## 9. Measure

Press **Measure** under the display. The control panel shows automatic measurements of one channel.

- **Source:** tap the channel badge to switch to the next visible channel.
- The values refer to the **visible part of the trace**. For frequency and period, at least two periods must be on screen.
- Voltages refer to the converter input, like Volt/Div. They do not include the gain setting.
- `—` means that the value cannot be measured, for example a frequency of a flat line.
- Measurements work in Y-T mode only.

| Measurement | Meaning |
|---|---|
| Vpp | Difference between maximum and minimum |
| Max, Min | Highest and lowest value |
| Mean | Average value |
| RMS | Root mean square, including the constant part |
| Frequency, Period | Repetition of the signal, from the rising edges |
| Rise time, Fall time | Time from 10 % to 90 % of the range and back, averaged over all edges |
| +Width, −Width | Time above and below the middle level |
| Duty cycle | +Width divided by the period |

## 10. Cursor

Press **Cursor** under the display. It offers two time cursors (X1, X2) and two voltage cursors (Y1, Y2). They are drawn as dashed violet lines. All cursors are hidden when the app starts.

- **X1, X2, Y1, Y2** buttons show or hide each cursor separately. A shown cursor's button is violet.
- A shown cursor stays on the display after you close the menu or open another one.
- Each cursor has its button on the left, its value on the right and its slider below.
- **Sliders** move each cursor across the display. The slider of a hidden cursor is grey with a thin violet outline, like the slider of a hidden channel. It can still be moved.
- A hidden cursor shows `—`. **ΔX**, **1/ΔX** and **ΔY** need both cursors of the pair.
- **X1, X2** show the time relative to the trigger position (H-Pos). **ΔX** is the difference, **1/ΔX** the matching frequency.
- **Y1, Y2** show the voltage of a channel at that height. **ΔY** is the difference. Choose the channel with **CH1** or **CH2** in the Voltage (Y) section; the selected one is in its channel color. A hidden channel cannot be chosen.
- A cursor keeps its place on the screen when you change Time/Div or Volt/Div. Its readout changes instead.
- Cursors work in Y-T mode only.

## 11. Math

Press **Math** under the display. The math trace combines two channels and is drawn in mint green.

- **Show math trace** switches the trace on or off. It stays on the display after you close the menu.
- **Badges:** source A on the left, source B on the right. Tap a badge to change its channel. A hidden channel can be a source too, e.g. to show only the difference of two probes.
- **A + B, A − B, A × B** choose the operation. The formula is shown between the badges.
- **Scale:** **<** and **>** change the scale in steps of 1-2-5. A sum or difference is in V/div, a product in V²/div.
- **Position** moves the zero line of the trace. It is marked with `M` on the left. **Center** puts it back in the middle. While the trace is off, the slider is grey with a thin mint outline.
- Voltages are at the converter input, like Volt/Div. They do not include the gain setting.
- The math trace is shown in Y-T mode only. Measure, cursors and the trigger work on channels, not on the math trace.

## 12. Gain calibration

Component tolerances make every device read its inputs a little too high or too low, and the error differs between the input ranges. Press **Gain Cal** under the display to correct this once per device. Each channel has one factor per input range. The app multiplies every received sample of the channel by the factor of the range the device runs with, so the display, the trigger, the cursors and the measurements all use the corrected values.

- **The range** at the top of each channel is the same setting as **Gain** in the normal menu. The factor below it belongs to this range. After changing the range, press **RECONFIG**: until then the menu shows a note, and the samples still use the factor of the previous range.
- **< and >** change the factor by 0.001. Tap the value to type it, e.g. `1.025` or `0,98`.
- **Reset** sets the factor of the shown range back to ×1.000. The button is in the channel color while a correction is set.
- The factor ranges from ×0.500 to ×2.000.
- The factors are stored on this computer or tablet in `calibration.json`. The menu shows the full path. The app reads the file at every start.
- A new factor applies to samples received from then on. A stopped picture does not change.

### Calibrate a channel

1. Connect a generator with a known amplitude, e.g. a 1 kHz sine with 2 Vpp, to the channel.
2. Press **Gain Cal**, choose the input range of the channel and press **RECONFIG**. Switch to **RUN** and adjust Time/Div so that several periods are visible.
3. Press **Measure** and read **Vpp** of the channel.
4. Calculate the factor: known amplitude divided by measured amplitude, e.g. 2.00 V / 1.95 V = 1.026.
5. Press **Gain Cal** and type the factor for the channel.
6. Check **Vpp** in the Measure menu again.
7. Repeat from step 2 for each input range you use.

## 13. Connection

Press **Connection** under the display to check the WiFi link. The counters are updated once per second.

| Counter | Meaning |
|---|---|
| Packets/s | Valid packets in the last second. About 1100 is normal. |
| Lost | Packets that never arrived. A rising value means a weak WiFi connection. |
| Too slow | Packets dropped because the app could not keep up. |
| Late | Late or duplicate packets. |
| Invalid | Packets in an unknown format, for example from a different firmware version. |
| Socket errors | Errors reported by the operating system. |

All counters except Packets/s count from the start of the app. `—` means that the app has not received anything yet.

## 14. Ask AI

Ask the scope assistant anything. Press **✦ Ask AI** under the display, type your question in the field at the bottom and press **Send** or Enter.

## 15. Typical measurements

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

## 16. Troubleshooting

| Problem | Solution |
|---|---|
| Border stays red | Check that the computer or tablet is connected to the `ohmscilloscope` network and that no other client is. On Windows, allow the app through the firewall. Only one program at a time can receive the data (UDP port 12345), so close other copies of the app and restart it. |
| **Invalid** keeps rising (Connection menu) | App and firmware versions do not match. |
| **Lost** keeps rising (Connection menu) | Move closer to the device or away from other WiFi networks. |
| **Too slow** keeps rising (Connection menu) | Close other programs. |
| Measurements show `—` | Show at least two periods for frequency and period. Check that the source channel is visible and the display is in Y-T mode. |
| Mode button only shows a message | Press **RECONFIG** first. |
| Border is orange | Move the trigger level into the signal. Check trigger channel and edge. |
| No new picture in RUN | Slow time bases need up to 10 seconds. Otherwise reduce the holdoff. |
| Picture jumps although the border is green | The signal has several matching edges per period. Use **Holdoff**. |
| Flat line, or no line | Check that the channel is visible. Reduce Volt/Div and check the zero line marker. |
| Gain or coupling changes nothing | Press **RECONFIG**. |
| Amplitudes are a few percent off | Calibrate the channel, see [Gain calibration](#12-gain-calibration). |
| Calibration is lost after a restart | The app could not write `calibration.json`. It shows a message in that case. Check the free space of the device. |
| A curve appears without a connected probe | The firmware was built with its signal simulator. See the [Developer Guide](DEVELOPER_GUIDE.md#test-without-the-analog-board). |
