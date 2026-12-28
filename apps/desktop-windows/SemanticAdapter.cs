using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed record SemanticCommand(AuthorizedSession Session, SemanticAction Action, bool Approved = false);

internal static class SemanticAdapter
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackageFamilyName(nint process, ref uint length, StringBuilder name);

    public static (string ExePath, string? PackageFamily, int OwnerPid, long OwnerStart) InspectWindowIdentity(WindowChoice window)
    {
        Desktop.RequireOrdinaryWindow(window);
        using var host = Process.GetProcessById(window.Process);
        using var process = AppScope.HostedOwner(window, host);
        string exe = process.MainModule?.FileName ?? throw new UnauthorizedAccessException("Cannot inspect executable path.");
        string? family = null;
        var sb = new StringBuilder(256);
        uint size = 256;
        if (GetPackageFamilyName(process.Handle, ref size, sb) == 0 && sb.Length > 0)
            family = sb.ToString();
        if (process.Id != host.Id && family is null)
            throw new UnauthorizedAccessException("The hosted process has no verified package identity.");
        return (exe, family, process.Id, process.StartTime.ToFileTimeUtc());
    }

    public static WorkerReply Handle(
        WorkerRequest request,
        SemanticCommand command,
        Observation current,
        Dictionary<string, AutomationElement> elements)
    {
        var session = command.Session;
        var (exe, family, ownerPid, ownerStart) = InspectWindowIdentity(request.Window);
        if (ownerPid != session.Owner || ownerStart != session.OwnerStart)
            throw new UnauthorizedAccessException("Application owner process changed.");

        if (!command.Approved || SemanticCapabilities.IsReadOnlyOp(command.Action.Op))
        {
            var readDecision = new PermissionBroker().CheckSemantic(
                session, current, current, command.Action, command.Approved, DateTimeOffset.UtcNow, exe, family);
            if (!readDecision.Allowed)
                throw new UnauthorizedAccessException(readDecision.Reason);
            return new(current);
        }

        if (request.Before == null)
            throw new UnauthorizedAccessException("Missing prior observation.");

        var decision = new PermissionBroker().CheckSemantic(
            session, request.Before, current, command.Action, command.Approved, DateTimeOffset.UtcNow, exe, family);
        if (!decision.Allowed)
            throw new UnauthorizedAccessException(decision.Reason);

        var target = current.Targets.Single(t => t.Id == command.Action.TargetId);
        var element = elements[target.Id];

        void VerifyBeforeDispatch()
        {
            if (Desktop.InputStamp != request.Stamp || !Desktop.IsCurrent(request.Window) || !Desktop.MatchesBounds(current))
                throw new InvalidOperationException("Input, focus, or window geometry changed.");
            var pt = Desktop.Center(target);
            if (!Desktop.Hit(request.Window, pt))
                throw new InvalidOperationException("Target control is obscured by another window.");
            var hit = AutomationElement.FromPoint(new System.Windows.Point(pt.X, pt.Y));
            for (int depth = 0; depth < 5 && hit != null; depth++)
            {
                if (Automation.Compare(element, hit)) return;
                if (hit.Current.ControlType != ControlType.Text && hit.Current.ControlType != ControlType.Image) break;
                hit = TreeWalker.ControlViewWalker.GetParent(hit);
            }
            throw new InvalidOperationException("Target hit-test verification failed.");
        }

        var op = command.Action.Op;
        VerifyBeforeDispatch();

        long dispatched = Stopwatch.GetTimestamp();
        switch (op)
        {
            case SemanticOp.Focus:
                element.SetFocus();
                break;

            case SemanticOp.Invoke:
            case SemanticOp.NavigateMenu:
                if (element.TryGetCurrentPattern(InvokePattern.Pattern, out var invoke))
                {
                    ((InvokePattern)invoke).Invoke();
                }
                else if (element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var ecMenu))
                {
                    var pattern = (ExpandCollapsePattern)ecMenu;
                    if (pattern.Current.ExpandCollapseState == ExpandCollapseState.Collapsed)
                        pattern.Expand();
                    else
                        pattern.Collapse();
                }
                else throw new InvalidOperationException("Control does not support Invoke or ExpandCollapse.");
                break;

            case SemanticOp.Expand:
                ((ExpandCollapsePattern)element.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
                break;

            case SemanticOp.Collapse:
                ((ExpandCollapsePattern)element.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();
                break;

            case SemanticOp.SelectItem:
                ((SelectionItemPattern)element.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                break;

            case SemanticOp.SetValue:
                var vp = (ValuePattern)element.GetCurrentPattern(ValuePattern.Pattern);
                if (vp.Current.IsReadOnly) throw new UnauthorizedAccessException("Control is read-only.");
                vp.SetValue(command.Action.Value!);
                break;

            case SemanticOp.SetSlider:
                double sliderVal = double.Parse(command.Action.Value!, CultureInfo.InvariantCulture);
                if (element.TryGetCurrentPattern(RangeValuePattern.Pattern, out var rangeObj))
                    ((RangeValuePattern)rangeObj).SetValue(sliderVal);
                else
                {
                    var sliderVp = (ValuePattern)element.GetCurrentPattern(ValuePattern.Pattern);
                    if (sliderVp.Current.IsReadOnly) throw new UnauthorizedAccessException("Slider is read-only.");
                    sliderVp.SetValue(sliderVal.ToString(CultureInfo.InvariantCulture));
                }
                break;

            case SemanticOp.Toggle:
                ((TogglePattern)element.GetCurrentPattern(TogglePattern.Pattern)).Toggle();
                break;

            default:
                throw new UnauthorizedAccessException($"Unsupported semantic execution op: {op}");
        }

        return new(current, DispatchTicks: dispatched, OperationMs: Stopwatch.GetElapsedTime(dispatched).TotalMilliseconds);
    }
}
