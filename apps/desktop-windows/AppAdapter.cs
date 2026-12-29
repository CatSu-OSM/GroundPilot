using System.Diagnostics;
using System.Windows.Automation;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal record TaskCommand(TaskPlan Plan, int Index, StepApproval? Approval = null, bool RequireEmptyDocument = false);
internal record Evidence(string State, bool Selected = false, string Extra = "", bool Menu = false, bool Saved = false,
    bool EmptyDocument = false);

internal static class AppAdapter
{
    // Runs only in the disposable UIA process. The host owns input arbitration.
    public static WorkerReply Handle(WorkerRequest request, TaskCommand command, Observation current,
        Dictionary<string,AutomationElement> elements)
    {
        var plan = command.Plan;
        var scope = plan.Scope;
        AppScope.Validate(scope,request.Window);
        var step = plan.Steps[command.Index];
        bool execute = command.Approval != null;
        void Check()
        {
            if (!execute || request.Before == null) throw new UnauthorizedAccessException();
            var decision = new PermissionBroker().TaskCheck(request.Mode,scope,plan,command.Index,command.Approval!,
                request.Before,current,DateTimeOffset.UtcNow);
            if (!decision.Allowed) throw new UnauthorizedAccessException(decision.Reason);
            AppScope.Validate(scope,request.Window);
            if (Desktop.InputStamp != request.Stamp || !Desktop.MatchesBounds(current))
                throw new InvalidOperationException("Input or geometry changed.");
        }
        void Hit(Target t)
        {
            var point = Desktop.Center(t);
            if (!t.Enabled || t.Password) throw new InvalidOperationException("Control disabled.");
            if (!Desktop.Hit(request.Window,point)) throw new InvalidOperationException("Control covered by another window.");
            var hit=AutomationElement.FromPoint(new System.Windows.Point(point.X,point.Y));
            for(int depth=0;depth<4 && hit!=null;depth++)
            {
                if (Automation.Compare(elements[t.Id],hit)) return;
                if (hit.Current.ControlType!=ControlType.Text && hit.Current.ControlType!=ControlType.Image) break;
                hit=TreeWalker.ControlViewWalker.GetParent(hit);
            }
            throw new InvalidOperationException("Control hit test failed.");
        }
        Target Unique(string kind,string id) => current.Targets.Single(t => t.Kind==kind && t.AutomationId==id);
        if (execute) Check();
        switch(scope.App)
        {
            case AppKind.Calculator:
            {
                if (!current.Targets.Any(t=>t.AutomationId=="StandardOperators")) throw new InvalidOperationException("Use Standard Calculator.");
                var label=Unique("Text","CalculatorResults").Label.Replace("−","-").Replace(",","");
                string display=label.Split(' ').Last();
                string expression=current.Targets.SingleOrDefault(t=>t.AutomationId=="CalculatorExpression")?.Label ?? "";
                var evidence=new Evidence(display,Extra:expression);
                if (!execute) return new(current,Evidence:evidence);
                if (step.Argument!="clearButton" && display!=step.Before) throw new InvalidOperationException("Unexpected display.");
                var button=Unique("Button",step.Argument);
                if (elements[button.Id].Current.ProcessId != scope.Owner) throw new UnauthorizedAccessException("Wrong Calculator owner.");
                var invoke=(InvokePattern)elements[button.Id].GetCurrentPattern(InvokePattern.Pattern);
                Hit(button);
                Check();
                invoke.Invoke();
                return new(current);
            }
            case AppKind.Notepad:
            {
                string name=Path.GetFileNameWithoutExtension(AppScope.Note(scope.Session));
                if (!current.Title.Contains(name,StringComparison.OrdinalIgnoreCase))
                    throw new UnauthorizedAccessException("Active tab changed.");
                var document=current.Targets.Single(t=>t.Kind=="Document");
                var element=elements[document.Id];
                if (element.Current.ProcessId!=scope.Owner || !document.Enabled) throw new UnauthorizedAccessException();
                var text=(TextPattern)element.GetCurrentPattern(TextPattern.Pattern);
                string raw=text.DocumentRange.GetText(128);
                if(raw.Length>=128)throw new InvalidOperationException("Document exceeds the safe read limit.");
                string value=raw.TrimEnd('\r','\n');
                bool selected=value.Length>0 && text.GetSelection().Any(r=>r.GetText(128).TrimEnd('\r','\n')==value);
                bool menu=current.Targets.Any(t=>t.Kind=="Menu") || Desktop.ForegroundContext(request.Window,true)!=null;
                var editMenu=current.Targets.SingleOrDefault(t=>t.Kind=="MenuItem" && t.AutomationId=="Edit");
                if(editMenu!=null && elements[editMenu.Id].TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var expanded))
                    menu |= ((ExpandCollapsePattern)expanded).Current.ExpandCollapseState==ExpandCollapseState.Expanded;
                string output=Path.Combine(scope.Folder,"Result.txt");
                bool saved=false;
                if (!execute && step.Op==Operation.SaveCopy && File.Exists(output))
                {
                    AppScope.CheckPath(output);
                    saved=new FileInfo(output).Length<=512 && File.ReadAllText(output)==step.Expected;
                }
                bool EmptyEditor() => raw.Length == 0 &&
                    element.TryGetCurrentPattern(ValuePattern.Pattern, out var valueProvider) &&
                    ((ValuePattern)valueProvider).Current.Value.Length == 0;
                if (!execute) return new(current,Evidence:new(value,selected,Menu:menu,Saved:saved,
                    EmptyDocument: command.RequireEmptyDocument && EmptyEditor()));
                if (step.Op==Operation.CloseMenu ? !menu : menu || value!=step.Before)
                    throw new InvalidOperationException("Notepad state changed.");
                if (step.Op==Operation.Write && value!="" && !selected) throw new InvalidOperationException("Selection missing.");
                if(step.Op!=Operation.CloseMenu)
                {
                    if (step.Op!=Operation.SaveCopy && !document.Focused) throw new InvalidOperationException("Focus the disposable editor.");
                    Hit(document);
                }
                Check();
                if (step.Op==Operation.SaveCopy)
                {
                    using var stream=File.Open(output,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                    stream.Write(System.Text.Encoding.UTF8.GetBytes(value));
                    return new(current);
                }
                if(step.Op==Operation.Write)
                {
                    var pattern=(ValuePattern)element.GetCurrentPattern(ValuePattern.Pattern);
                    if(pattern.Current.IsReadOnly) throw new UnauthorizedAccessException();
                    Check();
                    if (command.RequireEmptyDocument &&
                        (pattern.Current.Value.Length != 0 || text.DocumentRange.GetText(1).Length != 0))
                        throw new InvalidOperationException("The disposable document is no longer blank. Choose a fresh document and approve the task again.");
                    pattern.SetValue(step.Argument);
                    return new(current);
                }
                return new(current,Physical:true);
            }
            case AppKind.Explorer:
            {
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
                var matches=new List<object>();
                foreach (dynamic item in shell.Windows())
                    if ((long)item.HWND==scope.Window) matches.Add(item);
                dynamic browser=matches.Single();
                dynamic view=browser.Document;
                string directory=view.Folder.Self.Path;
                string examples=Path.Combine(scope.Folder,"Examples");
                string state=directory==scope.Folder ? "root" : directory==examples ? "Examples" :
                    throw new UnauthorizedAccessException("Explorer left the test folder.");
                if (!execute)
                {
                    bool selected=false;
                    string extra="";
                    if (state=="Examples")
                    {
                        if(step.Op==Operation.Details && view.CurrentViewMode==int.Parse(step.Argument)) extra=step.Expected;
                        if(step.Op==Operation.Sort)
                        {
                            string sort=(string)view.SortColumns;
                            string primary=sort.Split(';')[0].Replace("prop:","",StringComparison.OrdinalIgnoreCase).TrimStart('-','+');
                            extra=primary.Equals(step.Argument,StringComparison.OrdinalIgnoreCase) ? step.Expected : sort;
                        }
                        if(step.Op==Operation.SelectFile)
                        {
                            string file=Path.Combine(examples,"Sample.txt");
                            AppScope.CheckPath(file);
                            dynamic items=view.SelectedItems();
                            selected=items.Count==1 && items.Item(0).Path==file;
                            extra=$"Sample.txt · {new FileInfo(file).Length} bytes";
                        }
                    }
                    return new(current,Evidence:new(state,selected,extra));
                }
                if (state!=step.Before) throw new InvalidOperationException("Folder changed.");
                Check();
                switch(step.Op)
                {
                    case Operation.Navigate: browser.Navigate2(examples); break;
                    case Operation.Details: view.CurrentViewMode=int.Parse(step.Argument); break;
                    case Operation.Sort: view.SortColumns="prop:"+step.Argument+";"; break;
                    case Operation.SelectFile:
                        string file=Path.Combine(examples,"Sample.txt");
                        AppScope.CheckPath(file);
                        dynamic entry=view.Folder.ParseName("Sample.txt");
                        if(entry.Path!=file || entry.IsFolder || entry.IsLink) throw new UnauthorizedAccessException();
                        Check();
                        view.SelectItem(entry,1|4|8|16);
                        break;
                    default: throw new UnauthorizedAccessException();
                }
                return new(current);
            }
            default: throw new UnauthorizedAccessException();
        }
    }
}
