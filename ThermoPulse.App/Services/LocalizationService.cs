using System.Globalization;
using ThermoPulse.Core.Models;
using ThermoPulse.Core.Services;

namespace ThermoPulse.App.Services;

/// <summary>
/// Bilingual (French / English) string table with automatic Windows UI culture detection.
/// </summary>
public static class LocalizationService
{
    private static readonly IReadOnlyDictionary<string, string> Fr = new Dictionary<string, string>
    {
        ["Tab.Overview"] = "Vue",
        ["Tab.Cores"] = "Cœurs",
        ["Tab.Icons"] = "Icônes",
        ["Tab.Settings"] = "Réglages",
        ["Btn.Pin"] = "Épingler",
        ["Btn.Pinned"] = "Épinglé",
        ["Btn.Enabled"] = "Activé",
        ["Btn.EnabledFem"] = "Activée",
        ["Btn.Disabled"] = "Désactivé",
        ["Btn.Hidden"] = "Masquée",
        ["Btn.Logs"] = "Logs CSV",
        ["Btn.ReportHtml"] = "Rapport HTML",
        ["Btn.BundleZip"] = "Bundle .ZIP",
        ["Btn.Reset"] = "RAZ Stats",
        ["Btn.Quit"] = "Quitter",
        ["Btn.CheckUpdates"] = "Vérifier mises à jour",
        ["Btn.CheckingUpdates"] = "Vérification...",
        ["Btn.UpToDate"] = "À jour",
        ["Btn.UpdateAvailable"] = "Dispo : v{0}",
        ["Btn.UpdateError"] = "Erreur réseau",
        ["Kpi.Min"] = "MIN",
        ["Kpi.Avg"] = "MOY",
        ["Kpi.Max"] = "MAX",
        ["Kpi.Power"] = "PUISS.",
        ["Kpi.Load"] = "CHARGE",
        ["Kpi.Spikes"] = "PICS",
        ["Chart.Title"] = "COURBE THERMIQUE (5 MIN)",
        ["Procs.Title"] = "PROCESSUS LES PLUS ACTIFS",
        ["Power.Title"] = "MODE D'ALIMENTATION & TURBO",
        ["Power.Single"] = "Profil unique",
        ["Power.ToQuiet"] = "Passer en Quiet",
        ["Power.ToNormal"] = "Mode Normal",
        ["Power.Turbo"] = "Turbo",
        ["Power.NoTurbo"] = "99% Sans Turbo",
        ["Power.Eco"] = "80% Éco",
        ["Power.AutoGuard"] = "Auto-Guard",
        ["Cores.Cpu"] = "CŒURS CPU",
        ["Settings.PillTitle"] = "Pilule barre des tâches",
        ["Settings.PillDesc"] = "Température et sparkline sur la barre",
        ["Settings.Placement"] = "Emplacement",
        ["Settings.NearTray"] = "Près horloge",
        ["Settings.Left"] = "Gauche",
        ["Settings.HudTitle"] = "Mini-HUD plein écran (Ctrl+Alt+H)",
        ["Settings.HudDesc"] = "Overlay flottant pour jeux et plein écran",
        ["Settings.HudLock"] = "Verrouiller clics (Click-Through)",
        ["Settings.HudLocked"] = "Verrouillé",
        ["Settings.HudUnlocked"] = "Déplaçable",
        ["Settings.AutoStartTitle"] = "Lancement au démarrage (Admin)",
        ["Settings.AutoStartDesc"] = "Tâche planifiée sans popup UAC",
        ["Settings.AlertTitle"] = "Seuil d'alerte critique",
        ["Settings.AlertDesc"] = "Notification Windows au-delà de ce seuil",
        ["Settings.PollRate"] = "Rafraîchissement",
        ["Settings.Appearance"] = "Apparence & Langue",
        ["Settings.ThemeDark"] = "Sombre",
        ["Settings.ThemeLight"] = "Clair",
        ["Settings.ThemeAuto"] = "Auto",
        ["Settings.TrayStyle"] = "Style de l'icône",
        ["Settings.TrayBadge"] = "Badge",
        ["Settings.TrayMinimal"] = "Minimal",
        ["Settings.TrayArc"] = "Arc",
        ["Settings.TrayPill"] = "Pilule",
        ["Settings.TrayThermo"] = "Thermo",
        ["Icons.PreviewTitle"] = "APERÇU TRAY EN DIRECT (64 / 32 / 16 PX)",
        ["Icons.StyleTitle"] = "Style d'icône",
        ["Icons.ColorTitle"] = "Couleur d'accent",
        ["Icons.ColorAuto"] = "Thermique (Auto)",
        ["Icons.ColorCustom"] = "Personnalisée",
        ["Icons.TypographyTitle"] = "Typographie & repères",
        ["Icons.ShowDegree"] = "Symbole °",
        ["Icons.ShowAccentBar"] = "Barre / Piste",
        ["Icons.PillDensityTitle"] = "Densité de la pilule",
        ["Icons.DensityCompact"] = "Compact",
        ["Icons.DensityStandard"] = "Standard",
        ["Icons.DensityDetailed"] = "Détaillé",
        ["Icons.CustomFileTitle"] = "Icône personnalisée (.ico / .png)",
        ["Icons.CustomFileHint"] = "Utilisée quand aucun capteur actif (ou fallback)",
        ["Icons.Import"] = "Importer...",
        ["Icons.ClearCustom"] = "Par défaut",
        ["Icons.ResetStudio"] = "Réinitialiser",
        ["Icons.PresetObsidian"] = "Obsidian",
        ["Icons.PresetCyan"] = "Cyan Arc",
        ["Icons.PresetFlame"] = "Flame",
        ["Icons.PresetThermo"] = "Thermo",
        ["Settings.MetricsTitle"] = "Télémétrie locale (:9182)",
        ["Settings.MetricsDesc"] = "Expose /metrics Prometheus & JSON sur 127.0.0.1",
        ["Settings.MetricsOpen"] = "Ouvrir",
        ["Tray.OpenDashboard"] = "Ouvrir le tableau de bord (Ctrl+Alt+T)",
        ["Tray.ShowPill"] = "Afficher la pilule barre des tâches",
        ["Tray.ShowHud"] = "Afficher le mini-HUD plein écran (Ctrl+Alt+H)",
        ["Tray.LockHud"] = "Verrouiller les clics du HUD",
        ["Tray.Alerts"] = "Alertes actives (≥ {0}°C)",
        ["Tray.Reset"] = "Réinitialiser Min / Max / Pics",
        ["Tray.OpenLogs"] = "Ouvrir le dossier des logs CSV",
        ["Tray.Quit"] = "Quitter ThermoPulse",
        ["Pill.PosNearTray"] = "Position : Près de l'horloge",
        ["Pill.PosLeft"] = "Position : Gauche de la barre",
        ["Pill.Hide"] = "Masquer la pilule",
        ["Proc.OpenLocation"] = "Ouvrir l'emplacement du fichier",
        ["Proc.LowerPriority"] = "Calmer (Priorité basse)",
        ["Proc.NormalPriority"] = "Rétablir priorité normale",
        ["Proc.CopyName"] = "Copier \"{0}\"",
        ["Proc.Terminate"] = "Terminer le processus",
        ["Status.NeedsAdmin"] = "Droits administrateur requis pour lire les registres thermiques CPU via PawnIO.",
        ["Status.NeedsPawnIO"] = "Aucune sonde CPU détectée. Vérifiez que le driver PawnIO est installé.",
        ["Zone.Cool"] = "Frais",
        ["Zone.Warm"] = "Modéré",
        ["Zone.Hot"] = "Chaud",
        ["Zone.Critical"] = "Critique",
        ["Zone.Throttling"] = "Throttling",
        ["Zone.Unknown"] = "Indisponible",
        ["Diag.Throttling"] = "Proche du throttling (ΔTjMax {0}°C) — {1}",
        ["Diag.HotLowPower"] = "Chauffe à faible puissance ({0} W) — vérifiez le flux d'air ou passez en Quiet",
        ["Diag.HighPower"] = "Charge soutenue ({0} W) — mode Quiet recommandé pour refroidir",
        ["Diag.Process"] = "Montée thermique tirée par {0} ({1}% CPU)",
        ["Diag.Warm"] = "Température modérée · flux thermique normal",
        ["Diag.Optimal"] = "Refroidissement sain",
        ["Diag.Unavailable"] = "Capteurs matériels en attente d'élévation"
    };

