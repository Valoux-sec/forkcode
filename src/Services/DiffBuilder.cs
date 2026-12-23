using ForkCode.Models;

namespace ForkCode.Services;

/// <summary>Satır bazlı diff (LCS). Büyük dosyalarda ortak baş/son kırpılıp ortası karşılaştırılır.</summary>
public static class DiffBuilder
{
    private const int Context = 3;
    private const int MaxLcsCells = 4_000_000;
    private const int MaxShownLines = 600;

    public static (List<DiffLine> lines, int added, int removed) Build(string? oldText, string newText)
    {
        var a = Split(oldText ?? "");
        var b = Split(newText);
        if (oldText is null) a = [];

        // Ortak baş/son
        int pre = 0;
        while (pre < a.Length && pre < b.Length && a[pre] == b[pre]) pre++;
        int suf = 0;
        while (suf < a.Length - pre && suf < b.Length - pre && a[a.Length - 1 - suf] == b[b.Length - 1 - suf]) suf++;

        var ops = new List<(DiffKind k, int ai, int bi)>();
        for (int i = 0; i < pre; i++) ops.Add((DiffKind.Context, i, i));

        int an = a.Length - pre - suf, bn = b.Length - pre - suf;
        if ((long)an * bn <= MaxLcsCells)
        {
            var dp = new int[an + 1, bn + 1];
            for (int i = an - 1; i >= 0; i--)
                for (int j = bn - 1; j >= 0; j--)
                    dp[i, j] = a[pre + i] == b[pre + j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);
            int x = 0, y = 0;
            while (x < an || y < bn)
            {
                if (x < an && y < bn && a[pre + x] == b[pre + y]) { ops.Add((DiffKind.Context, pre + x, pre + y)); x++; y++; }
                else if (y < bn && (x >= an || dp[x, y + 1] >= dp[x + 1, y])) { ops.Add((DiffKind.Add, -1, pre + y)); y++; }
                else { ops.Add((DiffKind.Del, pre + x, -1)); x++; }
            }
        }
        else
        {
            for (int i = 0; i < an; i++) ops.Add((DiffKind.Del, pre + i, -1));
            for (int j = 0; j < bn; j++) ops.Add((DiffKind.Add, -1, pre + j));
        }
        for (int i = 0; i < suf; i++) ops.Add((DiffKind.Context, a.Length - suf + i, b.Length - suf + i));

        int added = ops.Count(o => o.k == DiffKind.Add), removed = ops.Count(o => o.k == DiffKind.Del);

        // Sadece değişikliklerin etrafındaki bağlamı göster
        var keep = new bool[ops.Count];
        for (int i = 0; i < ops.Count; i++)
            if (ops[i].k != DiffKind.Context)
                for (int j = Math.Max(0, i - Context); j <= Math.Min(ops.Count - 1, i + Context); j++) keep[j] = true;

        var result = new List<DiffLine>();
        bool gap = false;
        for (int i = 0; i < ops.Count && result.Count < MaxShownLines; i++)
        {
            if (!keep[i]) { gap = true; continue; }
            if (gap && result.Count > 0) result.Add(new DiffLine(DiffKind.Gap, "⋯", "", ""));
            gap = false;
            var (k, ai, bi) = ops[i];
            string text = k == DiffKind.Del ? a[ai] : b[bi];
            result.Add(new DiffLine(k, text.Replace("\t", "    "), ai >= 0 ? (ai + 1).ToString() : "", bi >= 0 ? (bi + 1).ToString() : ""));
        }
        if (result.Count >= MaxShownLines) result.Add(new DiffLine(DiffKind.Gap, L.T("… (diff kısaltıldı)"), "", ""));
        return (result, added, removed);
    }

    private static string[] Split(string s) => s.Length == 0 ? [] : s.Replace("\r\n", "\n").Split('\n');
}
