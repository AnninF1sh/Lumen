using System.Text.Json;
using Lumen.Core.Grading;

namespace Lumen.Core.Services;

public sealed class PersistedMonitorState
{
    public string IdentityKey { get; set; } = "";
    public string FriendlyName { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public AdjustmentParams Params { get; set; } = new();

    // Calibration is stored per display and per output mode. It is deliberately
    // not part of Params, so viewing a creative preset or resetting the grade
    // never discards a measured/visually balanced white point.
    public WhitePointCalibration SdrWhitePoint { get; set; } = new();
    public WhitePointCalibration HdrWhitePoint { get; set; } = new();
}

public sealed class PersistedState
{
    public int Version { get; set; } = 3;
    public bool FilterEnabled { get; set; }
    public string SelectedMonitorKey { get; set; } = "";
    public List<PersistedMonitorState> Monitors { get; set; } = new();
    public List<PresetDefinition> CustomPresets { get; set; } = new();
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static string DirectoryPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lumen");

    public static string SettingsPath => Path.Combine(DirectoryPath, "settings.json");

    public static PersistedState Load()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new PersistedState();
            var json = File.ReadAllText(SettingsPath);
            var state = JsonSerializer.Deserialize<PersistedState>(json, JsonOptions) ?? new PersistedState();
            if (state.Monitors is null) state.Monitors = new List<PersistedMonitorState>();
            state.CustomPresets ??= new List<PresetDefinition>();
            foreach (var monitor in state.Monitors)
            {
                monitor.Params ??= new AdjustmentParams();
                monitor.Params.MigrateLegacyColorAxes();
                monitor.Params.Clamp();
                monitor.SdrWhitePoint ??= new WhitePointCalibration();
                monitor.HdrWhitePoint ??= new WhitePointCalibration();
                monitor.SdrWhitePoint.Clamp();
                monitor.HdrWhitePoint.Clamp();
            }
            var normalizedPresets = new List<PresetDefinition>();
            foreach (var preset in state.CustomPresets)
            {
                if (preset is null || string.IsNullOrWhiteSpace(preset.Name)) continue;
                var parameters = preset.Params ?? new AdjustmentParams();
                parameters.MigrateLegacyColorAxes();
                parameters.Clamp();
                normalizedPresets.Add(new PresetDefinition
                {
                    Id = string.IsNullOrWhiteSpace(preset.Id)
                        ? "custom-" + Guid.NewGuid().ToString("N")
                        : preset.Id,
                    Name = preset.Name.Trim(),
                    Description = string.IsNullOrWhiteSpace(preset.Description) ? "自定义预设" : preset.Description,
                    SwatchStart = string.IsNullOrWhiteSpace(preset.SwatchStart) ? "#8CA7D9" : preset.SwatchStart,
                    SwatchEnd = string.IsNullOrWhiteSpace(preset.SwatchEnd) ? "#3E465E" : preset.SwatchEnd,
                    Params = parameters,
                    IsCustom = true,
                });
            }
            state.CustomPresets = normalizedPresets;
            return state;
        }
        catch
        {
            return new PersistedState();
        }
    }

    public static void Save(PersistedState state)
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            var json = JsonSerializer.Serialize(state, JsonOptions);
            var tempPath = SettingsPath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, SettingsPath, overwrite: true);
        }
        catch
        {
            // Settings persistence must never take down the filter.
        }
    }
}