    private static readonly IReadOnlyDictionary<string, string> En = new Dictionary<string, string>
    {
        ["Tab.Overview"] = "Overview",
        ["Tab.Cores"] = "Cores",
        ["Tab.Icons"] = "Icons",
        ["Tab.Settings"] = "Settings",
        ["Btn.Pin"] = "Pin",
        ["Btn.Pinned"] = "Pinned",
        ["Btn.Enabled"] = "On",
        ["Btn.EnabledFem"] = "On",
        ["Btn.Disabled"] = "Off",
        ["Btn.Hidden"] = "Hidden",
        ["Btn.Logs"] = "CSV Logs",
        ["Btn.ReportHtml"] = "HTML Report",
        ["Btn.BundleZip"] = "ZIP Bundle",
        ["Btn.Reset"] = "Reset",
        ["Btn.Quit"] = "Quit",
        ["Btn.CheckUpdates"] = "Check updates",
        ["Btn.CheckingUpdates"] = "Checking...",
        ["Btn.UpToDate"] = "Up to date",
        ["Btn.UpdateAvailable"] = "New: v{0}",
        ["Btn.UpdateError"] = "Network error",
        ["Kpi.Min"] = "MIN",
        ["Kpi.Avg"] = "AVG",
        ["Kpi.Max"] = "MAX",
        ["Kpi.Power"] = "POWER",
        ["Kpi.Load"] = "LOAD",
        ["Kpi.Spikes"] = "SPIKES",
        ["Chart.Title"] = "THERMAL HISTORY (5 MIN)",
        ["Procs.Title"] = "TOP ACTIVE PROCESSES",
        ["Power.Title"] = "POWER PLAN & CPU TURBO CAP",
        ["Power.Single"] = "Single plan",
        ["Power.ToQuiet"] = "Switch to Quiet",
        ["Power.ToNormal"] = "Balanced Mode",
        ["Power.Turbo"] = "Turbo",
        ["Power.NoTurbo"] = "99% No Turbo",
        ["Power.Eco"] = "80% Eco",
        ["Power.AutoGuard"] = "Auto-Guard",
        ["Cores.Cpu"] = "CPU CORES",
        ["Settings.PillTitle"] = "Taskbar pill",
        ["Settings.PillDesc"] = "Live temperature and sparkline on taskbar",
        ["Settings.Placement"] = "Placement",
        ["Settings.NearTray"] = "Near clock",
        ["Settings.Left"] = "Left",
        ["Settings.HudTitle"] = "Fullscreen mini-HUD (Ctrl+Alt+H)",
        ["Settings.HudDesc"] = "Floating overlay for games and fullscreen",
        ["Settings.HudLock"] = "Click-through lock",
        ["Settings.HudLocked"] = "Locked",
        ["Settings.HudUnlocked"] = "Draggable",
        ["Settings.AutoStartTitle"] = "Launch at startup (Admin)",
        ["Settings.AutoStartDesc"] = "Scheduled task with silent elevation",
        ["Settings.AlertTitle"] = "Critical alert threshold",
        ["Settings.AlertDesc"] = "Windows toast notification above threshold",
        ["Settings.PollRate"] = "Polling rate",
        ["Settings.Appearance"] = "Theme & Language",
        ["Settings.ThemeDark"] = "Dark",
        ["Settings.ThemeLight"] = "Light",
        ["Settings.ThemeAuto"] = "Auto",
        ["Settings.TrayStyle"] = "Icon Style",
        ["Settings.TrayBadge"] = "Badge",
        ["Settings.TrayMinimal"] = "Minimal",
        ["Settings.TrayArc"] = "Arc",
        ["Settings.TrayPill"] = "Pill",
        ["Settings.TrayThermo"] = "Thermo",
        ["Icons.PreviewTitle"] = "LIVE TRAY PREVIEW (64 / 32 / 16 PX)",
        ["Icons.StyleTitle"] = "Icon Style",
        ["Icons.ColorTitle"] = "Accent Color",
        ["Icons.ColorAuto"] = "Thermal (Auto)",
        ["Icons.ColorCustom"] = "Custom Hex",
        ["Icons.TypographyTitle"] = "Typography & Markers",
        ["Icons.ShowDegree"] = "° Symbol",
        ["Icons.ShowAccentBar"] = "Accent Track",
        ["Icons.PillDensityTitle"] = "Taskbar Pill Density",
        ["Icons.DensityCompact"] = "Compact",
        ["Icons.DensityStandard"] = "Standard",
        ["Icons.DensityDetailed"] = "Detailed",
        ["Icons.CustomFileTitle"] = "Custom App Icon (.ico / .png)",
        ["Icons.CustomFileHint"] = "Used as fallback icon when idle or unavailable",
        ["Icons.Import"] = "Import...",
        ["Icons.ClearCustom"] = "Default",
        ["Icons.ResetStudio"] = "Reset Icons",
        ["Icons.PresetObsidian"] = "Obsidian",
        ["Icons.PresetCyan"] = "Cyan Arc",
        ["Icons.PresetFlame"] = "Flame",
        ["Icons.PresetThermo"] = "Thermo",
        ["Settings.MetricsTitle"] = "Local metrics (:9182)",
        ["Settings.MetricsDesc"] = "Exposes Prometheus /metrics & JSON on 127.0.0.1",
        ["Settings.MetricsOpen"] = "Open",
        ["Tray.OpenDashboard"] = "Open dashboard (Ctrl+Alt+T)",
        ["Tray.ShowPill"] = "Show taskbar pill",
        ["Tray.ShowHud"] = "Show fullscreen mini-HUD (Ctrl+Alt+H)",
        ["Tray.LockHud"] = "Lock HUD mouse clicks",
        ["Tray.Alerts"] = "Thermal alerts (≥ {0}°C)",
        ["Tray.Reset"] = "Reset Min / Max / Spikes",
        ["Tray.OpenLogs"] = "Open CSV logs folder",
        ["Tray.Quit"] = "Quit ThermoPulse",
        ["Pill.PosNearTray"] = "Position: Near clock",
        ["Pill.PosLeft"] = "Position: Left side",
        ["Pill.Hide"] = "Hide pill",
        ["Proc.OpenLocation"] = "Open file location",
        ["Proc.LowerPriority"] = "Throttle (BelowNormal priority)",
        ["Proc.NormalPriority"] = "Restore normal priority",
        ["Proc.CopyName"] = "Copy \"{0}\"",
        ["Proc.Terminate"] = "End process",
        ["Status.NeedsAdmin"] = "Administrator rights required to read CPU thermal MSRs via PawnIO.",
        ["Status.NeedsPawnIO"] = "No CPU thermal sensor found. Verify that the PawnIO driver is installed.",
        ["Zone.Cool"] = "Cool",
        ["Zone.Warm"] = "Warm",
        ["Zone.Hot"] = "Hot",
        ["Zone.Critical"] = "Critical",
        ["Zone.Throttling"] = "Throttling",
        ["Zone.Unknown"] = "Unavailable",
        ["Diag.Throttling"] = "Near thermal throttling (ΔTjMax {0}°C) — {1}",
        ["Diag.HotLowPower"] = "Hot at low power ({0} W) — check airflow or switch to Quiet",
        ["Diag.HighPower"] = "Sustained power draw ({0} W) — Quiet plan recommended",
        ["Diag.Process"] = "Thermal spike driven by {0} ({1}% CPU)",
        ["Diag.Warm"] = "Moderate load · normal thermal envelope",
        ["Diag.Optimal"] = "Healthy cooling headroom",
        ["Diag.Unavailable"] = "Hardware sensors awaiting elevation"
    };

