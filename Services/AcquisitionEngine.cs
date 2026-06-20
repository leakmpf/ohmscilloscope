using ohmscilloscope.Helpers;
using ohmscilloscope.Models;

namespace ohmscilloscope.Services;

/// <summary>
/// Three-phase acquisition state machine that mimics a digital oscilloscope's deep-memory buffer.
///
/// Phase 1 – PreFilling : fills the pre-trigger ring buffer (100 divs, max 5 s).
/// Phase 2 – Searching  : scans incoming samples for a trigger edge while collecting them
///                        into a search buffer (same size). If the search buffer fills up
///                        without a trigger → emits NoTriggerFound and rolls into next cycle.
/// Phase 3 – PostCapture: collects post-trigger samples (same buffer size); then emits
///                        TriggerFound and restarts.
///
/// FeedSamples() is always called on the main thread (via BeginInvokeOnMainThread in the
/// ViewModel), so no locking is needed.
/// </summary>
public class AcquisitionEngine
{
    private readonly int _channelCount;
    private int _sampleRateHz;
    private float _timeDivSeconds;
    private int _triggerChannelIndex;
    private float _triggerLevel;
    private ITriggerDetector _detector;

    // --- Computed buffer dimensions (recalculated on Reconfigure) ---
    private int _bufSize;             // pre / search / post buffer length (100 divs, capped at 5 s)

    // --- Buffers ---
    private float[][] _preBuffer   = [];  // circular ring buffer [ch][sample]
    private float[][] _searchBuffer = []; // linear fill [ch][sample]
    private float[][] _postBuffer  = [];  // linear fill [ch][sample]

    private int _preWritePos;   // next write index in ring (wraps at _bufSize)
    private int _preFillCount;  // samples written so far, capped at _bufSize
    private int _searchFillCount;
    private int _postFillCount;

    // Holds the last sample from each channel after each searching step
    // for cross-frame edge detection.
    private float[] _lastSearchSample = [];

    private AcquisitionPhase _phase;

    // Fractional sample offset computed at trigger time (see AcquisitionResult.TriggerSubSampleOffset).
    private float _triggerSubSampleOffset;

    public event Action<AcquisitionResult>? ResultReady;

    private enum AcquisitionPhase { PreFilling, Searching, PostCapture }

    public AcquisitionEngine(
        int channelCount,
        int sampleRateHz,
        float timeDivSeconds,
        int triggerChannelIndex,
        float triggerLevel,
        ITriggerDetector detector)
    {
        _channelCount        = channelCount;
        _sampleRateHz        = sampleRateHz;
        _timeDivSeconds      = timeDivSeconds;
        _triggerChannelIndex = triggerChannelIndex;
        _triggerLevel        = triggerLevel;
        _detector            = detector;

        ComputeBufferSizes();
        AllocateBuffers();
    }

    // -------------------------------------------------------------------------
    // Public API
    // -------------------------------------------------------------------------

    /// <summary>
    /// Applies new settings and resets the state machine.
    /// Called by the ViewModel at the START of a new acquisition cycle (after ResultReady fires).
    /// </summary>
    public void Reconfigure(
        float timeDivSeconds,
        int triggerChannelIndex,
        float triggerLevel,
        ITriggerDetector detector)
    {
        _timeDivSeconds      = timeDivSeconds;
        _triggerChannelIndex = triggerChannelIndex;
        _triggerLevel        = triggerLevel;
        _detector            = detector;

        ComputeBufferSizes();
        AllocateBuffers();
        ResetCounters();
    }

    /// <summary>Clears all buffers and returns to PreFilling phase.</summary>
    public void Reset()
    {
        ResetCounters();
        ClearBuffers();
    }

