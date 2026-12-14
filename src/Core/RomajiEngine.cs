using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;
using MeCab;

namespace LiveRomaji.Core;

public enum RomajiMode { Auto, WindowsIme, MeCab }

public sealed class RomajiEngine : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly RomajiMode _requested;
    private readonly object _mecabLock = new();
    private MeCabTagger? _tagger;
    private bool _useIme, _probed;

    // Only true suffixes glue to the stem; everything else is space-separated.
    private static readonly HashSet<string> Suffix = new()
    {
        "て","で","っ","た","だ","まし","ます","ました","ません","でした","たい","たし","たくない",
        "ない","なかった","ぬ","ん","れる","られる","せる","させる","う","よう","まい",
        "ちゃ","じゃ","たり","だり","てい","てる","でい","でる"
    };

    public string EngineName => _useIme ? "Windows IME" : "MeCab (IPADIC)";

    public RomajiEngine(RomajiMode mode, Dispatcher dispatcher) { _requested = mode; _dispatcher = dispatcher; }

    public async Task InitAsync()
    {
        if (_probed) return;
        _probed = true;
        if (_requested == RomajiMode.WindowsIme)
            _useIme = await _dispatcher.InvokeAsync(ProbeIme).Task;
        if (!_useIme) _ = Task.Run(() => { try { lock (_mecabLock) EnsureTagger(); } catch { } });
    }

    public async Task<string> ConvertAsync(string japanese)
    {
        if (string.IsNullOrWhiteSpace(japanese)) return "";
        if (!_probed) await InitAsync();
        if (_useIme)
        {
            try { return await _dispatcher.InvokeAsync(() => ImeConvert(japanese)).Task; }
            catch { _useIme = false; }
        }
        return await Task.Run(() => MeCabConvert(japanese));
    }

    private static bool ProbeIme()
    {
        try
        {
            var words = global::Windows.Globalization.JapanesePhoneticAnalyzer.GetWords("日本語を変換する");
            foreach (var w in words)
                if (w.YomiText.Length > 0 && w.YomiText != w.DisplayText && !TextUtil.HasKanji(w.YomiText)) return true;
            return false;
        }
        catch { return false; }
    }

    private static string ImeConvert(string text)
    {
        var sb = new StringBuilder();
        bool prevOpen = false;
        for (int off = 0; off < text.Length; off += 90)
        {
            var chunk = text.Substring(off, Math.Min(90, text.Length - off));
            var words = global::Windows.Globalization.JapanesePhoneticAnalyzer.GetWords(chunk);
            foreach (var w in words)
            {
                string display = w.DisplayText;
                if (display.Length == 0) continue;
                string rom = display switch
                {
                    "は" => "wa", "へ" => "e", "を" => "o",
                    _ => KanaRomaji.Convert(w.YomiText.Length > 0 && !TextUtil.HasKanji(w.YomiText) ? w.YomiText : display)
                };
                rom = KanaRomaji.MapPunctuation(rom);
                if (rom.Length == 0) continue;

                bool isPunct = display.Length == 1 && !char.IsLetterOrDigit(display[0]);
                bool attach = isPunct || prevOpen || Suffix.Contains(display);
                if (sb.Length > 0 && !attach) sb.Append(' ');
                sb.Append(rom);
                prevOpen = display is "「" or "『" or "（";
            }
        }
        return Clean(sb);
    }

    private string MeCabConvert(string text)
    {
        lock (_mecabLock)
        {
            var tagger = EnsureTagger();
            var sb = new StringBuilder();
            string prevPos = "", prevPos1 = "";
            bool prevOpen = false;
            foreach (var node in tagger.ParseToNodes(text))
            {
                if (node.CharType == 0) continue;
                var f = node.Feature.Split(',');
                string pos = f.Length > 0 ? f[0] : "";
                string pos1 = f.Length > 1 ? f[1] : "";
                if (pos == "記号" && pos1 == "空白") continue;

                string reading = f.Length > 8 && f[8] != "*" ? f[8]
                               : f.Length > 7 && f[7] != "*" ? f[7] : node.Surface;
                string rom = node.Surface == "を" ? "o" : KanaRomaji.Convert(reading);
                rom = KanaRomaji.MapPunctuation(rom);
                if (rom.Length == 0) continue;

                bool attach =
                    pos == "記号" ||
                    pos1 == "接尾" || pos1 == "非自立" ||
                    prevPos1 == "接頭" ||
                    prevOpen ||
                    (Suffix.Contains(node.Surface) && prevPos is "動詞" or "形容詞" or "助動詞");

                if (sb.Length > 0 && !attach) sb.Append(' ');
                sb.Append(rom);
                prevPos = pos; prevPos1 = pos1;
                prevOpen = pos == "記号" && pos1 == "括弧開";
            }
            return Clean(sb);
        }
    }

    private MeCabTagger EnsureTagger()
    {
        if (_tagger != null) return _tagger;
        string dic = Path.Combine(AppContext.BaseDirectory, "dic");
        if (!Directory.Exists(dic))
            throw new DirectoryNotFoundException("MeCab 'dic' folder missing next to exe. Rebuild with start.bat.");
        _tagger = MeCabTagger.Create(new MeCabParam { DicDir = dic });
        return _tagger;
    }

    private static string Clean(StringBuilder sb)
    {
        var s = sb.ToString();
        while (s.Contains("  ")) s = s.Replace("  ", " ");
        return s.Replace(" ,", ",").Replace(" .", ".").Trim();
    }

    public void Dispose() => (_tagger as IDisposable)?.Dispose();
}