using ThermoPulse.Core.Models;

namespace ThermoPulse.Core.Services;

public enum GuardState
{
    Idle = 0,
    TurboCapped = 1,
    EcoCapped = 2
}

public sealed record ThermalGuardDecision(
    GuardState State,
    int? RecommendedMaxCpuPercent,
    bool Changed);

/// <summary>
/// Closed-loop CPU thermal guard with hysteresis to prevent power-cap oscillation.
/// </summary>
public sealed class AutoThermalGuard
{
    public const int HotTicksRequired = 5;
    public const int CriticalTicksRequired = 3;
    public const int CoolTicksRequired = 15;
    public const float CoolHysteresisMarginC = 5f;

    private int _hotStreak;
    private int _criticalStreak;
    private int _coolStreak;
    private GuardState _state = GuardState.Idle;

    public GuardState CurrentState => _state;

    public void Reset()
    {
        _hotStreak = 0;
        _criticalStreak = 0;
        _coolStreak = 0;
        _state = GuardState.Idle;
    }

    public ThermalGuardDecision Evaluate(ThermalSnapshot snapshot, ThermoPulseConfig config)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(config);

        if (!config.AutoTurboGuardEnabled || !snapshot.SensorAvailable || !snapshot.PackageTempC.HasValue)
        {
            if (_state != GuardState.Idle)
            {
                Reset();
            }

            return new ThermalGuardDecision(GuardState.Idle, null, Changed: false);
        }

        float temp = snapshot.PackageTempC.Value;
        float restoreThreshold = MathF.Max(35f, config.WarmThresholdC - CoolHysteresisMarginC);
        GuardState previous = _state;

        if (snapshot.IsThrottling || temp >= config.CriticalThresholdC)
        {
            _criticalStreak++;
            _hotStreak++;
            _coolStreak = 0;
        }
        else if (temp >= config.HotThresholdC)
        {
            _hotStreak++;
            _criticalStreak = 0;
            _coolStreak = 0;
        }
        else if (temp <= restoreThreshold)
        {
            _coolStreak++;
            _hotStreak = 0;
            _criticalStreak = 0;
        }
        else
        {
            _hotStreak = 0;
            _criticalStreak = 0;
            _coolStreak = 0;
        }

        if (_criticalStreak >= CriticalTicksRequired && _state != GuardState.EcoCapped)
        {
            _state = GuardState.EcoCapped;
            return new ThermalGuardDecision(_state, 80, Changed: previous != _state);
        }

        if (_hotStreak >= HotTicksRequired && _state == GuardState.Idle)
        {
            _state = GuardState.TurboCapped;
            return new ThermalGuardDecision(_state, 99, Changed: true);
        }

        if (_state != GuardState.Idle && _coolStreak >= CoolTicksRequired)
        {
            _state = GuardState.Idle;
            _coolStreak = 0;
            return new ThermalGuardDecision(_state, 100, Changed: true);
        }

        return new ThermalGuardDecision(_state, null, Changed: false);
    }
}
