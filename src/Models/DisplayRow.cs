using System;
using System.ComponentModel;

namespace LiveRomaji.Models;

public sealed class DisplayRow : INotifyPropertyChanged
{
    private readonly CaptionEntry _entry;
    private readonly PropertyChangedEventHandler _handler;
    private bool _romaji;
    private bool _frozen;

    public DisplayRow(CaptionEntry entry, bool romaji)
    {
        _entry = entry;
        _romaji = romaji;
        _handler = (_, _) =>
        {
            if (_frozen) return;
            Raise(nameof(Left)); Raise(nameof(Japanese)); Raise(nameof(English)); Raise(nameof(IsError));
        };
        _entry.PropertyChanged += _handler;
    }

    public CaptionEntry Entry => _entry;
    public bool IsMic => _entry.Source == SourceKind.Mic;
    public string TimeText => _entry.Time.ToString("HH:mm:ss");
    public string Japanese => _entry.Japanese;
    public string Left => _romaji ? _entry.Romaji : _entry.Japanese;
    public string English => _entry.English;
    public bool IsError => _entry.IsError;

    public bool Frozen
    {
        get => _frozen;
        set { _frozen = value; if (!value) { Raise(nameof(Left)); Raise(nameof(Japanese)); Raise(nameof(English)); Raise(nameof(IsError)); } }
    }

    public void SetRomaji(bool on) { if (_romaji != on) { _romaji = on; if (!_frozen) Raise(nameof(Left)); } }
    public void Detach() => _entry.PropertyChanged -= _handler;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}