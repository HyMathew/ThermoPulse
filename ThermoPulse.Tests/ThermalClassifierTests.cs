using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;

namespace ThermoPulse.Tests;

public sealed class ThermalClassifierTests
{
    private readonly ThermoPulseConfig _config = new()
    {
        WarmThresholdC = 60f,
        HotThresholdC = 80f,
        CriticalThresholdC = 88f
    };

    [Theory]
    [InlineData(null, ThermalZone.Unknown)]
    [InlineData(float.NaN, ThermalZone.Unknown)]
    [InlineData(float.PositiveInfinity, ThermalZone.Unknown)]
    [InlineData(42.5f, ThermalZone.Cool)]
    [InlineData(59.9f, ThermalZone.Cool)]
    [InlineData(60.0f, ThermalZone.Warm)]
    [InlineData(79.9f, ThermalZone.Warm)]
    [InlineData(80.0f, ThermalZone.Hot)]
    [InlineData(87.9f, ThermalZone.Hot)]
    [InlineData(88.0f, ThermalZone.Critical)]
    [InlineData(100.0f, ThermalZone.Critical)]
    public void Classify_MapsTemperaturesToExpectedZone(float? tempC, ThermalZone expected)
    {
        ThermalZone actual = ThermalClassifier.Classify(tempC, _config);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void GetVisualTheme_ShowsThrottlingLabelWhenCriticalAndThrottling()
    {
        ThermalVisualTheme theme = ThermalClassifier.GetVisualTheme(ThermalZone.Critical, isThrottling: true);
        Assert.Equal("Throttling", theme.Label);
        Assert.Equal(ThermalZone.Critical, theme.Zone);
    }
}
