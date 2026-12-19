using System.Globalization;
using System.Text.RegularExpressions;

namespace TPAI.Module.ExamReadiness.Academic;

// Restricted decimal substitutions only. No interpreter, callbacks or symbolic evaluation.
internal static class GradeNineMath
{
    const string Num = @"(-?\d{1,9}(?:[.,]\d{1,6})?)";
    static decimal Number(string value) => decimal.Parse(value.Replace(',', '.'), CultureInfo.InvariantCulture);
    static decimal N(Match m, int i) => Number(m.Groups[i].Value);

    public static IEnumerable<(string Code, string Claim)> Errors(string text)
    {
        var s = Regex.Replace(text.ToLowerInvariant().Replace("^2", "²").Replace("^{2}", "²")
            .Replace("−", "-").Replace(@"\times","×").Replace(@"\cdot","×").Replace(@"\delta","δ"),
            @"[\s$\\{}]", "");
        MatchCollection Find(string pattern) => Regex.Matches(s, pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(300));
        var equation = Num + @"x([+-]\d{1,6})y=" + Num;
        foreach (Match m in Find(equation + @"[;,]" + equation + @".{0,100}?x=" + Num + @"[,;](?:và)?y=" + Num))
        {
            var x = N(m,7);
            var y = N(m,8);
            if (N(m,1)*x + N(m,2)*y != N(m,3) || N(m,4)*x + N(m,5)*y != N(m,6))
                yield return ("SYSTEM", m.Value);
        }
        foreach (Match m in Find(@"(?<![\d+\-×*/.])(\d{1,6})[×*](\d{1,6})([+-]\d{1,6})[×*](\d{1,6})=(\d{1,12})(?![\d.,]\d|[+\-×*/])"))
            if (N(m,1)*N(m,2)+N(m,3)*N(m,4) != N(m,5)) yield return ("ARITHMETIC", m.Value);

        foreach (Match m in Find(@"(?<![\d+\-×*/.,])(\d{1,6})([×*+-])(\d{1,6})=(\d{1,12})(?![\d.,]\d|[\d+\-×*/²^])"))
        {
            var expected = m.Groups[2].Value switch
            {
                "+" => N(m,1)+N(m,3),
                "-" => N(m,1)-N(m,3),
                _ => N(m,1)*N(m,3)
            };
            if (expected != N(m,4)) yield return ("ARITHMETIC", m.Value);
        }

        foreach (Match m in Find(@"(?<![\d\-])x²([+-]\d{1,6})x([+-]\d{1,6})=0(?:có)?(vônghiệm|hainghiệm|nghiệmkép|nghiệm)(?::?(?:x[1₁]?=)?(-?\d{1,6})[,;](?:x[2₂]?=)?(-?\d{1,6}))?"))
        {
            var b = N(m,1);
            var c = N(m,2);
            var d = b*b - 4*c;
            if (m.Groups[3].Value != "nghiệm" && m.Groups[3].Value != (d < 0 ? "vônghiệm" : d == 0 ? "nghiệmkép" : "hainghiệm"))
                yield return ("ROOT_COUNT", m.Value);
            if (m.Groups[4].Success && (N(m,4)+N(m,5) != -b || N(m,4)*N(m,5) != c))
                yield return ("ROOTS", m.Value);
        }
        foreach (Match m in Find(@"δ=b²\+4ac|x[₁1]\+x[₂2]=b/a|x[₁1][×*.]?x[₂2]=-c/a"))
            yield return (m.Value.StartsWith('δ') ? "DELTA" : "VIETE", m.Value);

        foreach (Match m in Find("y=" + Num + @"x²((?:(?!y=-?\d+[.,]?\d*x²).){0,220})"))
        {
            var a = N(m,1);
            var tail = m.Groups[2].Value;
            foreach (Match point in Regex.Matches(tail, @"[a-z]\(" + Num + @"[;,]" + Num + @"\)(không)?thuộc"))
                if ((a*N(point,1)*N(point,1) == N(point,2)) == point.Groups[3].Success)
                    yield return ("POINT", point.Value);
            var table = Regex.Match(tail, @"x=\[([0-9.,-]+)\][,;]?y=\[([0-9.,-]+)\]");
            if (!table.Success) continue;
            var xs = table.Groups[1].Value.Split(',');
            var ys = table.Groups[2].Value.Split(',');
            if (xs.Length != ys.Length || xs.Zip(ys).Any(pair =>
                !Regex.IsMatch(pair.First, @"^-?\d{1,8}(\.\d{1,5})?$") ||
                !Regex.IsMatch(pair.Second, @"^-?\d{1,8}(\.\d{1,5})?$") ||
                a*Number(pair.First)*Number(pair.First) != Number(pair.Second)))
                yield return ("TABLE", table.Value);
        }
    }
}