    public static IReadOnlyCollection<string> FrenchKeys => Fr.Keys.ToList();
    public static IReadOnlyCollection<string> EnglishKeys => En.Keys.ToList();

    public static string ResolveLanguage(string? setting)
    {
        if (string.Equals(setting, "fr", StringComparison.OrdinalIgnoreCase))
        {
            return "fr";
        }

        if (string.Equals(setting, "en", StringComparison.OrdinalIgnoreCase))
        {
            return "en";
        }

        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("fr", StringComparison.OrdinalIgnoreCase)
            ? "fr"
            : "en";
    }

    public static string Get(string key, string lang)
    {
        IReadOnlyDictionary<string, string> table = lang == "fr" ? Fr : En;
        return table.TryGetValue(key, out string? val) ? val : key;
    }

    public static string Format(string key, string lang, params object[] args)
    {
        return string.Format(CultureInfo.InvariantCulture, Get(key, lang), args);
    }

    public static string FormatZone(ThermalZone zone, bool isThrottling, string lang)
    {
        if (isThrottling && zone == ThermalZone.Critical)
        {
            return Get("Zone.Throttling", lang);
        }

        return zone switch
        {
            ThermalZone.Cool => Get("Zone.Cool", lang),
            ThermalZone.Warm => Get("Zone.Warm", lang),
            ThermalZone.Hot => Get("Zone.Hot", lang),
            ThermalZone.Critical => Get("Zone.Critical", lang),
            _ => Get("Zone.Unknown", lang)
        };
    }

