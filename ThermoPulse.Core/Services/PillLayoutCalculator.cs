namespace ThermoPulse.Core.Services;

/// <summary>
/// Screen-space rectangle in physical device pixels.
/// </summary>
public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Math.Max(0, Right - Left);
    public int Height => Math.Max(0, Bottom - Top);
}

/// <summary>
/// Deterministic pixel-space layout calculator for the taskbar pill overlay.
/// </summary>
public static class PillLayoutCalculator
{
    public static (int X, int Y) ComputePosition(
        PixelRect taskbarRect,
        PixelRect? trayNotifyRect,
        int pillWidthPx,
        int pillHeightPx,
        string placement,
        double dpiScaleX)
    {
        int safeWidth = Math.Max(1, pillWidthPx);
        int safeHeight = Math.Max(1, pillHeightPx);
        int marginPx = (int)Math.Round(10.0 * Math.Max(0.5, dpiScaleX));

        int targetY = taskbarRect.Top + (taskbarRect.Height - safeHeight) / 2;
        int minX = taskbarRect.Left + marginPx;
        int maxX = Math.Max(minX, taskbarRect.Right - safeWidth - marginPx);

        int targetX;
        if (string.Equals(placement, "LeftTaskbar", StringComparison.OrdinalIgnoreCase))
        {
            targetX = minX;
        }
        else if (trayNotifyRect is { } tn && tn.Left > taskbarRect.Left)
        {
            targetX = tn.Left - safeWidth - marginPx;
            maxX = Math.Max(minX, tn.Left - safeWidth - marginPx);
        }
        else
        {
            targetX = taskbarRect.Right - safeWidth - (int)Math.Round(240.0 * Math.Max(0.5, dpiScaleX));
        }

        int clampedX = Math.Clamp(targetX, minX, maxX);
        int clampedY = Math.Clamp(targetY, taskbarRect.Top, Math.Max(taskbarRect.Top, taskbarRect.Bottom - safeHeight));
        return (clampedX, clampedY);
    }
}
