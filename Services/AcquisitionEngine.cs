using ohmscilloscope.Models;

namespace ohmscilloscope.Services;

/// <summary>Immutable snapshot of the settings one acquisition cycle runs with.</summary>
/// <param name="HoldoffSeconds">Minimum time between two trigger events; 0 = off.</param>
public sealed record AcquisitionSettings(
    float TimeDivSeconds,
    int TriggerChannelIndex,
    float TriggerLevel,
    ITriggerDetector Detector,
    float HoldoffSeconds = 0f);

/// <summary>
/// Three-phase acquisition state machine that mimics a digital oscilloscope's deep-memory buffer.
///
/// Phase 1 – PreFilling : fills the pre-trigger buffer (100 divs, max 5 s).
/// Phase 2 – Searching  : scans incoming samples for a trigger edge while collecting them
///                        into a search buffer (same size). If the search buffer fills up
///                        without a trigger → emits NoTriggerFound and rolls into next cycle.
/// Phase 3 – PostCapture: collects post-trigger samples (same buffer size); then emits
///                        TriggerFound and restarts.
///
/// Holdoff: after a trigger event, every edge within the holdoff time is ignored. Like the
/// trigger unit of a real oscilloscope, this runs on the whole stream, also while a capture
/// is filling its buffers: each edge after the holdoff is a trigger event and starts the next
/// holdoff, and a capture uses the first event once its pre-buffer is full. With a holdoff of
/// one repeat length of the signal, every capture starts at the same point of the signal,
/// although a capture takes much longer than the holdoff.
///
/// Threading: FeedSamples() runs on the UDP process task (one thread at a time) and raises
/// ResultReady there. Configure() and RequestReset() may be called from any thread; they only
/// leave a request that the feeding thread picks up.
/// </summary>
public class AcquisitionEngine
{
    private readonly int _channelCount;
    private int _sampleRateHz;        // reported by the frames, 0 until the first one
    private float _timeDivSeconds;
    private int _triggerChannelIndex;
    private float _triggerLevel;
    private ITriggerDetector _detector;
    private float _holdoffSeconds;

    // --- Holdoff, in absolute sample positions of the received stream ---
    private long _holdoffSamples;
    private long _streamPos;                     // position of sample 0 of the current frame
    private long _lastTriggerEventPos = -1;      // -1 = no trigger event since the last gap

    // Last sample of each channel from the previous frame, for edges across frame boundaries.
    private readonly float[] _lastSamples;
    private bool _hasLastSamples;

    // Position of search buffer index 0, to tell whether the trigger was armed for all of it.
    private long _searchStartPos;

    // --- Requests from other threads ---
    private AcquisitionSettings? _pendingSettings;
    private int _resetRequested;

    // --- Computed buffer dimensions ---
    private int _bufSize;             // pre / search / post buffer length (100 divs, capped at 5 s)

    // --- Buffers, all filled linearly [ch][sample] ---
    private float[][] _preBuffer    = [];
    private float[][] _searchBuffer = [];
    private float[][] _postBuffer   = [];

    private int _preFillCount;
    private int _searchFillCount;
    private int _postFillCount;

    private AcquisitionPhase _phase;

    // Fractional sample offset computed at trigger time (see AcquisitionResult.TriggerSubSampleOffset).
    private float _triggerSubSampleOffset;

    /// <summary>Raised on the feeding thread. The result owns its arrays.</summary>
    public event Action<AcquisitionResult>? ResultReady;

    /// <summary>
    /// Asked before a result is built. Returning false skips the copy for this cycle,
    /// e.g. while the UI has not shown the previous result yet.
    /// </summary>
    public Func<bool>? ShouldBuildResult { get; set; }

    private enum AcquisitionPhase { PreFilling, Searching, PostCapture }

    /// <summary>The frames bring the sample rate, so the buffers get their size with the first one.</summary>
    public AcquisitionEngine(int channelCount, AcquisitionSettings settings)
    {
        _channelCount        = channelCount;
        _timeDivSeconds      = settings.TimeDivSeconds;
        _triggerChannelIndex = Math.Clamp(settings.TriggerChannelIndex, 0, channelCount - 1);
        _triggerLevel        = settings.TriggerLevel;
        _detector            = settings.Detector;
        _holdoffSeconds      = Math.Max(0f, settings.HoldoffSeconds);
        _lastSamples         = new float[channelCount];

        _holdoffSamples = ComputeHoldoffSamples();
        _bufSize = ComputeBufferSize();
        AllocateBuffers();
    }

