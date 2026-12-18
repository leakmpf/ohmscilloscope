using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.Drawing;

/// <summary>
/// Renders the oscilloscope display.
/// Reads all state from the supplied models — owns no state itself (only a scratch buffer).
/// Colors are resolved once at construction to avoid per-frame dictionary lookups.
/// </summary>
public class OscilloscopeDrawable : IDrawable
{
    /// <summary>ADS7853 internal reference voltage in volts. Normalised sample ±1.0 = ±VRef at the input.</summary>
    private const float VRef = ChannelData.ReferenceVolts;

    private readonly ChannelData     _data;
    private readonly DisplaySettings _display;

    // Colors resolved once at construction.
    private readonly Color   _bgColor;
    private readonly Color   _gridLineColor;
    private readonly Color   _gridCenterColor;
    private readonly Color   _xyGridDotColor;
    private readonly Color   _xyGridCenterColor;
    private readonly Color   _xyTraceColor;
    private readonly Color   _triggerColor;
    private readonly Color   _cursorColor;
    private readonly Color   _mathColor;
    private readonly Color[] _channelColors;

    /// <summary>Upper limit for the XY trace; the path gets too slow to draw beyond this.</summary>
    private const int MaxXYPoints = 8000;

    /// <summary>Grid divisions across the display, in both directions.</summary>
    private const int GridDivisions = DisplaySettings.GridDivisions;

    // Triangle markers (trigger position, zero lines): half the base width and the length.
    private const float MarkerHalfWidth = 6f;
    private const float MarkerLength    = 9f;

    // Cursor labels: X labels at the bottom (the trigger marker is at the top), Y labels left
    // of the "T" of the trigger line.
    private const float CursorLabelWidth  = 20f;
    private const float CursorLabelHeight = 14f;
    private const float CursorLabelInset  = 40f;

    /// <summary>Label of the math trace's zero line marker.</summary>
    private const string MathLabel = "M";

    // Labels of the channels' zero line markers, built once instead of per frame.
    private readonly string[] _channelLabels;

    // Scratch buffer for the decimated trace, reused between frames.
    private int[] _selectedIndices = [];

    public OscilloscopeDrawable(ChannelData data, DisplaySettings display)
    {
        _data    = data;
        _display = display;

        _bgColor           = AppRes.Color("OscDisplayBg");
        _gridLineColor     = AppRes.Color("OscGridLine");
        _gridCenterColor   = AppRes.Color("OscGridCenter");
        _xyGridDotColor    = AppRes.Color("OscXYGridDot");
        _xyGridCenterColor = AppRes.Color("OscXYGridCenter");
        _xyTraceColor      = AppRes.Color("OscXYTrace");
        _triggerColor      = AppRes.Color("OscTrigger");
        _cursorColor       = AppRes.Color("OscCursor");
        _mathColor         = AppRes.Color("OscMath");
        _channelColors     = Enumerable.Range(0, data.ChannelCount).Select(AppRes.ChannelColor).ToArray();
        _channelLabels     = Enumerable.Range(1, data.ChannelCount).Select(number => number.ToString()).ToArray();
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.FillColor = _bgColor;
        canvas.FillRectangle(dirtyRect);

        if (_display.Mode == DisplayMode.XY)
        {
            DrawXYGrid(canvas, dirtyRect);
            DrawXYTrace(canvas, dirtyRect);
            return;
        }

        DrawGrid(canvas, dirtyRect);
        DrawTriggerLine(canvas, dirtyRect);
        DrawTriggerPositionMarker(canvas, dirtyRect);

        for (int i = 0; i < _data.ChannelCount; i++)
        {
            // pixel_offset = sample × VRef [V] / voltDiv [V/div] × (height [px] / 10 [div])
            if (_display.ChannelVisible[i] && _data[i].Length > 0)
                DrawTrace(canvas, dirtyRect, _data[i], _channelColors[i],
                          VRef / _display.ChannelVoltScale[i], _display.ChannelOffset[i]);
        }

        // Math samples are already in volts (or V²): only the math scale applies.
        if (_display.ShowMath && _data.MathSamples.Length > 0)
            DrawTrace(canvas, dirtyRect, _data.MathSamples, _mathColor,
                      1f / _display.MathUnitsPerDiv, _display.MathOffsetDiv);

        DrawCursors(canvas, dirtyRect);
        DrawZeroMarkers(canvas, dirtyRect);
    }

