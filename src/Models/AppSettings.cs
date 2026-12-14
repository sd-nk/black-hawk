using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LiveRomaji.Models;

public sealed class AppSettings
{
    public int BackgroundOpacity { get; set; } = 88;
    public int PageSize { get; set; } = 25;
    public bool Topmost { get; set; } = true;
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Width { get; set; } = 780;
    public double Height { get; set; } = 560;
    public string TargetLanguage { get; set; } = "en";
    public string RomajiEngine { get; set; } = "mecab";
    public int PollMs { get; set; } = 250;
    public int FinalizeMs { get; set; } = 1600;

    public bool ShowOverlay { get; set; } = true;
    public bool RomajiOn { get; set; } = true;
    public bool HideLiveCaptions { get; set; } = true;
    public bool CaptionsReady { get; set; }
    public double OverlayFontSize { get; set; } = 16;
    public double? OverlayLeft { get; set; }
    public double? OverlayTop { get; set; }
    public double OverlayWidth { get; set; } = 720;
    public double OverlayHeight { get; set; } = 300;
    public double ColumnSplit { get; set; } = 0.44;   // left column share, like an Excel divider

    public bool MicEnabled { get; set; } = false;
    public string MicLanguage { get; set; } = "ja-JP";

    [JsonIgnore] public static AppSettings Current { get; private set; } = new();
    [JsonIgnore] public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LiveRomaji");
    private static string FilePath => Path.Combine(DataDir, "settings.json");

    public static void Load()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            if (File.Exists(FilePath))
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch { Current = new AppSettings(); }
        Current.Clamp();
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public void Clamp()
    {
        BackgroundOpacity = Math.Clamp(BackgroundOpacity, 15, 100);
        PageSize = PageSize is 10 or 25 or 50 or 100 ? PageSize : 25;
        PollMs = Math.Clamp(PollMs, 100, 2000);
        FinalizeMs = Math.Clamp(FinalizeMs, 500, 10000);
        OverlayFontSize = Math.Clamp(OverlayFontSize, 12, 28);
        ColumnSplit = Math.Clamp(ColumnSplit, 0.15, 0.85);
        if (Width < 560) Width = 780;
        if (Height < 420) Height = 560;
        if (OverlayWidth < 360) OverlayWidth = 720;
        if (OverlayHeight < 140) OverlayHeight = 300;
        TargetLanguage = string.IsNullOrWhiteSpace(TargetLanguage) ? "en" : TargetLanguage.Trim();
        RomajiEngine = RomajiEngine is "ime" or "mecab" ? RomajiEngine : "auto";
    }
}