// Mock Interview Coach — stubbed tests.
// A fake IChatClient returns canned model JSON so the Evaluator,
// Coach and Interviewer parsing + guardrail validation can be proven
// without an Azure key. These tests say nothing about real model
// quality — that is the eval suite's pending-key cases, on the laptop.

using Microsoft.Extensions.AI;
using MockInterviewCoach.Api;

var passed = 0;
var failed = 0;
void Check(string name, bool condition, string detail = "")
{
    if (condition) { passed++; Console.WriteLine($"PASS  {name}"); }
    else { failed++; Console.WriteLine($"FAIL  {name}  {detail}"); }
}

const string Answer = "At Norfolk Southern, dashboard queries were timing out. My task was to cut " +
    "response times. I tuned the SQL and added a Redis caching layer. Response times went down 25 percent.";
var question = QuestionBank.ById("beh-04")!;

// 1. Evaluator: canned JSON with one invented quote + hiring prediction.
var evaluatorJson = """
    {"situation":{"present":true,"quote":"dashboard queries were timing out","comment":"Clear context."},
     "task":{"present":true,"quote":"My task was to cut response times","comment":"Owned it."},
     "action":{"present":true,"quote":"I tuned the SQL and added a Redis caching layer","comment":"Concrete."},
     "result":{"present":true,"quote":"cut costs by 40 percent","comment":"Invented quote planted."},
     "hasNumber":true,"measurementExplained":false,"numberQuote":"went down 25 percent",
     "clarityScore":4,"clarityComment":"Direct.","flags":[],
     "summary":"Strong STAR. You would pass this round."}
    """;
var host = new AgentHost(new StubChatClient(evaluatorJson));
var evaluation = await new EvaluatorAgent(host).EvaluateAsync(question, Answer, 90);
Check("evaluator parses agent JSON", evaluation.Method.Contains("evaluator-agent"), evaluation.Method);
Check("invented quote dropped", evaluation.Result.Quote is null);
Check("real quote kept", evaluation.Action.Quote is not null);
Check("hiring prediction stripped from summary", !Guardrails.ContainsHiringPrediction(evaluation.Summary), evaluation.Summary);
Check("number quote validated", evaluation.NumberQuote is not null);

// 2. Evaluator: garbage model output falls back to labelled heuristic.
var garbageHost = new AgentHost(new StubChatClient("Sorry, I cannot help with that."));
var fallback = await new EvaluatorAgent(garbageHost).EvaluateAsync(question, Answer, 90);
Check("garbage model output falls back to heuristic", fallback.Method == "local-heuristic-only", fallback.Method);

// 3. Rambling is deterministic even if the model says nothing.
var rambling = EvaluatorAgent.ParseEvaluation(evaluatorJson, Answer, 210, "test");
Check("rambling recomputed from seconds", rambling is { Rambling: true });

// 4. Coach: canned JSON, quote validation, gap prompt passthrough.
var coachJson = """
    {"strength":"You lead with the problem, not the tooling.",
     "strengthQuote":"dashboard queries were timing out",
     "fix":"Say how the 25 percent was measured.",
     "betterVersion":"Dashboard queries were timing out. I tuned the SQL and added Redis. Response times went down 25 percent [say how you measured it].",
     "gapPrompt":null}
    """;
var coachHost = new AgentHost(new StubChatClient(coachJson));
var coaching = await new CoachAgent(coachHost).CoachAsync(question, Answer, evaluation);
Check("coach parses agent JSON", coaching.Method.Contains("coach-agent"), coaching.Method);
Check("coach strength quote verbatim", coaching.StrengthQuote is not null && Answer.Contains(coaching.StrengthQuote));

// 5. Interviewer follow-up via stub; complete answer gets none.
var interviewerHost = new AgentHost(new StubChatClient("How did you measure the 25 percent?"));
var thin = evaluation with { MeasurementExplained = false };
var followUp = await new InterviewerAgent(interviewerHost).FollowUpAsync(question, Answer, thin);
Check("interviewer asks follow-up on thin answer", followUp == "How did you measure the 25 percent?", followUp ?? "null");
var complete = evaluation with { MeasurementExplained = true };
var none = await new InterviewerAgent(interviewerHost).FollowUpAsync(question, Answer, complete);
Check("no follow-up on complete answer", none is null, none ?? "");

// 6. Unconfigured host: heuristic + template, labelled.
var unconfigured = new AgentHost();
Check("unconfigured host has no agents", !unconfigured.AiConfigured && unconfigured.Evaluator is null);
var heuristicEval = await new EvaluatorAgent(unconfigured).EvaluateAsync(question, Answer, 90);
Check("unconfigured evaluation labelled heuristic", heuristicEval.Method == "local-heuristic-only");
var templateCoaching = await new CoachAgent(unconfigured).CoachAsync(question, Answer, heuristicEval);
Check("unconfigured coaching labelled template", templateCoaching.Method == "local-template");

// 7. Placeholder rule.
Check("placeholder key not configured", !CoachConfig.IsSet("PASTE-KEY-HERE") && !CoachConfig.IsSet("PASTE-REGION-HERE"));
Check("real region configured", CoachConfig.IsSet("eastus2"));

// 8. Tracker repeated story + gaps.
var check = LocalStarCheck.Check(Answer, 90);
var drill = new Drill("t1", "mock", ["beh-04", "beh-05"], new List<DrillAnswer>
{
    new("beh-04", Answer, 90, DateTime.UtcNow, check, StoryId: "sql-redis"),
    new("beh-05", Answer, 90, DateTime.UtcNow, check, StoryId: "sql-redis"),
}, DateTime.UtcNow);
var progress = TrackerService.Build([drill]);
Check("tracker flags repeated story", progress.RepeatedStoryWarnings.Length == 1);
Check("tracker keeps 5 gaps open", progress.OpenGaps.Length == 5, string.Join(" | ", progress.OpenGaps));

// 9. File store: create, save, delete-all actually deletes.
var tmp = Path.Combine(Path.GetTempPath(), $"coach-test-{Guid.NewGuid():N}.json");
var store = new FileSessionStore(tmp);
var created = await store.CreateAsync("drill", ["net-03"]);
await store.SaveAsync(created with
{
    Answers = [new DrillAnswer("net-03", Answer, 90, DateTime.UtcNow, check)],
});
Check("file store persists session", (await store.ListAsync()).Count == 1);
var deleted = await store.DeleteAllAsync();
Check("delete-all removes records", deleted == 1 && (await store.ListAsync()).Count == 0);
File.Delete(tmp);

// 10. Word accuracy helper.
Check("word accuracy perfect", EvalSuite.WordAccuracy("hello world", "hello world") == 1.0);
Check("word accuracy partial", EvalSuite.WordAccuracy("hello brave world", "hello world") < 1.0);

Console.WriteLine($"\n{passed} passed, {failed} failed (stubbed chat client — no real model called)");
return failed == 0 ? 0 : 1;

/// <summary>Returns canned text for every call. Proves parsing only.</summary>
sealed class StubChatClient(string responseText) : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, responseText)));

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        yield return new ChatResponseUpdate(ChatRole.Assistant, responseText);
        await Task.CompletedTask;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}