    private void DrawGrid(ICanvas canvas, RectF rect)
    {
        canvas.StrokeColor = _gridLineColor;
        canvas.StrokeSize = 1;

        for (int i = 0; i <= GridDivisions; i++)
        {
            float x = rect.Left + (rect.Width / GridDivisions) * i;
            canvas.DrawLine(x, rect.Top, x, rect.Bottom);
        }

        for (int i = 0; i <= GridDivisions; i++)
        {
            float y = rect.Top + (rect.Height / GridDivisions) * i;
            canvas.DrawLine(rect.Left, y, rect.Right, y);
        }

        canvas.StrokeColor = _gridCenterColor;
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
        canvas.FillColor = _xyGridDotColor;
        const float dotRadius = 1.2f;
        for (int col = 0; col <= GridDivisions; col++)
        {
            float x = rect.Left + (rect.Width / GridDivisions) * col;
            for (int row = 0; row <= GridDivisions; row++)
            {
                float y = rect.Top + (rect.Height / GridDivisions) * row;
                canvas.FillCircle(x, y, dotRadius);
            }
        }

        canvas.StrokeColor = _xyGridCenterColor;
        canvas.StrokeSize = 2;
        float centerY = rect.Top + rect.Height / 2;
        float centerX = rect.Left + rect.Width / 2;
        canvas.DrawLine(rect.Left, centerY, rect.Right, centerY);
        canvas.DrawLine(centerX, rect.Top, centerX, rect.Bottom);

        // Axis labels (mirrors the "T" trigger label style).
        canvas.FontColor = _xyGridCenterColor;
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
        int xCh = Math.Clamp(_display.XChannel, 0, _data.ChannelCount - 1);
        int yCh = Math.Clamp(_display.YChannel, 0, _data.ChannelCount - 1);

        float[] xs = _data[xCh];
        float[] ys = _data[yCh];
        int count = Math.Min(xs.Length, ys.Length);
        if (count == 0)
            return;

        float centerX = rect.Left + rect.Width / 2;
        float centerY = rect.Top + rect.Height / 2;

        // pixel_offset = sample × VRef [V] / voltDiv [V/div] × (size [px] / 10 [div])
        float voltScaleX = VRef / _display.ChannelVoltScale[xCh];
        float voltScaleY = VRef / _display.ChannelVoltScale[yCh];
        float offsetX = OffsetPixels(xCh, rect.Width);
        float offsetY = OffsetPixels(yCh, rect.Height);

        // Newest sample first. Samples that move less than one unit on screen are skipped, so
        // slow signals still show a long stretch of the buffer; fast ones stop at the limit.
        var   path   = new PathF();
        int   points = 0;
        float lastX  = 0f, lastY = 0f;
        for (int i = count - 1; i >= 0 && points < MaxXYPoints; i--)
        {
            float x = centerX + (xs[i] * voltScaleX * rect.Width / GridDivisions) + offsetX;
            float y = centerY - (ys[i] * voltScaleY * rect.Height / GridDivisions) - offsetY;
            x = Math.Clamp(x, rect.Left, rect.Right);
            y = Math.Clamp(y, rect.Top, rect.Bottom);

            if (points == 0)
            {
                path.MoveTo(x, y);
            }
            else
            {
                float dx = x - lastX, dy = y - lastY;
                if (dx * dx + dy * dy < 1f)
                    continue;
                path.LineTo(x, y);
            }

            lastX = x;
            lastY = y;
            points++;
        }

        canvas.StrokeColor = _xyTraceColor;
        canvas.StrokeSize = 2;
        canvas.DrawPath(path);
    }

    private void DrawTriggerLine(ICanvas canvas, RectF rect)
    {
        float centerY = rect.Top + rect.Height / 2;

        int triggerChannelIndex = Math.Clamp(_display.TriggerChannel, 0, _data.ChannelCount - 1);
        float channelOffset = OffsetPixels(triggerChannelIndex, rect.Height);

        // TriggerLevel is in normalised units (same scale as samples: ±1.0 = ±VRef at the input).
        // pixel_offset = triggerLevel × VRef [V] / voltDiv [V/div] × (height [px] / 10 [div])
        float triggerVoltScale = VRef / _display.ChannelVoltScale[triggerChannelIndex];
        float triggerY = centerY - (_display.TriggerLevel * triggerVoltScale * rect.Height / GridDivisions) - channelOffset;

        canvas.StrokeColor = _triggerColor;
        canvas.StrokeSize = 1;
        canvas.StrokeDashPattern = [6, 4];
        canvas.DrawLine(rect.Left, triggerY, rect.Right, triggerY);
        canvas.StrokeDashPattern = null;

        canvas.FontColor = _triggerColor;
        canvas.FontSize = 10;
        canvas.DrawString("T", rect.Right - 15, triggerY - 12, 14, 14,
            HorizontalAlignment.Center, VerticalAlignment.Center);
    }

