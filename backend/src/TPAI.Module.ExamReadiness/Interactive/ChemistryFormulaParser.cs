namespace TPAI.Module.ExamReadiness.Interactive;

/// <summary>
/// Deterministic chemical formula parser supporting parentheses/brackets (e.g. Ca(OH)2, Fe2(SO4)3)
/// and exact atom-conservation & minimal-integer-ratio verification.
/// </summary>
public static class ChemistryFormulaParser
{
    public static bool TryParseFormula(string formula, out Dictionary<string, int> atoms, out string error)
    {
        atoms = new Dictionary<string, int>(StringComparer.Ordinal);
        error = "";
        if (string.IsNullOrWhiteSpace(formula) || formula.Length > 64)
        {
            error = "Công thức hóa học trống hoặc quá dài.";
            return false;
        }

        var s = formula.Trim();
        var stack = new Stack<Dictionary<string, int>>();
        stack.Push(new Dictionary<string, int>(StringComparer.Ordinal));
        var i = 0;

        while (i < s.Length)
        {
            var c = s[i];
            if (c is '(' or '[')
            {
                if (stack.Count > 6)
                {
                    error = "Công thức lồng ngoặc quá sâu.";
                    return false;
                }
                stack.Push(new Dictionary<string, int>(StringComparer.Ordinal));
                i++;
            }
            else if (c is ')' or ']')
            {
                if (stack.Count <= 1)
                {
                    error = "Dấu ngoặc công thức hóa học không khớp.";
                    return false;
                }
                i++;
                var multiplier = ReadPositiveInt(s, ref i, defaultValue: 1, out var overflow);
                if (overflow || multiplier <= 0 || multiplier > 100)
                {
                    error = "Hệ số nhóm nguyên tử không hợp lệ.";
                    return false;
                }
                var group = stack.Pop();
                var parent = stack.Peek();
                foreach (var (el, count) in group)
                {
                    parent[el] = parent.GetValueOrDefault(el) + count * multiplier;
                }
            }
            else if (char.IsUpper(c))
            {
                var start = i++;
                while (i < s.Length && char.IsLower(s[i])) i++;
                var element = s[start..i];
                if (element.Length > 3)
                {
                    error = $"Ký hiệu nguyên tố không hợp lệ: {element}.";
                    return false;
                }
                var count = ReadPositiveInt(s, ref i, defaultValue: 1, out var overflow);
                if (overflow || count <= 0 || count > 200)
                {
                    error = $"Chỉ số nguyên tử không hợp lệ ở {element}.";
                    return false;
                }
                var top = stack.Peek();
                top[element] = top.GetValueOrDefault(element) + count;
            }
            else
            {
                error = $"Ký tự không hợp lệ '{c}' trong công thức '{formula}'.";
                return false;
            }
        }

        if (stack.Count != 1)
        {
            error = "Thiếu dấu đóng ngoặc trong công thức hóa học.";
            return false;
        }

        atoms = stack.Pop();
        if (atoms.Count == 0)
        {
            error = "Công thức hóa học không chứa nguyên tố nào.";
            return false;
        }
        return true;
    }

    public sealed record BalanceCheckResult(
        bool IsBalanced,
        bool IsMinimalRatio,
        Dictionary<string, int> LeftAtoms,
        Dictionary<string, int> RightAtoms,
        string? ErrorCode,
        string Message);

    public static BalanceCheckResult CheckEquationBalance(
        IReadOnlyList<string> reactantFormulas,
        IReadOnlyList<string> productFormulas,
        IReadOnlyList<int> coefficients,
        int maxCoefficient = 20)
    {
        var left = new Dictionary<string, int>(StringComparer.Ordinal);
        var right = new Dictionary<string, int>(StringComparer.Ordinal);

        if (reactantFormulas.Count == 0 || productFormulas.Count == 0)
            return new(false, false, left, right, "CHEMISTRY_INVALID_SPECIES", "Phương trình phải có ít nhất 1 chất tham gia và 1 sản phẩm.");

        var expectedCount = reactantFormulas.Count + productFormulas.Count;
        if (coefficients.Count != expectedCount)
            return new(false, false, left, right, "CHEMISTRY_COEFFICIENT_COUNT", "Số lượng hệ số không khớp số chất trong phương trình.");

        if (coefficients.Any(c => c <= 0 || c > maxCoefficient))
            return new(false, false, left, right, "CHEMISTRY_INVALID_COEFFICIENT", $"Mỗi hệ số cân bằng phải là số nguyên dương trong [1, {maxCoefficient}].");

        for (var i = 0; i < reactantFormulas.Count; i++)
        {
            if (!TryParseFormula(reactantFormulas[i], out var atoms, out var err))
                return new(false, false, left, right, "CHEMISTRY_INVALID_FORMULA", err);
            foreach (var (el, count) in atoms)
                left[el] = left.GetValueOrDefault(el) + count * coefficients[i];
        }

        for (var i = 0; i < productFormulas.Count; i++)
        {
            if (!TryParseFormula(productFormulas[i], out var atoms, out var err))
                return new(false, false, left, right, "CHEMISTRY_INVALID_FORMULA", err);
            var coeff = coefficients[reactantFormulas.Count + i];
            foreach (var (el, count) in atoms)
                right[el] = right.GetValueOrDefault(el) + count * coeff;
        }

        var allElements = left.Keys.Union(right.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToArray();
        var mismatched = new List<string>();
        foreach (var el in allElements)
        {
            var l = left.GetValueOrDefault(el);
            var r = right.GetValueOrDefault(el);
            if (l != r) mismatched.Add($"{el}: vế trái {l} ≠ vế phải {r}");
        }

        if (mismatched.Count > 0)
            return new(false, false, left, right, "CHEMISTRY_ATOMS_UNBALANCED",
                "Số nguyên tử chưa bảo toàn: " + string.Join("; ", mismatched) + ".");

        var gcd = coefficients.Aggregate(Gcd);
        if (gcd > 1)
            return new(true, false, left, right, "CHEMISTRY_NOT_MINIMAL_RATIO",
                $"Phương trình đã cân bằng nhưng các hệ số có thể rút gọn cho {gcd}.");

        return new(true, true, left, right, null, "Phương trình đã cân bằng nguyên tử chính xác và tối giản.");
    }

    private static int ReadPositiveInt(string s, ref int index, int defaultValue, out bool overflow)
    {
        overflow = false;
        if (index >= s.Length || !char.IsDigit(s[index])) return defaultValue;
        var val = 0;
        while (index < s.Length && char.IsDigit(s[index]))
        {
            var digit = s[index] - '0';
            if (val > 10000) { overflow = true; return 0; }
            val = val * 10 + digit;
            index++;
        }
        return val;
    }

    private static int Gcd(int a, int b)
    {
        a = Math.Abs(a);
        b = Math.Abs(b);
        while (b != 0)
        {
            var t = a % b;
            a = b;
            b = t;
        }
        return a == 0 ? 1 : a;
    }
}
