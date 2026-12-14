using System;
using System.ComponentModel;

namespace LiveRomaji.Models;

public enum SourceKind { System, Mic }

public sealed class CaptionEntry : INotifyPropertyChanged
{
    public DateTime Time { get; init; } = DateTime.Now;
    public SourceKind Source { get; init; } = SourceKind.System;

    private string _japanese = "";
    public string Japanese { get => _japanese; set { if (_japanese != value) { _japanese = value; Raise(nameof(Japanese)); } } }

    private string _romaji = "";
    public string Romaji { get => _romaji; set { if (_romaji != value) { _romaji = value; Raise(nameof(Romaji)); } } }

    private string _english = "…";
    public string English { get => _english; set { if (_english != value) { _english = value; Raise(nameof(English)); Raise(nameof(IsError)); } } }

    public bool IsError => _english.StartsWith("[ERROR]", StringComparison.Ordinal);
    public string TimeText => Time.ToString("HH:mm:ss");

    public bool IsFinal;
    public int Seq;
    public DateTime LastTranslateUtc;

    public CaptionEntry Clone() => new() { Time = Time, Source = Source, Japanese = Japanese, Romaji = Romaji, English = _english, IsFinal = IsFinal };

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}