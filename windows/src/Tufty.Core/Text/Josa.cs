namespace Tufty.Core;

/// 韩语助词（多语言 L3，和 Mac 的 Josa.swift 一样）：名字后面的 이/가、은/는、을/를 看名字最后一个字有没有收音。
/// 文字表里写 {名字:이/가}；前一个是「有收音」用的，后一个是「没有收音」用的
public static class Josa
{
    /// 最后一个字有没有收音；null = 认不出（汉字、符号……）。Rieul：收音是 ㄹ
    public static (bool Batchim, bool Rieul)? Final(string word)
    {
        string t = word.Trim().TrimEnd('"', '\'', '“', '”', '‘', '’', ')', ']', '}', '」', '』', '>', '~', '!', '?', '.', '…');
        if (t.Length == 0) return null;
        char last = t[^1];
        int v = last;
        if (v is >= 0xAC00 and <= 0xD7A3)
        {
            int jong = (v - 0xAC00) % 28;
            return (jong != 0, jong == 8);
        }
        if (v is >= 0x3131 and <= 0x314E) return (true, v == 0x3139);
        if (v is >= 0x314F and <= 0x3163) return (false, false);
        if (last is >= '0' and <= '9')
        {
            int d = last - '0';
            bool[] b = [true, true, false, true, false, false, true, true, true, false];
            return (b[d], d is 1 or 7 or 8);
        }
        char c = char.ToLowerInvariant(last);
        if (c is >= 'a' and <= 'z')
        {
            if ("aeiouyw".Contains(c)) return (false, false);
            if (c == 'l') return (true, true);
            if ("mnkpbtdg".Contains(c)) return (true, false);
            return (false, false);
        }
        return null;
    }

    /// 按名字选助词。pair 是「有收音/没有收音」，比如 "이/가"。认不出就两个都写上：이(가)
    public static string Pick(string word, string pair)
    {
        var forms = pair.Split('/');
        if (forms.Length != 2) return pair;
        var (with, without) = (forms[0], forms[1]);
        if (Final(word) is not { } f) return with == "으로" ? "(으)로" : $"{with}({without})";
        if (with == "으로") return f.Batchim && !f.Rieul ? with : without;
        return f.Batchim ? with : without;
    }
}