    // -------------------------------------------------------------------------
    // Public API
    // -------------------------------------------------------------------------

    /// <summary>Hands over new settings; they apply at the start of the next cycle.</summary>
    public void Configure(AcquisitionSettings settings) =>
        Interlocked.Exchange(ref _pendingSettings, settings);

    /// <summary>Discards the running capture before the next samples are processed.</summary>
    public void RequestReset() => Interlocked.Exchange(ref _resetRequested, 1);

    /// <summary>Processes the samples of one received frame.</summary>
    public void FeedSamples(ReceivedFrame frame)
    {
        // A capture must never span a gap in the sample stream.
        bool resetRequested = Interlocked.Exchange(ref _resetRequested, 0) != 0;
        if (resetRequested || frame.Discontinuity)
        {
            StartNewCycle();
            // Positions before the gap no longer line up with the signal: lock on again.
            _lastTriggerEventPos = -1;
            _hasLastSamples      = false;
        }

        int sampleCount = frame.Count;
        if (sampleCount == 0 || frame.Samples.Length < _channelCount)
            return;

        // Update sample rate if the frame reports a different value.
        if (frame.Rate > 0 && frame.Rate != _sampleRateHz)
        {
            _sampleRateHz   = frame.Rate;
            _holdoffSamples = ComputeHoldoffSamples();
            ResizeBuffersIfNeeded();
            StartNewCycle();
        }

        int i = 0;
        while (i < sampleCount)
        {
            i = _phase switch
            {
                AcquisitionPhase.PreFilling => FeedPreFilling(frame, i, sampleCount),
                AcquisitionPhase.Searching  => FeedSearching(frame, i, sampleCount),
                _                           => FeedPostCapture(frame, i, sampleCount),
            };
        }

        for (int ch = 0; ch < _channelCount; ch++)
            _lastSamples[ch] = frame.Samples[ch][sampleCount - 1];
        _hasLastSamples = true;
        _streamPos += sampleCount;
    }

    // -------------------------------------------------------------------------
    // Phase handlers — each returns the next sample index to process
    // -------------------------------------------------------------------------

    private int FeedPreFilling(ReceivedFrame frame, int startIdx, int sampleCount)
    {
        int n = Math.Min(sampleCount - startIdx, _bufSize - _preFillCount);
        CopyBlock(frame, startIdx, _preBuffer, _preFillCount, n);
        TrackTriggerEvents(frame, startIdx, n);
        _preFillCount += n;

        if (_preFillCount >= _bufSize)
            StartSearching(_streamPos + startIdx + n);
        return startIdx + n;
    }

    private int FeedSearching(ReceivedFrame frame, int startIdx, int sampleCount)
    {
        int trigCh = _triggerChannelIndex;
        int n      = Math.Min(sampleCount - startIdx, _bufSize - _searchFillCount);

        ReadOnlySpan<float> block = frame.Samples[trigCh].AsSpan(startIdx, n);

        // The sample directly before this block, for edges across block boundaries.
        float previous = _searchFillCount > 0
            ? _searchBuffer[trigCh][_searchFillCount - 1]
            : _preBuffer[trigCh][_preFillCount - 1];

        // Edges inside the holdoff do not count.
        int armedFrom = ArmedIndex(startIdx, startIdx + n) - startIdx;
        int edgeIdx   = -1;
        if (armedFrom < n)
        {
            float before = armedFrom > 0 ? block[armedFrom - 1] : previous;
            int   found  = _detector.FindEdge(block[armedFrom..], before, _triggerLevel);
            if (found >= 0)
                edgeIdx = armedFrom + found;
        }
        int taken = edgeIdx >= 0 ? edgeIdx + 1 : n;   // up to & including the trigger sample

        CopyBlock(frame, startIdx, _searchBuffer, _searchFillCount, taken);
        _searchFillCount += taken;

        if (edgeIdx >= 0)
        {
            _lastTriggerEventPos = _streamPos + startIdx + edgeIdx;

            // Sub-sample interpolation: find the fractional position of the exact
            // threshold crossing within the (before → current) step.
            //   crossingFraction = |current − level| / |current − before|
            // That fraction tells us how far (in samples) before TriggerPointIndex the
            // crossing actually occurred, so the renderer can shift the waveform right
            // by exactly that amount to place the crossing on the H-Pos line.
            float current  = block[edgeIdx];
            float before   = edgeIdx > 0 ? block[edgeIdx - 1] : previous;
            float stepSize = MathF.Abs(current - before);
            _triggerSubSampleOffset = stepSize > 1e-9f
                ? Math.Clamp(MathF.Abs(current - _triggerLevel) / stepSize, 0f, 1f)
                : 0f;

            _postFillCount = 0;
            _phase = AcquisitionPhase.PostCapture;
        }
        else if (_searchFillCount >= _bufSize)
        {
            // Search buffer full — no trigger found this cycle. Only reported when the
            // trigger was armed for the whole buffer: an edge that is ignored because of the
            // holdoff is no reason to show an untriggered picture.
            if (_searchStartPos >= ArmedPosition())
                EmitNoTriggerResult();

            // The search buffer becomes the next pre-buffer, so searching continues
            // without re-collecting 100 divs from scratch.
            (_preBuffer, _searchBuffer) = (_searchBuffer, _preBuffer);
            _preFillCount = _bufSize;
            StartSearching(_streamPos + startIdx + taken);

            if (ApplyPendingSettings())
                ResetCounters();   // new buffer size: pre-fill again
        }

        return startIdx + taken;
    }