    /// <summary>Draws one Y-T trace.</summary>
    /// <param name="divPerUnit">Divisions per sample unit, i.e. the vertical scale.</param>
    /// <param name="offsetDiv">Position of the trace's zero line in divisions from the center.</param>
    private void DrawTrace(ICanvas canvas, RectF rect, float[] samples, Color color,
                           float divPerUnit, float offsetDiv)
    {
        int rate = _data.RateHz;
        if (rate <= 0)
            return;

        canvas.StrokeColor = color;
        canvas.StrokeSize = 2;

        var path = new PathF();
        float centerY       = rect.Top + rect.Height / 2;
        float offsetPx      = offsetDiv * rect.Height / GridDivisions;
        float pixelsPerUnit = divPerUnit * rect.Height / GridDivisions;

        // The same window the measurements use.
        var (startIndex, visibleSamples) = DisplayWindow.Visible(samples.Length, rate, _display);

        // In triggered mode, shift the waveform right by the sub-sample offset so the
        // interpolated threshold crossing lands exactly on the H-Pos grid line rather than
        // the first discrete sample above the trigger level (which is always slightly positive).
        float subSampleShift = _display.DisplayFromEnd ? 0f : _display.TriggerSubSampleOffset;

        // More than 2 samples per column: draw only the minimum and maximum of each column.
        int  columns  = Math.Max(1, (int)MathF.Ceiling(rect.Width));
        bool decimate = visibleSamples > 2 * columns;
        int  points   = visibleSamples;
        if (decimate)
        {
            if (_selectedIndices.Length < 2 * columns)
                _selectedIndices = new int[2 * columns];
            points = TraceDecimator.SelectMinMax(
                samples.AsSpan(startIndex, visibleSamples), columns, _selectedIndices);
        }

        for (int p = 0; p < points; p++)
        {
            int   i = decimate ? _selectedIndices[p] : p;   // relative to startIndex
            float t = (i + subSampleShift) / (visibleSamples > 1 ? visibleSamples - 1 : 1);
            float x = rect.Left + t * rect.Width;
            float y = centerY - samples[startIndex + i] * pixelsPerUnit - offsetPx;
            y = Math.Clamp(y, rect.Top, rect.Bottom);

            if (p == 0)
                path.MoveTo(x, y);
            else
                path.LineTo(x, y);
        }

        canvas.DrawPath(path);
    }

    private void DrawTriggerPositionMarker(ICanvas canvas, RectF rect)
    {
        float x = rect.Left + _display.TriggerHorizPosition * rect.Width;

        // Downward-pointing filled triangle sitting on the top edge of the display
        var path = new PathF();
        path.MoveTo(x - MarkerHalfWidth, rect.Top);
        path.LineTo(x + MarkerHalfWidth, rect.Top);
        path.LineTo(x,                   rect.Top + MarkerLength);
        path.Close();

        canvas.FillColor = _triggerColor;
        canvas.FillPath(path);
    }

    /// <summary>
    /// The cursor lines that are switched on: X cursors are vertical (time),
    /// Y cursors horizontal (voltage). Dashed, so the trace below stays readable.
    /// </summary>
    private void DrawCursors(ICanvas canvas, RectF rect)
    {
        if (!_display.ShowCursorX1 && !_display.ShowCursorX2 && !_display.ShowCursorY1 && !_display.ShowCursorY2)
            return;

        canvas.StrokeColor       = _cursorColor;
        canvas.StrokeSize        = 1;
        canvas.StrokeDashPattern = [4, 3];
        canvas.FontColor         = _cursorColor;
        canvas.FontSize          = 10;

        if (_display.ShowCursorX1)
            DrawCursorX(canvas, rect, _display.CursorX1Div, "X1");
        if (_display.ShowCursorX2)
            DrawCursorX(canvas, rect, _display.CursorX2Div, "X2");
        if (_display.ShowCursorY1)
            DrawCursorY(canvas, rect, _display.CursorY1Div, "Y1");
        if (_display.ShowCursorY2)
            DrawCursorY(canvas, rect, _display.CursorY2Div, "Y2");

        canvas.StrokeDashPattern = null;
    }

