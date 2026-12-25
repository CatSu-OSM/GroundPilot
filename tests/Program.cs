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
void Equal<T>(T expected, T actual)
{
    checks++;
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"Expected {expected}, got {actual}.");
}

var frame = new FrameInfo(Guid.NewGuid(), 14, now, 1920, 1080, 144, new(-1920, 120, 1920, 1080));
var box = new PixelRegion(10, 20, 100, 30).Scale(960, 540, frame.Width, frame.Height);
Equal(new PixelRegion(20, 40, 200, 60), box);
Equal<PixelRegion?>(new(-1900, 160, 200, 60), frame.ToScreen(box));
Equal<PixelRegion?>(null, (frame with { ScreenBounds = null }).ToScreen(box));
Equal(new PixelRegion(1, 1, 3, 3), new PixelRegion(1, 1, 1, 1).Scale(3, 3, 5, 5));
var tsv = "5\t1\t0\t0\t0\t1\t10\t20\t100\t30\t94.5\tVisual\n" +
          "5\t1\t0\t0\t0\t2\t100\t20\t100\t30\t-1\ttest\n" +
          "5\t1\t0\t0\t0\t3\t940\t20\t100\t30\t90\tOutside";
var words = OcrTsv.Parse(tsv, 960, 540, frame);
Equal(2, words.Count);
Equal(new RecognizedText("Visual", box, 94.5), words[0]);
Equal<double?>(null, words[1].Confidence);
var visual = OllamaPlanner.ParseVision("""{"description":"Save button","region":{"x":0,"y":0,"width":500,"height":500}}""", frame);
Equal<PixelRegion?>(new(0, 0, 960, 540), visual.WindowRegion);
var outside = OllamaPlanner.ParseVision("""{"description":"Outside","region":{"x":950,"y":0,"width":100,"height":250}}""", frame);
Equal(new VisionObservation("Outside", null), outside);
try
{
    OllamaPlanner.ParseVision("""{"description":"Click","type":"click_element","region":null}""", frame);
    throw new Exception("Accepted a vision action field.");
}
catch (System.Text.Json.JsonException) { checks++; }
Console.WriteLine($"Passed {checks + 1} checks.");