    /// <summary>
    /// Process the samples in one received frame.
    /// Must be called on the main thread.
    /// </summary>
    public void FeedSamples(ReceivedFrame frame)
    {
        if (frame.Samples.Length == 0)
            return;

        int sampleCount = frame.Samples[0].Length;
        if (sampleCount == 0)
            return;

        // Update sample rate if the frame reports a different value.
        if (frame.Rate > 0 && frame.Rate != _sampleRateHz)
        {
            _sampleRateHz = frame.Rate;
            ComputeBufferSizes();
            AllocateBuffers();
            ResetCounters();
        }

        int i = 0;
        while (i < sampleCount)
        {
            switch (_phase)
            {
                case AcquisitionPhase.PreFilling:
                    i = FeedPreFilling(frame, i, sampleCount);
                    break;
                case AcquisitionPhase.Searching:
                    i = FeedSearching(frame, i, sampleCount);
                    break;
                case AcquisitionPhase.PostCapture:
                    i = FeedPostCapture(frame, i, sampleCount);
                    break;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Phase handlers — each returns the next sample index to process
    // -------------------------------------------------------------------------

    private int FeedPreFilling(ReceivedFrame frame, int startIdx, int sampleCount)
    {
        for (int i = startIdx; i < sampleCount; i++)
        {
            for (int ch = 0; ch < _channelCount && ch < frame.Samples.Length; ch++)
                _preBuffer[ch][_preWritePos] = frame.Samples[ch][i];

            _preWritePos = (_preWritePos + 1) % _bufSize;
            if (_preFillCount < _bufSize)
                _preFillCount++;

            if (_preFillCount >= _bufSize)
            {
                // Pre-buffer is full → start searching
                _searchFillCount = 0;
                _lastSearchSample = new float[_channelCount];
                for (int ch = 0; ch < _channelCount && ch < frame.Samples.Length; ch++)
                    _lastSearchSample[ch] = frame.Samples[ch][i];

                _phase = AcquisitionPhase.Searching;
                return i + 1;
            }
        }
        return sampleCount;
    }

    private int FeedSearching(ReceivedFrame frame, int startIdx, int sampleCount)
    {
        int trigCh = Math.Clamp(_triggerChannelIndex, 0, _channelCount - 1);

        for (int i = startIdx; i < sampleCount; i++)
        {
            if (_searchFillCount >= _bufSize)
            {
                // Search buffer full — no trigger found this cycle.
                EmitNoTriggerResult();
                // Roll search buffer into pre-buffer and stay in Searching phase.
                RollSearchIntoPreBuffer();
                _searchFillCount = 0;
                // Continue processing remaining samples in Searching phase.
                continue;
            }

            float currentSample = frame.Samples.Length > trigCh ? frame.Samples[trigCh][i] : 0f;

            // Check for trigger edge: one-sample "previous" from _lastSearchSample.
            float prev = _lastSearchSample.Length > trigCh ? _lastSearchSample[trigCh] : currentSample;
            float[] prevArr     = [prev];
            float[] currentArr  = [currentSample];
            int edgeIdx = _detector.FindEdge(currentArr, prevArr, _triggerLevel);

            // Write current sample into search buffer for all channels.
            for (int ch = 0; ch < _channelCount && ch < frame.Samples.Length; ch++)
                _searchBuffer[ch][_searchFillCount] = frame.Samples[ch][i];

            // Update last-sample for next iteration's edge detection.
            for (int ch = 0; ch < _channelCount && ch < frame.Samples.Length; ch++)
                _lastSearchSample[ch] = frame.Samples[ch][i];

            _searchFillCount++;

            if (edgeIdx >= 0)
            {
                // Sub-sample interpolation: find the fractional position of the exact
                // threshold crossing within the (prev → currentSample) step.
                //   crossingFraction = |currentSample − level| / |currentSample − prev|
                // That fraction tells us how far (in samples) before TriggerPointIndex the
                // crossing actually occurred, so the renderer can shift the waveform right
                // by exactly that amount to place the crossing on the H-Pos line.
                float stepSize = MathF.Abs(currentSample - prev);
                _triggerSubSampleOffset = stepSize > 1e-9f
                    ? Math.Clamp(MathF.Abs(currentSample - _triggerLevel) / stepSize, 0f, 1f)
                    : 0f;

                // Trigger found. Transition to PostCapture.
                _postFillCount = 0;
                _phase = AcquisitionPhase.PostCapture;
                return i + 1;
            }
        }
        return sampleCount;
    }

    private int FeedPostCapture(ReceivedFrame frame, int startIdx, int sampleCount)
    {
        for (int i = startIdx; i < sampleCount; i++)
        {
            if (_postFillCount >= _bufSize)
            {
                // Post buffer is full — emit triggered result.
                EmitTriggeredResult();
                // Reset all buffers and restart from PreFilling.
                ResetCounters();
                ClearBuffers();
                _phase = AcquisitionPhase.PreFilling;
                return i; // Re-process this sample in PreFilling.
            }

            for (int ch = 0; ch < _channelCount && ch < frame.Samples.Length; ch++)
                _postBuffer[ch][_postFillCount] = frame.Samples[ch][i];

            _postFillCount++;
        }

        // Check if post buffer completed at the exact end of the frame.
        if (_postFillCount >= _bufSize)
        {
            EmitTriggeredResult();
            ResetCounters();
            ClearBuffers();
            _phase = AcquisitionPhase.PreFilling;
        }

        return sampleCount;
    }

    // -------------------------------------------------------------------------
    // Result builders
    // -------------------------------------------------------------------------

    private void EmitNoTriggerResult()
    {
        // Concatenate: full pre-buffer (chronological) + full search buffer = ~200 divs.
        var samples = new float[_channelCount][];
        for (int ch = 0; ch < _channelCount; ch++)
        {
            float[] pre    = ReadPreBufferChannel(ch, _bufSize);
            float[] search = new float[_searchFillCount];
            Array.Copy(_searchBuffer[ch], search, _searchFillCount);

            samples[ch] = new float[pre.Length + search.Length];
            Array.Copy(pre,    0, samples[ch], 0,           pre.Length);
            Array.Copy(search, 0, samples[ch], pre.Length,  search.Length);
        }

        ResultReady?.Invoke(new AcquisitionResult
        {
            State          = AcquisitionDisplayState.NoTriggerFound,
            DisplaySamples = samples,
            DisplayFromEnd = true
        });
    }

    private void EmitTriggeredResult()
    {
        // Layout: [pre-buffer (100 divs)] [search-buffer up to & including trigger] [post-buffer]
        //
        // The search-buffer samples were collected between the end of the pre-fill and the
        // trigger event. Omitting them would create a discontinuity at the trigger junction.
        //
        // _searchFillCount includes the trigger sample itself (written before transitioning).
        // Therefore the trigger sample sits at index (preCount + searchCount - 1).

        int preCount    = _preFillCount;    // = _bufSize (ring is always full when we reach here)
        int searchCount = _searchFillCount; // >= 1 (at least the trigger sample was written)

        var samples = new float[_channelCount][];
        for (int ch = 0; ch < _channelCount; ch++)
        {
            float[] pre    = ReadPreBufferChannel(ch, preCount);
            float[] search = new float[searchCount];
            Array.Copy(_searchBuffer[ch], 0, search, 0, searchCount);
            float[] post   = new float[_postFillCount];
            Array.Copy(_postBuffer[ch],   0, post,   0, _postFillCount);

            samples[ch] = new float[pre.Length + search.Length + post.Length];
            Array.Copy(pre,    0, samples[ch], 0,                          pre.Length);
            Array.Copy(search, 0, samples[ch], pre.Length,                 search.Length);
            Array.Copy(post,   0, samples[ch], pre.Length + search.Length, post.Length);
        }

        ResultReady?.Invoke(new AcquisitionResult
        {
            State                   = AcquisitionDisplayState.TriggerFound,
            DisplaySamples          = samples,
            DisplayFromEnd          = false,
            TriggerPointIndex       = preCount + searchCount - 1,  // exact trigger sample index
            TriggerSubSampleOffset  = _triggerSubSampleOffset
        });
    }

    // -------------------------------------------------------------------------
    // Ring buffer helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Reads the last <paramref name="count"/> samples from the pre-buffer ring
    /// in chronological (oldest → newest) order.
    /// </summary>
    private float[] ReadPreBufferChannel(int channelIdx, int count)
    {
        count = Math.Min(count, _preFillCount);
        var result = new float[count];
        if (count == 0)
            return result;

        // _preWritePos points to the NEXT write slot (= oldest slot when full).
        int start = (_preWritePos - count + _bufSize) % _bufSize;
        for (int i = 0; i < count; i++)
            result[i] = _preBuffer[channelIdx][(start + i) % _bufSize];

        return result;
    }

    /// <summary>
    /// Copies the search buffer into the pre-buffer so the next search phase
    /// has a filled pre-buffer without re-collecting 100 divs from scratch.
    /// </summary>
    private void RollSearchIntoPreBuffer()
    {
        int count = Math.Min(_searchFillCount, _bufSize);
        for (int ch = 0; ch < _channelCount; ch++)
        {
            for (int i = 0; i < count; i++)
                _preBuffer[ch][i] = _searchBuffer[ch][i];
        }
        _preWritePos  = count % _bufSize;
        _preFillCount = count;
    }

    // -------------------------------------------------------------------------
    // Allocation / sizing helpers
    // -------------------------------------------------------------------------

    private void ComputeBufferSizes()
    {
        int candidate  = (int)(100.0 * _timeDivSeconds * _sampleRateHz);
        int maxAllowed = 5 * (_sampleRateHz > 0 ? _sampleRateHz : 4096);

        _bufSize = Math.Max(128, Math.Min(candidate, maxAllowed));
    }

    private void AllocateBuffers()
    {
        _preBuffer    = new float[_channelCount][];
        _searchBuffer = new float[_channelCount][];
        _postBuffer   = new float[_channelCount][];

        for (int ch = 0; ch < _channelCount; ch++)
        {
            _preBuffer[ch]    = new float[_bufSize];
            _searchBuffer[ch] = new float[_bufSize];
            _postBuffer[ch]   = new float[_bufSize];
        }

        _lastSearchSample = new float[_channelCount];
    }

    private void ResetCounters()
    {
        _preWritePos     = 0;
        _preFillCount    = 0;
        _searchFillCount = 0;
        _postFillCount   = 0;
        _phase           = AcquisitionPhase.PreFilling;
        _lastSearchSample = new float[_channelCount];
    }

    private void ClearBuffers()
    {
        for (int ch = 0; ch < _channelCount; ch++)
        {
            Array.Clear(_preBuffer[ch]);
            Array.Clear(_searchBuffer[ch]);
            Array.Clear(_postBuffer[ch]);
        }
    }
}
