using System.Text.RegularExpressions;

namespace GroundPilot.Core;

public sealed record CalculationTransfer(string? Calculation)
{
    public static CalculationTransfer? Parse(string text)
    {
        var match = Regex.Match(text.Trim().TrimEnd('.', '!', '?'),
            @"^(?:(?<calculation>(?:calculate|compute|solve) [0-9]{1,4}\s*(?:[+*x-]|plus|minus|times)\s*[0-9]{1,4})(?:,?\s+(?:and\s+then|and|then)\s+))?(?:copy|insert|put|write) (?:the )?(?:calculation )?result (?:in|into|to) (?:the |this )?(?:disposable )?(?:notepad(?: document)?|document|note)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success) return null;
        var calculation = match.Groups["calculation"];
        return new(calculation.Success ? calculation.Value : null);
    }

    public static bool IsSafeNumber(string value) =>
        Regex.IsMatch(value, @"\A-?[0-9]{1,8}\z", RegexOptions.CultureInvariant);
}
