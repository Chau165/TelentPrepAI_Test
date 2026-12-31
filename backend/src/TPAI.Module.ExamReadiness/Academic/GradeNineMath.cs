using System.Globalization;
using System.Text.RegularExpressions;

namespace TPAI.Module.ExamReadiness.Academic;

// Restricted decimal substitutions only. No interpreter, callbacks or symbolic evaluation.
internal static class GradeNineMath
{
    const string Num = @"(-?\d{1,9}(?:[.,]\d{1,6})?)";
    static decimal Number(string value) => decimal.Parse(value.Replace(',', '.'), CultureInfo.InvariantCulture);
    static decimal N(Match m, int i) => Number(m.Groups[i].Value);

    // Parse whole numeric equalities before stripping TeX delimiters or whitespace.
    // A comma followed by whitespace separates equations, not decimal digits.
    static IEnumerable<(string Code, string Claim)> Arithmetic(string text)
    {
        var input = text.Replace('−', '-').Replace('÷', '/').Replace('×', '*').Replace('·', '*')
            .Replace(@"\times", "*").Replace(@"\cdot", "*").Replace(@"\div", "/")
            .Replace(@"\(", " ").Replace(@"\)", " ").Replace(@"\[", " ").Replace(@"\]", " ");
        input = Regex.Replace(input, @"\\[dt]?frac\s*\{([^{}\r\n]+)\}\s*\{([^{}\r\n]+)\}", "(($1)/($2))",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(300));
        input = Regex.Replace(input, @"(?m)^[ \t]*[-*][ \t]+(?=\S)", "",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(300));
        // Keep sentence punctuation and prose outside the expression.
        const string run = @"(?:[0-9()+*/=²³^?-]|[.,](?=[0-9])|[ \t])+";
        foreach (Match m in Regex.Matches(input, run, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(300)))
        {
            var expr = m.Value.Trim();
            if (!expr.Contains('=') || !expr.Any(char.IsAsciiDigit)) continue;
            // A wrong equality quoted only as a mistake to avoid (e.g. "Dễ sai nếu viết
            // (-7)^2=-49") is a distractor, not an assertion by the block.
            if (IsMistakeFramed(input, m.Index)) continue;
            var sides = expr.Split('=');
            // A symbolic prefix (x = ...) can introduce a complete numeric chain.
            if (sides[0].Length == 0) sides = sides[1..];
            if (sides.Length < 2) continue;
            if (m.Index > 0 && (!char.IsWhiteSpace(m.Value[0]) || expr[0] is '+' or '-' or '*' or '/') &&
                IsSymbolicPrefixChar(input[m.Index - 1])
                && !expr.StartsWith('='))
            {
                // e.g. "(x₁ - x₂)² = 9" matches ")² = 9" because x₂ is outside the numeric run.
                // Skip pure symbolic fragments, or drop only the trailing unbalanced fragment when a numeric chain follows.
                if (sides.Length >= 3 && HasUnmatchedClosingParen(sides[0]))
                    sides = sides[1..];
                else
                    continue;
            }
            var end = m.Index + m.Length;
            if (end < input.Length && !char.IsWhiteSpace(m.Value[^1]) &&
                (char.IsLetter(input[end]) || input[end] is '_' or '{')) continue;
            var values = new decimal[sides.Length];
            if (expr.Length > 256 || !sides.Select((side, i) => TryNumber(side, out values[i])).All(ok => ok))
                yield return ("ARITHMETIC_UNVERIFIED", expr);
            else if (values.Distinct().Count() > 1)
                yield return ("ARITHMETIC", expr);
        }
    }

    static bool IsMistakeFramed(string input, int index)
    {
        var start = Math.Max(0, index - 80);
        var window = input[start..index];
        var boundary = window.LastIndexOfAny(['.', '!', '?', ';', '\n']);
        if (boundary >= 0) window = window[(boundary + 1)..];
        return Regex.IsMatch(window,
            @"(?i)(dễ sai|hay sai|sai lầm|thường nhầm|hay nhầm|nhầm khi|không nên viết|đừng viết|tránh viết|viết sai|common mistake|common error|incorrectly|do not write|never write)",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    }

    static bool IsSymbolicPrefixChar(char ch) =>
        char.IsLetter(ch) || CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.OtherNumber ||
        ch is '_' or '}' or '\\';

    static bool HasUnmatchedClosingParen(string fragment)
    {
        var depth = 0;
        foreach (var ch in fragment)
        {
            if (ch == '(') depth++;
            else if (ch == ')' && --depth < 0) return true;
        }
        return false;
    }

    static bool TryNumber(string side, out decimal value)
    {
        var pos = 0;
        char Peek()
        {
            while (pos < side.Length && char.IsWhiteSpace(side[pos])) pos++;
            return pos < side.Length ? side[pos] : '\0';
        }
        decimal Factor()
        {
            var sign = Peek() is '+' or '-' && side[pos++] == '-' ? -1 : 1;
            decimal n;
            if (Peek() == '(')
            {
                pos++;
                n = Sum();
                if (Peek() != ')') throw new FormatException();
                pos++;
            }
            else
            {
                var start = pos;
                while (pos < side.Length && (char.IsAsciiDigit(side[pos]) || side[pos] is '.' or ',')) pos++;
                var token = side[start..pos];
                if (!Regex.IsMatch(token, @"^\d{1,12}(?:[.,]\d{1,6})?$")) throw new FormatException();
                n = Number(token);
            }
            if (Peek() is '²' or '³') n = side[pos++] == '²' ? n*n : n*n*n;
            else if (Peek() == '^' && pos+1 < side.Length && side[pos+1] is '2' or '3')
            {
                pos++;
                n = side[pos++] == '2' ? n*n : n*n*n;
            }
            return sign*n;
        }
        decimal Product()
        {
            var n = Factor();
            while (true)
            {
                var op = Peek();
                if (op == '(') n *= Factor();
                else if (op is '*' or '/') n = side[pos++] == '*' ? n*Factor() : n/Factor();
                else break;
            }
            return n;
        }
        decimal Sum()
        {
            var n = Product();
            while (Peek() is '+' or '-') n = side[pos++] == '+' ? n+Product() : n-Product();
            return n;
        }
        value = 0;
        try { value = Sum(); return Peek() == '\0'; }
        catch (Exception e) when (e is FormatException or ArithmeticException) { return false; }
    }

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
        foreach (var issue in Arithmetic(text)) yield return issue;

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
