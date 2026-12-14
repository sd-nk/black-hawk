using System.Collections.Generic;
using System.Text;

namespace LiveRomaji.Core;

/// Kana (hiragana or katakana) -> modified Hepburn romaji with macrons.
/// Handles combos (キャ/シャ/ファ...), sokuon っ (tch before ch), long ー, n' before vowels/y.
public static class KanaRomaji
{
    private static readonly Dictionary<string, string> Combos = new()
    {
        ["キャ"]="kya",["キュ"]="kyu",["キョ"]="kyo",["キェ"]="kye",
        ["シャ"]="sha",["シュ"]="shu",["ショ"]="sho",["シェ"]="she",
        ["チャ"]="cha",["チュ"]="chu",["チョ"]="cho",["チェ"]="che",
        ["ニャ"]="nya",["ニュ"]="nyu",["ニョ"]="nyo",["ニェ"]="nye",
        ["ヒャ"]="hya",["ヒュ"]="hyu",["ヒョ"]="hyo",["ヒェ"]="hye",
        ["ミャ"]="mya",["ミュ"]="myu",["ミョ"]="myo",
        ["リャ"]="rya",["リュ"]="ryu",["リョ"]="ryo",["リェ"]="rye",
        ["ギャ"]="gya",["ギュ"]="gyu",["ギョ"]="gyo",["ギェ"]="gye",
        ["ジャ"]="ja",["ジュ"]="ju",["ジョ"]="jo",["ジェ"]="je",
        ["ヂャ"]="ja",["ヂュ"]="ju",["ヂョ"]="jo",
        ["ビャ"]="bya",["ビュ"]="byu",["ビョ"]="byo",["ビェ"]="bye",
        ["ピャ"]="pya",["ピュ"]="pyu",["ピョ"]="pyo",["ピェ"]="pye",
        ["ファ"]="fa",["フィ"]="fi",["フェ"]="fe",["フォ"]="fo",["フュ"]="fyu",
        ["ウィ"]="wi",["ウェ"]="we",["ウォ"]="wo",
        ["ツァ"]="tsa",["ツィ"]="tsi",["ツェ"]="tse",["ツォ"]="tso",
        ["ティ"]="ti",["トゥ"]="tu",["ディ"]="di",["ドゥ"]="du",
        ["ヴァ"]="va",["ヴィ"]="vi",["ヴェ"]="ve",["ヴォ"]="vo",["ヴュ"]="vyu",
        ["スィ"]="si",["ズィ"]="zi",
    };

    private static readonly Dictionary<char, string> Singles = new()
    {
        ['ア']="a",['イ']="i",['ウ']="u",['エ']="e",['オ']="o",
        ['カ']="ka",['キ']="ki",['ク']="ku",['ケ']="ke",['コ']="ko",
        ['サ']="sa",['シ']="shi",['ス']="su",['セ']="se",['ソ']="so",
        ['タ']="ta",['チ']="chi",['ツ']="tsu",['テ']="te",['ト']="to",
        ['ナ']="na",['ニ']="ni",['ヌ']="nu",['ネ']="ne",['ノ']="no",
        ['ハ']="ha",['ヒ']="hi",['フ']="fu",['ヘ']="he",['ホ']="ho",
        ['マ']="ma",['ミ']="mi",['ム']="mu",['メ']="me",['モ']="mo",
        ['ヤ']="ya",['ユ']="yu",['ヨ']="yo",
        ['ラ']="ra",['リ']="ri",['ル']="ru",['レ']="re",['ロ']="ro",
        ['ワ']="wa",['ヲ']="wo",['ン']="n",
        ['ガ']="ga",['ギ']="gi",['グ']="gu",['ゲ']="ge",['ゴ']="go",
        ['ザ']="za",['ジ']="ji",['ズ']="zu",['ゼ']="ze",['ゾ']="zo",
        ['ダ']="da",['ヂ']="ji",['ヅ']="zu",['デ']="de",['ド']="do",
        ['バ']="ba",['ビ']="bi",['ブ']="bu",['ベ']="be",['ボ']="bo",
        ['パ']="pa",['ピ']="pi",['プ']="pu",['ペ']="pe",['ポ']="po",
        ['ヴ']="vu",['ァ']="a",['ィ']="i",['ゥ']="u",['ェ']="e",['ォ']="o",
        ['ヵ']="ka",['ヶ']="ke",
    };

    private static readonly HashSet<char> VowelFollowers = new("アイウエオヤユヨァィゥェォ");

    private static readonly Dictionary<char, char> Macron = new()
    { ['a']='ā', ['i']='ī', ['u']='ū', ['e']='ē', ['o']='ō' };

    public static string Convert(string input)
    {
        if (string.IsNullOrEmpty(input)) return "";
        string s = ToKatakana(input);
        var sb = new StringBuilder(s.Length * 2);
        bool doubleNext = false;
        int i = 0;

        while (i < s.Length)
        {
            char c = s[i];

            if (c == 'ッ') { doubleNext = true; i++; continue; }

            if (c == 'ー')
            {
                if (sb.Length > 0 && Macron.TryGetValue(sb[^1], out var m)) sb[^1] = m;
                i++; continue;
            }

            string rom;
            if (i + 1 < s.Length && Combos.TryGetValue(s.Substring(i, 2), out var combo))
            { rom = combo; i += 2; }
            else
            { rom = Singles.TryGetValue(c, out var single) ? single : c.ToString(); i += 1; }

            if (c == 'ン' && i < s.Length && VowelFollowers.Contains(s[i])) rom = "n'";

            if (doubleNext)
            {
                if (rom.Length > 0 && rom[0] is >= 'a' and <= 'z' &&
                    rom[0] is not ('a' or 'i' or 'u' or 'e' or 'o'))
                    sb.Append(rom.StartsWith("ch", System.StringComparison.Ordinal) ? 't' : rom[0]);
                doubleNext = false;
            }

            sb.Append(rom);
        }

        var r = sb.ToString();
        // Hepburn long vowels within a single token (とう->tō, おお->ō, ふう->fū...).
        if (r.Length >= 3)
            r = r.Replace("ou", "ō").Replace("oo", "ō").Replace("uu", "ū")
                 .Replace("aa", "ā").Replace("ii", "ī").Replace("ee", "ē");
        return r;
    }

    public static string MapPunctuation(string s) => s
        .Replace('、', ',').Replace('。', '.').Replace('・', ' ')
        .Replace('！', '!').Replace('？', '?').Replace('　', ' ')
        .Replace('「', '"').Replace('」', '"').Replace('『', '"').Replace('』', '"')
        .Replace('（', '(').Replace('）', ')').Replace('：', ':').Replace('；', ';');

    private static string ToKatakana(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
            sb.Append(c is >= '\u3041' and <= '\u3096' ? (char)(c + 0x60) : c);
        return sb.ToString();
    }
}