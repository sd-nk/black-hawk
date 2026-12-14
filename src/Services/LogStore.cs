using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LiveRomaji.Models;

namespace LiveRomaji.Services;

/// Append-only JSONL log in %APPDATA%\LiveRomaji\logs (survives rebuilds of publish\).
public sealed class LogStore
{
    private const int MaxLoad = 3000;
    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private sealed record Line(string t, string jp, string rj, string en);

    public LogStore()
    {
        _path = Path.Combine(AppSettings.DataDir, "logs", "captions.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
    }

    public List<CaptionEntry> Load()
    {
        var list = new List<CaptionEntry>();
        try
        {
            if (!File.Exists(_path)) return list;
            foreach (var line in File.ReadLines(_path))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    var d = JsonSerializer.Deserialize<Line>(line);
                    if (d is null) continue;
                    DateTime.TryParse(d.t, out var t);
                    list.Add(new CaptionEntry { Time = t, Japanese = d.jp, Romaji = d.rj, English = d.en });
                }
                catch { /* skip malformed line */ }
            }
            if (list.Count > MaxLoad) list.RemoveRange(0, list.Count - MaxLoad);
        }
        catch { /* unreadable log -> start empty */ }
        return list;
    }

    public async Task AppendAsync(CaptionEntry e)
    {
        var json = JsonSerializer.Serialize(new Line(e.Time.ToString("o"), e.Japanese, e.Romaji, e.English));
        await _gate.WaitAsync().ConfigureAwait(false);
        try { await File.AppendAllTextAsync(_path, json + "\n").ConfigureAwait(false); }
        catch { /* best effort */ }
        finally { _gate.Release(); }
    }

    public async Task ClearAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { File.WriteAllText(_path, ""); }
        catch { /* best effort */ }
        finally { _gate.Release(); }
    }
}