    private static void DrawCursorX(ICanvas canvas, RectF rect, float positionDiv, string label)
    {
        float x = rect.Left + positionDiv * rect.Width / GridDivisions;
        canvas.DrawLine(x, rect.Top, x, rect.Bottom);
        canvas.DrawString(label, x + 2, rect.Bottom - CursorLabelHeight, CursorLabelWidth, CursorLabelHeight,
            HorizontalAlignment.Left, VerticalAlignment.Center);
    }

    private static void DrawCursorY(ICanvas canvas, RectF rect, float positionDiv, string label)
    {
        float y = rect.Top + rect.Height / 2 - positionDiv * rect.Height / GridDivisions;
        canvas.DrawLine(rect.Left, y, rect.Right, y);
        canvas.DrawString(label, rect.Right - CursorLabelInset, y - CursorLabelHeight, CursorLabelWidth, CursorLabelHeight,
            HorizontalAlignment.Left, VerticalAlignment.Center);
    }

    /// <summary>
    /// Marks each visible channel's zero line at the left edge with a triangle and the channel number,
    /// and the math trace's with "M". A zero line above or below the display shows as an arrow at that edge.
    /// </summary>
    private void DrawZeroMarkers(ICanvas canvas, RectF rect)
    {
        Span<float> placedY = stackalloc float[_data.ChannelCount + 1];
        int placed = 0;

        canvas.FontSize = 10;
        for (int channelIndex = 0; channelIndex < _data.ChannelCount; channelIndex++)
        {
            if (_display.ChannelVisible[channelIndex])
                DrawZeroMarker(canvas, rect, _display.ChannelOffset[channelIndex], _channelColors[channelIndex],
                               _channelLabels[channelIndex], placedY, ref placed);
        }

        if (_display.ShowMath)
            DrawZeroMarker(canvas, rect, _display.MathOffsetDiv, _mathColor, MathLabel, placedY, ref placed);
    }

    /// <summary>One zero line marker. Markers at about the same height sit side by side.</summary>
    /// <param name="placedY">Heights of the markers drawn so far; this one is added.</param>
    private static void DrawZeroMarker(ICanvas canvas, RectF rect, float offsetDiv, Color color, string label,
                                       Span<float> placedY, ref int placed)
    {
        const float slotWidth = 2 * MarkerHalfWidth + 12f;   // marker plus label
        float halfLength = MarkerLength / 2;
        float centerY    = rect.Top + rect.Height / 2;

        float zeroY   = centerY - offsetDiv * rect.Height / GridDivisions;
        bool  isAbove = zeroY < rect.Top;
        bool  isBelow = zeroY > rect.Bottom;
        float y = isAbove ? rect.Top + halfLength
                : isBelow ? rect.Bottom - halfLength
                : zeroY;

        // Markers at about the same height sit side by side, so every label stays readable.
        float left = rect.Left;
        for (int other = 0; other < placed; other++)
        {
            if (MathF.Abs(placedY[other] - y) < 2 * MarkerHalfWidth)
                left += slotWidth;
        }
        placedY[placed++] = y;

        var path = new PathF();
        if (isAbove)        // arrow up at the top edge
        {
            path.MoveTo(left + MarkerHalfWidth,     y - halfLength);
            path.LineTo(left + 2 * MarkerHalfWidth, y + halfLength);
            path.LineTo(left,                       y + halfLength);
        }
        else if (isBelow)   // arrow down at the bottom edge
        {
            path.MoveTo(left,                       y - halfLength);
            path.LineTo(left + 2 * MarkerHalfWidth, y - halfLength);
            path.LineTo(left + MarkerHalfWidth,     y + halfLength);
        }
        else                // pointing right at the zero line
        {
            path.MoveTo(left,                y - MarkerHalfWidth);
            path.LineTo(left + MarkerLength, y);
            path.LineTo(left,                y + MarkerHalfWidth);
        }
        path.Close();

        canvas.FillColor = color;
        canvas.FillPath(path);

        canvas.FontColor = color;
        canvas.DrawString(label, left + 2 * MarkerHalfWidth, y - 7, 12, 14,
            HorizontalAlignment.Center, VerticalAlignment.Center);
    }

    /// <summary>A channel's position offset (in divisions) in pixels, for a display side of this size.</summary>
    private float OffsetPixels(int channelIndex, float size) =>
        _display.ChannelOffset[channelIndex] * size / GridDivisions;
}
