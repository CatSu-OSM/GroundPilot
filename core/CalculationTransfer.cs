using System.Globalization;
using System.Text.RegularExpressions;

namespace GroundPilot.Core;

public enum CalculationDestination { Notepad, Unspecified }

public sealed record CalculationTransfer(string? Calculation)
{
    private static readonly string[] Numbers = "zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty".Split();
    public CalculationDestination Destination { get; init; } = CalculationDestination.Notepad;

    public static CalculationTransfer? Parse(string text)
    {
        text = text.Trim().TrimEnd('.', '!', '?');
        if (text.Length > 240 || text.Any(char.IsControl)) return null;
        var match = Regex.Match(text,
            @"^(?:(?<calculation>(?:calculate|compute|solve) (?:[0-9]{1,4}|[a-z]+)\s*(?:[+*x-]|plus|minus|times)\s*(?:[0-9]{1,4}|[a-z]+))(?:,?\s+(?:and\s+then|and|then)\s+))?(?:copy|insert|put|write) (?:the )?(?:calculation )?(?:result|answer) (?:in|into|to) (?<destination>(?:the |this )?(?:disposable )?(?:note\s?pad(?: document)?|document|note)|(?:a |my )document)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success) return null;
        var calculation = match.Groups["calculation"];
        string? normalized = calculation.Success ? Regex.Replace(calculation.Value, @"\b[a-z]+\b", word =>
        {
            int number = Array.IndexOf(Numbers, word.Value.ToLowerInvariant());
            return number < 0 ? word.Value : number.ToString(CultureInfo.InvariantCulture);
        }, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) : null;
        if (normalized != null && !Regex.IsMatch(normalized, @"^(calculate|compute|solve) [0-9]{1,4}\s*(?:[+*x-]|plus|minus|times)\s*[0-9]{1,4}$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;

        string destination = match.Groups["destination"].Value;
        return new(normalized)
        {
            Destination = destination.Equals("a document", StringComparison.OrdinalIgnoreCase) ||
                destination.Equals("my document", StringComparison.OrdinalIgnoreCase)
                    ? CalculationDestination.Unspecified : CalculationDestination.Notepad
        };
    }

    public static bool VerifyCalculatorOperator(TaskStep step, string display, string expression)
    {
        if (step.Op != Operation.Calculate || display != step.Expected) return false;
        string? operation = step.Argument switch
        {
            "plusButton" => @"(?:\+|plus\b)",
            "minusButton" => @"(?:[-−]|minus\b)",
            "multiplyButton" => @"(?:[×*]|times\b|multiply\b)",
            _ => null
        };
        if (operation is null || !IsSafeNumber(step.Before)) return false;
        string accessibleExpression = expression.Replace(",", "").Trim();
        return Regex.IsMatch(accessibleExpression, @"\A[^\d+×*−-]*" + Regex.Escape(step.Before) + @"\s*" +
            operation + @"(?=\s|\(|\z)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public static bool IsSafeNumber(string value) =>
        Regex.IsMatch(value, @"\A-?[0-9]{1,8}\z", RegexOptions.CultureInvariant);
}
