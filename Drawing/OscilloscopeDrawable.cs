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
    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.FillColor = AppRes.Color("OscDisplayBg");
        canvas.FillRectangle(dirtyRect);

        DrawGrid(canvas, dirtyRect);
        DrawTriggerLine(canvas, dirtyRect);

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

    private void DrawTriggerLine(ICanvas canvas, RectF rect)
    {
        var triggerColor = AppRes.Color("OscTrigger");
        float centerY = rect.Top + rect.Height / 2;
        float triggerY = centerY - (device.TriggerValue * display.TimebaseY * rect.Height / 6);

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
        float[] displayData = ApplyCoupling(samples);

        int triggerIdx = Math.Clamp(device.TriggerChannel, 0, data.ChannelCount - 1);
        int triggerOffset = FindTriggerOffset(data[triggerIdx]);

        canvas.StrokeColor = color;
        canvas.StrokeSize = 2;

        var path = new PathF();
        float centerY = rect.Top + rect.Height / 2;
        float channelOffset = display.ChannelOffset[channelIndex] * rect.Height / 6;

        int visibleSamples = (int)(samples.Length / display.TimebaseX);
        int startIndex = Math.Clamp(triggerOffset - visibleSamples / 2, 0,
            Math.Max(0, displayData.Length - visibleSamples));
        int endIndex = Math.Min(startIndex + visibleSamples, displayData.Length);

        for (int i = startIndex; i < endIndex; i++)
        {
            float t = (float)(i - startIndex) / (endIndex - startIndex);
            float x = rect.Left + t * rect.Width;
            float y = centerY - (displayData[i] * display.TimebaseY * rect.Height / 6) - channelOffset;
            y = Math.Clamp(y, rect.Top, rect.Bottom);

            if (i == startIndex)
                path.MoveTo(x, y);
            else
                path.LineTo(x, y);
        }

        canvas.DrawPath(path);
    }

    private float[] ApplyCoupling(float[] samples)
    {
        if (device.Coupling == CouplingMode.DC || samples.Length == 0)
            return samples;

        float mean = 0;
        for (int i = 0; i < samples.Length; i++)
            mean += samples[i];
        mean /= samples.Length;

        var acData = new float[samples.Length];
        for (int i = 0; i < samples.Length; i++)
            acData[i] = samples[i] - mean;

        return acData;
    }

    private int FindTriggerOffset(float[] samples)
    {
        if (samples.Length < 2)
            return 0;

        float[] triggerData = ApplyCoupling(samples);

        for (int i = 1; i < triggerData.Length; i++)
        {
            if (triggerData[i - 1] <= device.TriggerValue && triggerData[i] > device.TriggerValue)
                return i;
        }

        return 0;
    }
}
