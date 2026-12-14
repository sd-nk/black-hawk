using System.Text;

namespace LiveRomaji.Core;

public static class TextUtil
{
    public static bool HasJapanese(string s)
    {
        foreach (var c in s)
            if ((c >= '\u3040' && c <= '\u30FF') || (c >= '\u4E00' && c <= '\u9FFF') || (c >= '\u3400' && c <= '\u4DBF'))
                return true;
        return false;
    }

    public static bool HasKanji(string s)
    {
        foreach (var c in s)
            if ((c >= '\u4E00' && c <= '\u9FFF') || (c >= '\u3400' && c <= '\u4DBF')) return true;
        return false;
    }

    public static bool HasLetterOrDigit(string s)
    {
        foreach (var c in s) if (char.IsLetterOrDigit(c)) return true;
        return false;
    }

    // Reference-style: long lines become sentences; short lines are merged (not split).
    public static string NormalizeCaptions(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        raw = raw.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\u200B", "").Replace("\uFEFF", "");
        var lines = raw.Split('\n');
        var sb = new StringBuilder();
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0) continue;
            sb.Append(line);
            if (i < lines.Length - 1)
            {
                bool cj = HasJapanese(line);
                if (Encoding.UTF8.GetByteCount(line) >= 40) sb.Append(cj ? '。' : '.');
                else sb.Append(cj ? '、' : ' ');
            }
        }
        return sb.ToString().Trim();
    }
}