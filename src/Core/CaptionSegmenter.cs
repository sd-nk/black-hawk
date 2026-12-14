using System;
using System.Collections.Generic;
using System.Text;

namespace LiveRomaji.Core;

public readonly record struct Seg(string Text, bool Final);

/// Sentence-watermark segmenter: only never-seen sentences are added; the in-progress
/// tail is replaced each tick. Immune to caption rewrites, slides, and 2x speed.
public sealed class CaptionSegmenter
{
    private const int PartialGapMs = 300;
    private const int ChunkMinChars = 50;
    private const int TailMaxChars = 120;
    private const int IdleMs = 900;
    private const int MinFinalChars = 4;

    private static readonly char[] Eos = { '。', '．', '！', '？', '!', '?', '.' };

    private readonly HashSet<string> _seen = new();
    private readonly LinkedList<string> _recent = new();
    private string _chunk = "";
    private string _stream = "";
    private string _lastPartial = "";
    private string _lastEmitted = "";
    private DateTime _lastChange = DateTime.UtcNow;
    private DateTime _lastPartialEmit = DateTime.MinValue;

    public bool HasPending => (_chunk + _stream).Length > 0;

    public void Seed(string raw)
    {
        _seen.Clear(); _recent.Clear();
        _chunk = ""; _lastPartial = "";
        foreach (var piece in SplitKeep(raw))
        {
            if (EndsEos(piece)) MarkSeen(piece);
            else _stream = piece;
        }
        _lastChange = DateTime.UtcNow;
    }

    public void Reset() { _seen.Clear(); _recent.Clear(); _chunk = ""; _stream = ""; _lastPartial = ""; }

    public IEnumerable<Seg> Update(string raw, DateTime now)
    {
        if (raw.Length > 0) _lastChange = now;

        string tail = "";
        foreach (var piece in SplitKeep(raw))
        {
            if (!EndsEos(piece)) { tail = piece; continue; }
            string key = piece.Trim();
            if (key.Length == 0 || _seen.Contains(key) || IsNearDuplicate(key)) continue;
            MarkSeen(key);
            _chunk += piece;
        }
        _stream = tail;   // authoritative current sentence, replaced not appended

        if (_chunk.Length >= ChunkMinChars)
        {
            var f = Clean(_chunk);
            _chunk = "";
            if (f != null && f != _lastEmitted) { _lastEmitted = f; yield return new Seg(f, true); }
        }

        string cur = (_chunk + _stream).Trim();
        if (cur.Length >= MinFinalChars)
        {
            bool first = _lastPartial.Length == 0;
            if (cur != _lastPartial && (first || (now - _lastPartialEmit).TotalMilliseconds >= PartialGapMs))
            {
                _lastPartial = cur;
                _lastPartialEmit = now;
                yield return new Seg(cur, false);
            }
        }

        double gap = (now - _lastChange).TotalMilliseconds;
        if ((gap >= IdleMs && cur.Length > 0) || _stream.Length >= TailMaxChars)
        {
            var f = Clean(_chunk + _stream);
            _chunk = ""; _stream = ""; _lastPartial = "";
            if (f != null && f != _lastEmitted) { _lastEmitted = f; yield return new Seg(f, true); }
        }
    }

    private void MarkSeen(string key)
    {
        _seen.Add(key);
        _recent.AddLast(key);
        while (_recent.Count > 8) _recent.RemoveFirst();
        if (_seen.Count > 800) { _seen.Clear(); foreach (var r in _recent) _seen.Add(r); }
    }

    private bool IsNearDuplicate(string key)
    {
        foreach (var r in _recent)
            if (r.Length > 8 && (r.Contains(key) || key.Contains(r))) return true;
        return false;
    }

    private static bool EndsEos(string s)
    {
        var t = s.TrimEnd();
        return t.Length > 0 && Array.IndexOf(Eos, t[^1]) >= 0;
    }

    private static List<string> SplitKeep(string s)
    {
        var list = new List<string>();
        int start = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (Array.IndexOf(Eos, s[i]) >= 0) { list.Add(s[start..(i + 1)]); start = i + 1; }
        }
        if (start < s.Length) list.Add(s[start..]);
        return list;
    }

    private static string? Clean(string s)
    {
        s = s.Trim();
        while (s.Contains("  ")) s = s.Replace("  ", " ");
        var parts = SplitKeep(s);
        var sb = new StringBuilder();
        string prevSent = "";
        foreach (var p in parts)
        {
            string core = p.Trim().TrimEnd(Eos).Trim();
            if (core.Length == 0 || core == prevSent) continue;
            prevSent = core;
            sb.Append(p);
        }
        s = sb.ToString().Trim('、', '，', ',', ' ', '。', '.').Trim();
        if (s.Length < MinFinalChars || !TextUtil.HasLetterOrDigit(s)) return null;
        if (s.StartsWith("Ready to show live captions", StringComparison.OrdinalIgnoreCase)) return null;
        return s;
    }
}