    public static string FormatDiagnostic(ThermalDiagnostic diag, string lang)
    {
        return diag.Code switch
        {
            DiagnosticCode.Throttling => Format(
                "Diag.Throttling",
                lang,
                diag.DeltaTjMaxC?.ToString("0", CultureInfo.InvariantCulture) ?? "?",
                diag.CulpritProcess ?? "CPU"),
            DiagnosticCode.HotAtLowPower => Format(
                "Diag.HotLowPower",
                lang,
                diag.PowerWatts?.ToString("0", CultureInfo.InvariantCulture) ?? "--"),
            DiagnosticCode.HighSustainedLoad => Format(
                "Diag.HighPower",
                lang,
                diag.PowerWatts?.ToString("0", CultureInfo.InvariantCulture) ?? "--"),
            DiagnosticCode.ElevatedProcess => Format(
                "Diag.Process",
                lang,
                diag.CulpritProcess ?? "CPU",
                diag.CulpritCpuPercent?.ToString("0", CultureInfo.InvariantCulture) ?? "--"),
            DiagnosticCode.Warm => Get("Diag.Warm", lang),
            DiagnosticCode.Optimal => Get("Diag.Optimal", lang),
            _ => Get("Diag.Unavailable", lang)
        };
    }

    public static string FormatStatusMessage(string? statusCode, string lang)
    {
        return statusCode switch
        {
            "NEEDS_ADMIN" => Get("Status.NeedsAdmin", lang),
            "NEEDS_PAWNIO" => Get("Status.NeedsPawnIO", lang),
            _ => statusCode ?? string.Empty
        };
    }
}
