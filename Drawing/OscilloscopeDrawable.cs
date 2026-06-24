using ohmscilloscope.Helpers;
using ohmscilloscope.Models;
using ohmscilloscope.ViewModels;

namespace ohmscilloscope.Drawing;

/// <summary>
/// Renders the oscilloscope display.
/// Reads all state from the supplied models — owns no state itself.
/// </summary>
public class OscilloscopeDrawable(
    ChannelData data,
    DeviceSettings device,
    DisplaySettings display,
    string[] channelColorKeys) : IDrawable
{
    /// <summary>ADS7853 internal reference voltage in volts. Normalised sample ±1.0 = ±VRef.</summary>
    private const float VRef = 2.5f;

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.FillColor = AppRes.Color("OscDisplayBg");
        canvas.FillRectangle(dirtyRect);

        if (display.Mode == DisplayMode.XY)
        {
            DrawXYGrid(canvas, dirtyRect);
            DrawXYTrace(canvas, dirtyRect);
            return;
        }

        DrawGrid(canvas, dirtyRect);
        DrawTriggerLine(canvas, dirtyRect);
        DrawTriggerPositionMarker(canvas, dirtyRect);

        for (int i = 0; i < data.ChannelCount; i++)
        {
            if (display.ChannelVisible[i] && data[i].Length > 0)
                DrawChannel(canvas, dirtyRect, data[i], AppRes.Color(channelColorKeys[i]), i);
        }
    }

    private void DrawGrid(ICanvas canvas, RectF rect)
    {
        canvas.StrokeColor = AppRes.Color("OscGridLine");
        canvas.StrokeSize = 1;

        for (int i = 0; i <= 10; i++)
        {
            float x = rect.Left + (rect.Width / 10) * i;
            canvas.DrawLine(x, rect.Top, x, rect.Bottom);
        }

        for (int i = 0; i <= 10; i++)
        {
            float y = rect.Top + (rect.Height / 10) * i;
            canvas.DrawLine(rect.Left, y, rect.Right, y);
        }

        canvas.StrokeColor = AppRes.Color("OscGridCenter");
        canvas.StrokeSize = 2;
        float centerY = rect.Top + rect.Height / 2;
        float centerX = rect.Left + rect.Width / 2;
        canvas.DrawLine(rect.Left, centerY, rect.Right, centerY);
        canvas.DrawLine(centerX, rect.Top, centerX, rect.Bottom);
    }

    /// <summary>
    /// XY-mode graticule: dots at every grid intersection plus an emphasized
    /// center cross marking the X (horizontal) and Y (vertical) zero axes.
    /// </summary>
    private void DrawXYGrid(ICanvas canvas, RectF rect)
    {
        canvas.FillColor = AppRes.Color("OscXYGridDot");
        const float dotRadius = 1.2f;
        for (int col = 0; col <= 10; col++)
        {
            float x = rect.Left + (rect.Width / 10) * col;
            for (int row = 0; row <= 10; row++)
            {
                float y = rect.Top + (rect.Height / 10) * row;
                canvas.FillCircle(x, y, dotRadius);
            }
        }

        canvas.StrokeColor = AppRes.Color("OscXYGridCenter");
        canvas.StrokeSize = 2;
        float centerY = rect.Top + rect.Height / 2;
        float centerX = rect.Left + rect.Width / 2;
        canvas.DrawLine(rect.Left, centerY, rect.Right, centerY);
        canvas.DrawLine(centerX, rect.Top, centerX, rect.Bottom);

        // Axis labels (mirrors the "T" trigger label style).
        canvas.FontColor = AppRes.Color("OscXYGridCenter");
        canvas.FontSize = 10;
        canvas.DrawString("X", rect.Right - 15, centerY + 12, 14, 14,
            HorizontalAlignment.Center, VerticalAlignment.Center);
        canvas.DrawString("Y", centerX + 12, rect.Top + 8, 14, 14,
            HorizontalAlignment.Center, VerticalAlignment.Center);
    }

    /// <summary>
    /// Plots the selected X channel against the selected Y channel, sample-by-sample
    /// (classic XY / Lissajous trace). Reuses the YT volt-scale/offset conventions.
    /// </summary>
    private void DrawXYTrace(ICanvas canvas, RectF rect)
    {
        int xCh = Math.Clamp(display.XChannel, 0, data.ChannelCount - 1);
        int yCh = Math.Clamp(display.YChannel, 0, data.ChannelCount - 1);

        float[] xs = data[xCh];
        float[] ys = data[yCh];
        int count = Math.Min(xs.Length, ys.Length);
        if (count == 0)
            return;

        float centerX = rect.Left + rect.Width / 2;
        float centerY = rect.Top + rect.Height / 2;

        // pixel_offset = sample × VRef [V] / voltDiv [V/div] × (size [px] / 10 [div])
        float voltScaleX = VRef / display.ChannelVoltScale[xCh];
        float voltScaleY = VRef / display.ChannelVoltScale[yCh];
        float offsetX = display.ChannelOffset[xCh] * rect.Width / 6;
        float offsetY = display.ChannelOffset[yCh] * rect.Height / 6;

        var path = new PathF();
        for (int i = 0; i < count; i++)
        {
            float x = centerX + (xs[i] * voltScaleX * rect.Width / 10f) + offsetX;
            float y = centerY - (ys[i] * voltScaleY * rect.Height / 10f) - offsetY;
            x = Math.Clamp(x, rect.Left, rect.Right);
            y = Math.Clamp(y, rect.Top, rect.Bottom);

            if (i == 0)
                path.MoveTo(x, y);
            else
                path.LineTo(x, y);
        }

        canvas.StrokeColor = AppRes.Color("OscXYTrace");
        canvas.StrokeSize = 2;
        canvas.DrawPath(path);
    }

    private void DrawTriggerLine(ICanvas canvas, RectF rect)
    {
        var triggerColor = AppRes.Color("OscTrigger");
        float centerY = rect.Top + rect.Height / 2;

        // Get the offset of the trigger channel
        int triggerChannelIndex = Math.Clamp(device.TriggerChannel, 0, data.ChannelCount - 1);
        float channelOffset = display.ChannelOffset[triggerChannelIndex] * rect.Height / 6;

        // TriggerValue is in normalised ADC units (same scale as samples: ±1.0 = ±VRef).
        // pixel_offset = triggerValue × VRef [V] / voltDiv [V/div] × (height [px] / 10 [div])
        float triggerVoltScale = VRef / display.ChannelVoltScale[triggerChannelIndex];
        float triggerY = centerY - (device.TriggerValue * triggerVoltScale * rect.Height / 10f) - channelOffset;

        canvas.StrokeColor = triggerColor;
        canvas.StrokeSize = 1;
        canvas.StrokeDashPattern = [6, 4];
        canvas.DrawLine(rect.Left, triggerY, rect.Right, triggerY);
        canvas.StrokeDashPattern = null;

        canvas.FontColor = triggerColor;
        canvas.FontSize = 10;
        canvas.DrawString("T", rect.Right - 15, triggerY - 12, 14, 14,
            HorizontalAlignment.Center, VerticalAlignment.Center);
    }

    private void DrawChannel(ICanvas canvas, RectF rect, float[] samples, Color color, int channelIndex)
    {
        canvas.StrokeColor = color;
        canvas.StrokeSize = 2;

        var path = new PathF();
        float centerY = rect.Top + rect.Height / 2;
        float channelOffset = display.ChannelOffset[channelIndex] * rect.Height / 6;

        int rate = data.RateHz > 0 ? data.RateHz : 4096;
        int visibleSamples = (int)(10.0 * display.TimeDivSeconds * rate);
        visibleSamples = Math.Clamp(visibleSamples, 1, samples.Length);

        int startIndex;
        if (display.DisplayFromEnd)
        {
            // No-trigger: show most recent data, anchored at right edge.
            startIndex = samples.Length - visibleSamples;
        }
        else
        {
            // Triggered: position the window so the trigger sits at TriggerHorizPosition.
            int preTriggerView = (int)(display.TriggerHorizPosition * visibleSamples);
            startIndex = display.TriggerPointIndex - preTriggerView;
            startIndex = Math.Clamp(startIndex, 0, Math.Max(0, samples.Length - visibleSamples));
        }

        // pixel_offset = sample × VRef [V] / voltDiv [V/div] × (height [px] / 10 [div])
        float voltScale = VRef / display.ChannelVoltScale[channelIndex];

        // In triggered mode, shift the waveform right by the sub-sample offset so the
        // interpolated threshold crossing lands exactly on the H-Pos grid line rather than
        // the first discrete sample above the trigger level (which is always slightly positive).
        float subSampleShift = display.DisplayFromEnd ? 0f : display.TriggerSubSampleOffset;

        int endIndex = startIndex + visibleSamples;
        for (int i = startIndex; i < endIndex; i++)
        {
            float t = (float)(i - startIndex + subSampleShift) / (visibleSamples > 1 ? visibleSamples - 1 : 1);
            float x = rect.Left + t * rect.Width;
            float y = centerY - (samples[i] * voltScale * rect.Height / 10f) - channelOffset;
            y = Math.Clamp(y, rect.Top, rect.Bottom);

            if (i == startIndex)
                path.MoveTo(x, y);
            else
                path.LineTo(x, y);
        }

        canvas.DrawPath(path);
    }

    private void DrawTriggerPositionMarker(ICanvas canvas, RectF rect)
    {
        float x = rect.Left + display.TriggerHorizPosition * rect.Width;
        const float w = 6f;  // half-width of the triangle base
        const float h = 9f;  // height of the triangle

        // Downward-pointing filled triangle sitting on the top edge of the display
        var path = new PathF();
        path.MoveTo(x - w, rect.Top);
        path.LineTo(x + w, rect.Top);
        path.LineTo(x,     rect.Top + h);
        path.Close();

        canvas.FillColor = AppRes.Color("OscTrigger");
        canvas.FillPath(path);
    }
}
