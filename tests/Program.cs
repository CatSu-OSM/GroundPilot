using GroundPilot.Core;
var now = DateTimeOffset.UtcNow;
var target = new Target("1","Test","Button",10,10,100,50,true,false,null);
var original = new Observation(1,2,"Demo",now,[target]);
var broker = new PermissionBroker();
var click = new Proposal("click_element","1");
int checks = 0;
void Expect(bool expected, Decision actual) { checks++; if (expected != actual.Allowed) throw new Exception(actual.Reason); }
Expect(true, broker.Check(Mode.Copilot, original, original, click,true,now));
Expect(false, broker.Check(Mode.Copilot, original, original, click,false,now));
Expect(false, broker.Check(Mode.Observe, original, original, click,true,now));
Expect(false, broker.Check(Mode.Guide, original, original, click,true,now));
Expect(true, broker.Check(Mode.Guide, original, original,new("highlight","1"),false,now));
Expect(false, broker.Check(Mode.Copilot, original, original with { Window=2 },click,true,now));
Expect(false, broker.Check(Mode.Copilot, original, original with { Targets=[target with { X=11 }] },click,true,now));
Expect(false, broker.Check(Mode.Copilot, original, original with { At=now.AddSeconds(-4) },click,true,now));
Expect(false, broker.Check(Mode.Copilot, original with { At=now.AddSeconds(-31) },original,click,true,now));
Expect(false, broker.Check(Mode.Copilot, original, original,new("shell"),true,now));
Expect(false, broker.Check(Mode.Copilot, original, original,new("type_text","1","hello"),true,now));
var sensitive = original with { Targets=[target with { Password=true }] };
Expect(false, broker.Check(Mode.Copilot,sensitive,sensitive,click,true,now));
Expect(false, broker.Check(Mode.Copilot,original,original with { Targets=[target,target] },click,true,now));
Expect(false, broker.Check(Mode.Copilot,original,original with { At=now.AddSeconds(1) },click,true,now));
Expect(false, broker.Check((Mode)99,original,original,click,true,now));
void Verify(string expected, Result result) { checks++; if (result.Status != expected) throw new Exception(result.Detail); }
var label = new Target("2","Waiting","Text",10,65,100,20,true,false,null);
var state = original with { Targets=[target,label] };
Verify("changed", Verification.Compare(state,state with { Targets=[target,label with { Label="Changed" }] },click));
Verify("unverified", Verification.Compare(state,state with { Targets=[label,target] },click));
Verify("unverified", Verification.Compare(state,state with { Window=99 },click));
var edit = target with { Kind="Edit",Value="before" };
var textState = original with { Targets=[edit] };
Verify("verified", Verification.Compare(textState,textState with { Targets=[edit with { Value="after" }] },new("type_text","1","after")));
Verify("unverified", Verification.Compare(textState,textState,new("type_text","1","after")));
try { Protocol.Parse("""{"type":"report","extra":true}"""); throw new Exception("accepted unknown field"); } catch(System.Text.Json.JsonException) { checks++; }
using var canceled = new CancellationTokenSource(); canceled.Cancel();
try { await new LocalPlanner().PlanAsync("click Test",original,[],canceled.Token); throw new Exception("ignored cancellation"); } catch(OperationCanceledException) { checks++; }
var proposal = await new LocalPlanner().PlanAsync("click Test",original,[],default);
if(proposal != click) throw new Exception("planner mismatch");
Console.WriteLine($"Passed {checks + 1} checks.");