    private int FeedPostCapture(ReceivedFrame frame, int startIdx, int sampleCount)
    {
        int n = Math.Min(sampleCount - startIdx, _bufSize - _postFillCount);
        CopyBlock(frame, startIdx, _postBuffer, _postFillCount, n);
        TrackTriggerEvents(frame, startIdx, n);
        _postFillCount += n;

        if (_postFillCount >= _bufSize)
        {
            EmitTriggeredResult();
            StartNewCycle();
        }
        return startIdx + n;
    }

    private void CopyBlock(ReceivedFrame frame, int sourceIdx, float[][] target, int targetIdx, int count)
    {
        for (int ch = 0; ch < _channelCount; ch++)
            Array.Copy(frame.Samples[ch], sourceIdx, target[ch], targetIdx, count);
    }

    private void StartSearching(long nextSamplePos)
    {
        _searchFillCount = 0;
        _searchStartPos  = nextSamplePos;
        _phase           = AcquisitionPhase.Searching;
    }

    // -------------------------------------------------------------------------
    // Holdoff
    // -------------------------------------------------------------------------

    /// <summary>First stream position at which an edge is a trigger event again.</summary>
    private long ArmedPosition() =>
        _lastTriggerEventPos < 0 ? long.MinValue : _lastTriggerEventPos + _holdoffSamples;

    /// <summary>First frame index in [from, to) at which the trigger is armed; to if none.</summary>
    private int ArmedIndex(int from, int to)
    {
        if (_lastTriggerEventPos < 0)
            return from;   // no event yet: armed everywhere

        long armed = _lastTriggerEventPos + _holdoffSamples - _streamPos;
        return (int)Math.Clamp(armed, from, to);
    }

    /// <summary>
    /// Outside the search phase: lets the holdoff run on, so trigger events keep the same
    /// distance as on the signal while a capture fills its buffers.
    /// </summary>
    private void TrackTriggerEvents(ReceivedFrame frame, int startIdx, int count)
    {
        if (_holdoffSamples <= 0)
            return;   // no holdoff: any edge triggers, no need to track events

        float[] samples = frame.Samples[_triggerChannelIndex];
        int end = startIdx + count;
        int k   = ArmedIndex(startIdx, end);
        while (k < end)
        {
            // No previous sample after a gap: an edge at index 0 cannot be told apart.
            float before = k > 0 ? samples[k - 1]
                         : _hasLastSamples ? _lastSamples[_triggerChannelIndex] : samples[0];

            int found = _detector.FindEdge(samples.AsSpan(k, end - k), before, _triggerLevel);
            if (found < 0)
                break;

            _lastTriggerEventPos = _streamPos + k + found;
            k = ArmedIndex(k + found + 1, end);
        }
    }

    private long ComputeHoldoffSamples() =>
        (long)Math.Round((double)_holdoffSeconds * _sampleRateHz);

