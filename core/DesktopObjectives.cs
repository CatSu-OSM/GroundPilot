using System.Text.RegularExpressions;

namespace GroundPilot.Core;

public enum DesktopOperation { DiscoverApplication, LocateWindow, LaunchAuthorizedApplication, ActivateWindow, ObserveWindow, SwitchApplication }

public sealed record DesktopObjective(DesktopOperation Operation, string? Application = null)
{
    public static DesktopObjective? Parse(string input)
    {
        var text = input.Trim().TrimEnd('.', '?', '!').TrimEnd();
        if (Regex.IsMatch(text, @"^(what (applications|apps|windows) (are open|can you see)|what can you see on (my|the) desktop|list (open )?(apps|applications|windows)|discover applications)$", RegexOptions.IgnoreCase))
            return new(DesktopOperation.DiscoverApplication);
        if (Regex.IsMatch(text, @"^(what (application|app|window) (am I using|is active)|inspect (the )?(active|foreground) (window|app))$", RegexOptions.IgnoreCase))
            return new(DesktopOperation.ObserveWindow);
        if (Regex.IsMatch(text, @"^(go back to|return to|switch (back )?to) (the )?previous (application|app|window)$", RegexOptions.IgnoreCase))
            return new(DesktopOperation.SwitchApplication);
        var match = Regex.Match(text, @"^(open|launch|switch to|activate|focus|find|locate)\s+([\p{L}\p{N}][\p{L}\p{N} .&_-]{0,79})$", RegexOptions.IgnoreCase);
        if (!match.Success) return null;
        return new(match.Groups[1].Value.ToLowerInvariant() switch
        {
            "open" or "launch" => DesktopOperation.LaunchAuthorizedApplication,
            "switch to" => DesktopOperation.SwitchApplication,
            "activate" or "focus" => DesktopOperation.ActivateWindow,
            _ => DesktopOperation.LocateWindow
        }, match.Groups[2].Value.Trim());
    }
}
