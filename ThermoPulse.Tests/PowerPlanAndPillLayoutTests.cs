using ThermoPulse.App.Controls;
using ThermoPulse.Core.Services;

namespace ThermoPulse.Tests;

public sealed class PowerPlanAndPillLayoutTests
{
    [Fact]
    public void ParsePowerCfgList_ExtractsFrenchAndEnglishPlans()
    {
        string frenchOutput = """
            Modes de gestion de l'alimentation existants (* Actif)
            -----------------------------------
            GUID du mode de gestion de l'alimentation : 381b4222-f694-41f0-9685-ff5bb260df2e  (Utilisation normale) *
            GUID du mode de gestion de l'alimentation : a6bffa69-b0c9-4db3-84cb-d861a0583992  (Quiet)
            """;

        var plans = PowerPlanService.ParsePowerCfgList(frenchOutput);

        Assert.Equal(2, plans.Count);
        Assert.Equal("Utilisation normale", plans[0].Name);
        Assert.True(plans[0].IsActive);
        Assert.Equal(Guid.Parse("381b4222-f694-41f0-9685-ff5bb260df2e"), plans[0].Guid);

        Assert.Equal("Quiet", plans[1].Name);
        Assert.False(plans[1].IsActive);
        Assert.Equal(Guid.Parse("a6bffa69-b0c9-4db3-84cb-d861a0583992"), plans[1].Guid);
    }

    [Fact]
    public void ComputePosition_PlacesPillNearTrayWithoutOverlapAndClampsBounds()
    {
        var taskbar = new PixelRect(0, 1019, 1707, 1067); // 48px high taskbar
        var tray = new PixelRect(1480, 1019, 1707, 1067);

        var (x, y) = PillLayoutCalculator.ComputePosition(
            taskbar, tray, pillWidthPx: 148, pillHeightPx: 30, placement: "NearTray", dpiScaleX: 1.0);

        Assert.Equal(1480 - 148 - 10, x);
        Assert.Equal(1019 + (48 - 30) / 2, y);
        Assert.True(x + 148 <= tray.Left);
    }

    [Fact]
    public void ComputePosition_PlacesPillAtLeftTaskbarWhenConfigured()
    {
        var taskbar = new PixelRect(0, 1019, 1707, 1067);
        var tray = new PixelRect(1480, 1019, 1707, 1067);

        var (x, y) = PillLayoutCalculator.ComputePosition(
            taskbar, tray, pillWidthPx: 222, pillHeightPx: 45, placement: "LeftTaskbar", dpiScaleX: 1.5);

        Assert.Equal(15, x); // 10 * 1.5
        Assert.InRange(y, taskbar.Top, taskbar.Bottom - 45);
    }

    [Fact]
    public void ComputeArcGeometry_ReturnsValidRadiusAndLargeArcFlag()
    {
        var (startSmall, endSmall, isLargeSmall) = ThermalArcGauge.ComputeArcGeometry(50, 50, 40, 150, 90);
        Assert.False(isLargeSmall);
        Assert.Equal(40, double.Hypot(startSmall.X - 50, startSmall.Y - 50), 4);
        Assert.Equal(40, double.Hypot(endSmall.X - 50, endSmall.Y - 50), 4);

        var (_, _, isLargeBig) = ThermalArcGauge.ComputeArcGeometry(50, 50, 40, 150, 220);
        Assert.True(isLargeBig);
    }

    [Fact]
    public void AutoStartService_BuildsSafePowerShellTaskCommands()
    {
        string enableScript = AutoStartService.BuildEnableScript(
            @"C:\Tools\My'App\ThermoPulse.exe",
            @"PC\User'Name");

        Assert.Contains("C:\\Tools\\My''App\\ThermoPulse.exe", enableScript);
        Assert.Contains("PC\\User''Name", enableScript);
        Assert.Contains("Register-ScheduledTask -TaskName 'ThermoPulse'", enableScript);
        Assert.Contains("-RunLevel Highest", enableScript);

        string disableScript = AutoStartService.BuildDisableScript();
        Assert.Contains("Unregister-ScheduledTask -TaskName 'ThermoPulse'", disableScript);
    }
}