    // -------------------------------------------------------------------------
    // Result builders
    // -------------------------------------------------------------------------

    private void EmitNoTriggerResult()
    {
        if (ShouldBuildResult?.Invoke() == false)
            return;

        // Concatenate: full pre-buffer + full search buffer = ~200 divs.
        ResultReady?.Invoke(new AcquisitionResult
        {
            State          = AcquisitionDisplayState.NoTriggerFound,
            DisplaySamples = BuildSamples(postCount: 0),
            SampleRateHz   = _sampleRateHz,
            DisplayFromEnd = true
        });
    }

    private void EmitTriggeredResult()
    {
        if (ShouldBuildResult?.Invoke() == false)
            return;

        // Layout: [pre-buffer (100 divs)] [search-buffer up to & including trigger] [post-buffer]
        //
        // The search-buffer samples were collected between the end of the pre-fill and the
        // trigger event. Omitting them would create a discontinuity at the trigger junction.
        //
        // _searchFillCount includes the trigger sample itself, so the trigger sample
        // sits at index (preCount + searchCount - 1).
        ResultReady?.Invoke(new AcquisitionResult
        {
            State                   = AcquisitionDisplayState.TriggerFound,
            DisplaySamples          = BuildSamples(_postFillCount),
            SampleRateHz            = _sampleRateHz,
            DisplayFromEnd          = false,
            TriggerPointIndex       = _preFillCount + _searchFillCount - 1,
            TriggerSubSampleOffset  = _triggerSubSampleOffset
        });
    }

    private float[][] BuildSamples(int postCount)
    {
        var samples = new float[_channelCount][];
        for (int ch = 0; ch < _channelCount; ch++)
        {
            var target = GC.AllocateUninitializedArray<float>(_preFillCount + _searchFillCount + postCount);
            Array.Copy(_preBuffer[ch],    0, target, 0,                                _preFillCount);
            Array.Copy(_searchBuffer[ch], 0, target, _preFillCount,                    _searchFillCount);
            Array.Copy(_postBuffer[ch],   0, target, _preFillCount + _searchFillCount, postCount);
            samples[ch] = target;
        }
        return samples;
    }

    // -------------------------------------------------------------------------
    // Cycle / sizing helpers
    // -------------------------------------------------------------------------

    private void StartNewCycle()
    {
        ApplyPendingSettings();
        ResetCounters();
    }

    /// <summary>Applies waiting settings. Returns true when the buffers were reallocated.</summary>
    private bool ApplyPendingSettings()
    {
        var settings = Interlocked.Exchange(ref _pendingSettings, null);
        if (settings == null)
            return false;

        _timeDivSeconds      = settings.TimeDivSeconds;
        _triggerChannelIndex = Math.Clamp(settings.TriggerChannelIndex, 0, _channelCount - 1);
        _triggerLevel        = settings.TriggerLevel;
        _detector            = settings.Detector;
        _holdoffSeconds      = Math.Max(0f, settings.HoldoffSeconds);
        _holdoffSamples      = ComputeHoldoffSamples();   // also shortens a running holdoff

        return ResizeBuffersIfNeeded();
    }

    private bool ResizeBuffersIfNeeded()
    {
        int bufSize = ComputeBufferSize();
        if (bufSize == _bufSize)
            return false;

        _bufSize = bufSize;
        AllocateBuffers();
        return true;
    }

    private int ComputeBufferSize()
    {
        int candidate  = (int)(100.0 * _timeDivSeconds * _sampleRateHz);
        int maxAllowed = 5 * _sampleRateHz;

        return Math.Max(128, Math.Min(candidate, maxAllowed));
    }

    private void AllocateBuffers()
    {
        // Drop the old buffers first, so old and new never have to be in memory together.
        _preBuffer = _searchBuffer = _postBuffer = [];

        _preBuffer    = NewBuffer();
        _searchBuffer = NewBuffer();
        _postBuffer   = NewBuffer();
    }

    private float[][] NewBuffer()
    {
        var buffer = new float[_channelCount][];
        for (int ch = 0; ch < _channelCount; ch++)
            buffer[ch] = new float[_bufSize];
        return buffer;
    }

    private void ResetCounters()
    {
        _preFillCount    = 0;
        _searchFillCount = 0;
        _postFillCount   = 0;
        _phase           = AcquisitionPhase.PreFilling;
    }
}
