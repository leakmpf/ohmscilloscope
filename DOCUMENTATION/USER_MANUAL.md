# User Manual

OhmScilloscope shows the signals of the ohmscilloscope device, a two-channel oscilloscope. The device opens its own WiFi network and streams its samples to the app. The app runs on Windows and on Android tablets.

## Contents

1. [Quick start](#1-quick-start)
2. [The screen](#2-the-screen)
3. [Acquisition: RUN, SINGLE, STOP](#3-acquisition-run-single-stop)
4. [Display mode](#4-display-mode)
5. [Time/Div](#5-timediv)
6. [Trigger](#6-trigger)
7. [Channels](#7-channels)
8. [Measure](#8-measure)
9. [Cursor](#9-cursor)
10. [Math](#10-math)
11. [Calibration](#11-calibration)
12. [Connection](#12-connection)
13. [Ask AI](#13-ask-ai)
14. [Typical measurements](#14-typical-measurements)
15. [Troubleshooting](#15-troubleshooting)

## 1. Quick start

1. Power the device and wait until it has started.
2. Connect the computer or tablet to the WiFi network **`ohmscilloscope`**. The default password is `12345678`. The device accepts one client at a time.
3. Start the app. The red border around the display disappears as soon as data arrives.
4. Set the coupling of both channels.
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

The keys under the display open a menu in the control panel. From left to right: **Connection**, **Calibration**, **✦ Ask AI**, **Math**, **Measure** and **Cursor**. The open key is red. Only one menu is shown at a time. Press the key again to return to the normal menu with display mode, time base, trigger and channels. RUN/STOP stays at the top in every menu.

## 3. Acquisition: RUN, SINGLE, STOP

One button switches through the modes: **STOP → RUN → SINGLE → STOP**.

| Mode | Meaning |
|---|---|
| **STOP** | The last picture stays on the display. New samples are ignored. |
| **RUN** | Captures continuously. On Android the screen stays on. |
| **SINGLE** | Waits for one trigger, shows that capture and returns to STOP. |

A capture contains much more than the visible part: 100 divisions before and 100 divisions after the trigger, each limited to 5 seconds. At slow time bases it therefore takes a while until a new picture appears, up to 10 seconds plus the wait for the trigger.

## 4. Display mode

- **Y-T** shows the visible channels over time.
- **X-Y** plots one channel against the other, for example for Lissajous figures or diode curves. Tap the **X** and **Y** badges to choose the channels. Time/Div and the trigger controls are hidden in this mode, but their last settings still control the capture.

## 5. Time/Div

Sets how much time one horizontal division covers, from 1 µs to 1 s.

- **`<` and `>`** step through 1, 10, 100, 200, 500 µs, 1, 10, 100, 200, 500 ms and 1 s.
- **The slider** sets any value in between.
- **Tap the value** to type it, for example `250us`, `1.5ms` or `0,5 s`. A number without a unit is in seconds.

The trace connects the samples with straight lines, so it looks angular when only a few samples are on the screen.

## 6. Trigger

The trigger keeps a repeating signal in place. It looks for the moment at which the signal crosses the trigger level.

- **Channel badge:** tap it to switch to the next visible channel.
- **Level slider:** moves the dashed trigger line by up to 5 V up or down. Drag it to one end and release it to move on by 5 V. This reaches up to ±25 V.
- **Rising / Falling:** the direction in which the signal has to cross the level.
- **H-Pos:** where the trigger point appears: 0 % is left, 50 % is the center, 100 % is right.
- **Holdoff:** ignores further edges for a time after a trigger. Use it for signals with several edges per period, such as bursts. Set it to about the length of one repetition. Choose a step from **Off** to 1 s with `<` and `>`, or tap the value and type it, for example `14.3ms`. Typing `off` or `0` switches it off.

## 7. Channels

Each channel has its own color.

### Visibility and position

- **Tap the number badge** to hide or show the channel. A hidden channel keeps its settings, but they are folded away. If the trigger was on this channel, it moves to a visible one.
- **The slider next to the badge** moves the zero line. Drag it to one end and release it to move on by half a screen. This reaches up to ±15 divisions.

### Coupling

- **DC** shows the complete signal.
- **AC** removes the constant part, for example to see ripple on a supply voltage.

A change is sent to the device at once; the picture may pause for a moment. Without a connection the app remembers the choice and sends it as soon as the device is back. All other settings on this page act on the display only.

If the device does not accept the change, the app shows **Coupling not set** with one of these messages:

| Message | What to do |
|---|---|
| The device rejected the settings. | App and device versions do not match. Update both. |
| The device could not apply the settings. | Press **AC** or **DC** again. If it fails again, restart the device. |
| The device could not switch the coupling. | Restart the device. |
| The device is not ready. Please restart it. | The device did not start up correctly. Restart it. |
| No answer from the device. The app keeps trying. | Check the WiFi connection. If the message comes back at every start, app and device versions do not match. |
| The device is busy. The app keeps trying. | Wait a few seconds. |
| Could not send the settings. The app keeps trying. | Check the WiFi connection. |

If the device refuses a change, the buttons go back to the coupling it accepted last.

### Volt/Div

Sets the vertical scale from 10 mV to 5 V per division.

- **`<` and `>`** step through 10, 20, 50, 100, 200, 500 mV, 1, 2 and 5 V.
- **The slider** allows finer steps.
- **Tap the value** to type it, for example `500mV` or `0,5 V`. A number without a unit is in volts.

Volt/Div refers to the voltage at the probe input.

## 8. Measure

Press **Measure** under the display. The control panel shows automatic measurements of one channel.

- **Source:** tap the channel badge to switch to the next visible channel.
- The values refer to the **visible part of the trace**. For frequency and period, at least two periods must be on screen.
- Voltages refer to the probe input, like Volt/Div.
- `—` means that the value cannot be measured, for example a frequency of a flat line.
- Measurements work in Y-T mode only.

| Measurement | Meaning |
|---|---|
| Vpp | Difference between maximum and minimum |
| Vpp avg | Mean Vpp of the last 32 captures, with one more digit. While it fills it shows the count, e.g. `(12/32)`. It starts again when you open the menu or change the source or Time/Div. |
| Max, Min | Highest and lowest value |
| Mean | Average value |
| RMS | Root mean square, including the constant part |
| Frequency, Period | Repetition of the signal, from the rising edges |
| Rise time, Fall time | Time from 10 % to 90 % of the range and back, averaged over all edges |
| +Width, −Width | Time above and below the middle level |
| Duty cycle | +Width divided by the period |

## 9. Cursor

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

## 10. Math

Press **Math** under the display. The math trace combines two channels and is drawn in pink.

- **Show math trace** switches the trace on or off. It stays on the display after you close the menu.
- **Badges:** source A on the left, source B on the right. Tap a badge to change its channel. A hidden channel can be a source too, e.g. to show only the difference of two probes.
- **A + B, A − B, A × B** choose the operation. The formula is shown between the badges.
- **Scale:** **<** and **>** change the scale in steps of 1-2-5. A sum or difference is in V/div, a product in V²/div.
- **Position** moves the zero line of the trace. It is marked with `M` on the left. **Center** puts it back in the middle. While the trace is off, the slider is grey with a thin pink outline.
- Voltages are at the probe input, like Volt/Div.
- The math trace is shown in Y-T mode only. Measure, cursors and the trigger work on channels, not on the math trace.

## 11. Calibration

Press **Calibration** under the display if a channel shows a known signal a little too high or too low. Each channel has one factor that corrects this. Leave it at ×1.000 if no correction is needed.

- **< and >** change the factor by 0.001. Tap the value to type it, e.g. `1.025` or `0,98`.
- **Reset** sets the factor back to ×1.000. The button is in the channel color while a correction is set.
- The factor ranges from ×0.500 to ×2.000.
- The factor acts on the display, the trigger, the cursors and the measurements.
- It is stored on the device, so it stays with it whichever computer or tablet connects. Without a connection the menu shows `—`.
- A new factor applies to samples received from then on. A stopped picture does not change.

### Calibrate a channel

1. Connect a generator with a known amplitude, e.g. a 1 kHz sine with 2 Vpp, to the channel.
2. Press **Calibration** and **Reset** for the channel.
3. Switch to **RUN** and adjust Time/Div so that several periods are visible.
4. Press **Measure** and wait until **Vpp avg** of the channel has 32 captures. Noise makes the single **Vpp** jump; the average holds still.
5. Calculate the factor: known amplitude divided by measured amplitude, e.g. 2.00 V / 1.95 V = 1.026.
6. Press **Calibration** and type the factor for the channel.
7. Check **Vpp avg** in the Measure menu again; it starts over when you open the menu.

## 12. Connection

Press **Connection** under the display to check the WiFi link. The counters are updated once per second.

| Counter | Meaning |
|---|---|
| Packets/s | Valid packets in the last second. It should stay about constant. |
| Lost | Packets that never arrived. A rising value means a weak WiFi connection. |
| Too slow | Packets dropped because the app could not keep up. |
| Late | Late or duplicate packets. |
| Invalid | Packets in an unknown format, for example from a device with another version. |
| Socket errors | Errors reported by the operating system. |

All counters except Packets/s count from the start of the app. `—` means that the app has not received anything yet.

## 13. Ask AI

Ask the scope assistant anything. Press **✦ Ask AI** under the display, type your question in the field at the bottom and press **Send** or Enter.

## 14. Typical measurements

### Watch a repeating signal

1. Set the coupling.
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
2. Switch to **RUN**.
3. Switch to **X-Y** and choose the X and Y channels.
4. Adjust Volt/Div and position of both channels.

## 15. Troubleshooting

| Problem | Solution |
|---|---|
| Border stays red | Check that the computer or tablet is connected to the `ohmscilloscope` network and that no other client is. On Windows, allow the app through the firewall. Only one program at a time can receive the data (UDP port 12345), so close other copies of the app and restart it. |
| **Invalid** keeps rising (Connection menu) | App and device versions do not match. |
| **Lost** keeps rising (Connection menu) | Move closer to the device or away from other WiFi networks. |
| **Too slow** keeps rising (Connection menu) | Close other programs. |
| Measurements show `—` | Show at least two periods for frequency and period. Check that the source channel is visible and the display is in Y-T mode. |
| Border is orange | Move the trigger level into the signal. Check trigger channel and edge. |
| No new picture in RUN | Slow time bases need up to 10 seconds. Otherwise reduce the holdoff. |
| Picture jumps although the border is green | The signal has several matching edges per period. Use **Holdoff**. |
| Flat line, or no line | Check that the channel is visible. Reduce Volt/Div and check the zero line marker. |
| Coupling changes nothing | Check the border: while it is red, the device does not get the change. Otherwise press **AC** or **DC** again. |
| Amplitudes are a few percent off | Calibrate the channel, see [Calibration](#11-calibration). |
| Calibration shows `—` | The device does not answer. Check the WiFi connection. |
