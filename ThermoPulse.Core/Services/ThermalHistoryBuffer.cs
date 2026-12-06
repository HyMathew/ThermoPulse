using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

/// <summary>
/// Maintains a fixed-capacity ring buffer of recent temperature readings
/// along with session statistics and hysteresis-debounced spike counting.
/// </summary>
public sealed class ThermalHistoryBuffer
{
    private readonly int _capacity;
    private readonly Queue<ThermalSample> _samples;
    private readonly object _sync = new();

    private float? _minTempC;
    private float? _maxTempC;
    private double _sumTempC;
    private long _sampleCount;
    private int _spikeCount;
    private bool _inSpikeState;

    public ThermalHistoryBuffer(int capacity = 300)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive.");
        }

        _capacity = capacity;
        _samples = new Queue<ThermalSample>(capacity);
    }

    public void Record(DateTime timestampUtc, float tempC, float spikeThresholdC, float hysteresisC = 3f)
    {
        if (float.IsNaN(tempC) || float.IsInfinity(tempC))
        {
            return;
        }

        lock (_sync)
        {
            if (_samples.Count >= _capacity)
            {
                _samples.Dequeue();
            }

            _samples.Enqueue(new ThermalSample(timestampUtc, tempC));

            _minTempC = _minTempC.HasValue ? MathF.Min(_minTempC.Value, tempC) : tempC;
            _maxTempC = _maxTempC.HasValue ? MathF.Max(_maxTempC.Value, tempC) : tempC;
            _sumTempC += tempC;
            _sampleCount++;

            if (!_inSpikeState && tempC >= spikeThresholdC)
            {
                _inSpikeState = true;
                _spikeCount++;
            }
            else if (_inSpikeState && tempC <= spikeThresholdC - hysteresisC)
            {
                _inSpikeState = false;
            }
        }
    }

    public IReadOnlyList<ThermalSample> GetSamples()
    {
        lock (_sync)
        {
            return _samples.ToArray();
        }
    }

    public (float? Min, float? Max, double? Avg, int SpikeCount) GetStats()
    {
        lock (_sync)
        {
            double? avg = _sampleCount > 0 ? _sumTempC / _sampleCount : null;
            return (_minTempC, _maxTempC, avg, _spikeCount);
        }
    }

    public void ResetStats()
    {
        lock (_sync)
        {
            _samples.Clear();
            _minTempC = null;
            _maxTempC = null;
            _sumTempC = 0;
            _sampleCount = 0;
            _spikeCount = 0;
            _inSpikeState = false;
        }
    }
}
