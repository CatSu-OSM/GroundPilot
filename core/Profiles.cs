using System.Text.RegularExpressions;

namespace GroundPilot.Core;

public sealed record AppProfile(
    string ProfileId,
    string DisplayName,
    string VerifiedExecutable,
    string? PackageFamily,
    string[] PermittedControlTypes,
    string[] SupportedPatterns,
    ActionRisk[] PermittedCategories,
    string[] PermittedKeys,
    string[] WritableControlTypes,
    string[] ReadOnlyControlTypes,
    string[] RestrictedOperations,
    int MaxActions = 16,
    int MaxSeconds = 60,
    int SessionMinutes = 10,
    string[]? RequiredVerification = null,
    bool ReadOnly = false)
{
    public bool AllowsControlType(string kind) =>
        PermittedControlTypes.Any(k => k.Equals(kind, StringComparison.OrdinalIgnoreCase));

    public bool AllowsPattern(string pattern) =>
        SupportedPatterns.Any(p => p.Equals(pattern, StringComparison.OrdinalIgnoreCase));

    public bool AllowsCategory(ActionRisk risk) =>
        PermittedCategories.Contains(risk);

    public bool AllowsKey(string key) =>
        PermittedKeys.Any(k => k.Equals(key, StringComparison.OrdinalIgnoreCase));

    public bool IsWritableKind(string kind) =>
        !ReadOnly &&
        WritableControlTypes.Any(k => k.Equals(kind, StringComparison.OrdinalIgnoreCase)) &&
        !ReadOnlyControlTypes.Any(k => k.Equals(kind, StringComparison.OrdinalIgnoreCase));

    public bool IsRestrictedLabel(string? label, string? automationId = null)
    {
        if (string.IsNullOrWhiteSpace(label) && string.IsNullOrWhiteSpace(automationId))
            return false;
        string combined = $"{label} {automationId}";
        return RestrictedOperations.Any(op =>
            Regex.IsMatch(combined, $@"\b{Regex.Escape(op)}\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
    }
}

public sealed record AuthorizedSession(
    Guid SessionId,
    AppProfile Profile,
    long Window,
    int Process,
    long Started,
    int Owner,
    long OwnerStart,
    string VerifiedExe,
    string? WorkingFolder,
    DateTimeOffset ExpiresAt,
    int MaxActions,
    int MaxSeconds,
    bool BatchApproval,
    bool AllowWrite,
    int ActionsUsed = 0)
{
    public int RemainingActions => Math.Max(0, MaxActions - ActionsUsed);

    public bool IsActiveAt(DateTimeOffset now) =>
        SessionId != Guid.Empty &&
        Window != 0 &&
        Process > 0 &&
        ExpiresAt > now &&
        MaxActions is >= 1 and <= 32 &&
        MaxSeconds is >= 5 and <= 120;
}

public static class ProfileRegistry
{
    public static readonly string[] DefaultRestrictedKeywords =
    [
        "delete", "remove", "erase", "wipe", "destroy", "drop", "truncate",
        "submit", "send", "post", "publish", "upload", "email", "message",
        "pay", "purchase", "buy", "checkout", "transfer", "wire", "billing", "bank",
        "format", "reset", "factory", "install", "uninstall",
        "admin", "administrator", "elevate", "uac", "sudo", "registry", "firewall",
        "shell", "terminal", "powershell", "cmd", "execute", "run",
        "password", "passcode", "pin code", "credential", "token", "secret", "key", "login", "signin",
        "grant", "revoke", "permission", "security",
        "shutdown", "restart", "reboot", "sign out", "log off", "exit", "quit"
    ];

    public static AppProfile ReadOnlyDefault(string verifiedExe, string? packageFamily = null, string displayName = "Read-Only Window") =>
        new(
            ProfileId: "readonly-default",
            DisplayName: displayName,
            VerifiedExecutable: verifiedExe,
            PackageFamily: packageFamily,
            PermittedControlTypes: ["Button", "Edit", "CheckBox", "RadioButton", "Slider", "List", "ListItem", "Tab", "TabItem", "Menu", "MenuItem", "ComboBox", "Text", "Document", "Tree", "TreeItem", "DataGrid"],
            SupportedPatterns: ["Value", "RangeValue", "Toggle", "Selection", "SelectionItem", "ExpandCollapse", "Text"],
            PermittedCategories: [ActionRisk.ReadOnly],
            PermittedKeys: [],
            WritableControlTypes: [],
            ReadOnlyControlTypes: ["Button", "Edit", "CheckBox", "RadioButton", "Slider", "List", "ListItem", "Tab", "TabItem", "Menu", "MenuItem", "ComboBox", "Text", "Document"],
            RestrictedOperations: DefaultRestrictedKeywords,
            MaxActions: 8,
            MaxSeconds: 30,
            SessionMinutes: 10,
            RequiredVerification: ["semantic"],
            ReadOnly: true);

    public static AppProfile SupervisedControls(string profileId, string displayName, string verifiedExe, string? packageFamily = null, bool allowWrite = true) =>
        new(
            ProfileId: profileId,
            DisplayName: displayName,
            VerifiedExecutable: verifiedExe,
            PackageFamily: packageFamily,
            PermittedControlTypes: ["Button", "Edit", "CheckBox", "RadioButton", "Slider", "List", "ListItem", "Tab", "TabItem", "Menu", "MenuItem", "ComboBox", "Text", "Document"],
            SupportedPatterns: ["Invoke", "Value", "RangeValue", "Toggle", "ExpandCollapse", "Selection", "SelectionItem", "Text"],
            PermittedCategories: allowWrite ? [ActionRisk.ReadOnly, ActionRisk.Navigation, ActionRisk.Edit] : [ActionRisk.ReadOnly, ActionRisk.Navigation],
            PermittedKeys: ["tab", "shift+tab", "escape"],
            WritableControlTypes: allowWrite ? ["Button", "Edit", "CheckBox", "RadioButton", "Slider", "ListItem", "TabItem", "MenuItem", "ComboBox"] : ["TabItem", "MenuItem", "ListItem"],
            ReadOnlyControlTypes: ["Text", "Image", "StatusBar", "TitleBar"],
            RestrictedOperations: DefaultRestrictedKeywords,
            MaxActions: 16,
            MaxSeconds: 60,
            SessionMinutes: 10,
            RequiredVerification: ["semantic"],
            ReadOnly: !allowWrite);

    public static bool VerifyIdentity(AppProfile profile, string actualExe, string? actualPackageFamily = null)
    {
        if (string.IsNullOrWhiteSpace(profile.VerifiedExecutable) || string.IsNullOrWhiteSpace(actualExe))
            return false;
        if (!string.Equals(profile.VerifiedExecutable, actualExe, StringComparison.OrdinalIgnoreCase))
            return false;
        if (profile.PackageFamily != null &&
            !string.Equals(profile.PackageFamily, actualPackageFamily, StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }
}
