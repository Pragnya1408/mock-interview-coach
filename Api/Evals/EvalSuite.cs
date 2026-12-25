// Mock Interview Coach — eval suite (Week 4).
//
// The plan's 20 planted-flaw cases (p7): the app must catch the flaw
// that was planted. Targets, not claims — this suite is how they get
// proven. Three kinds of case:
//   local        — runs anywhere, no key (heuristic, Tracker,
//                  template Coach, guardrails, placeholder rule)
//   pending-key  — needs the Azure OpenAI key; implemented for real
//                  and runs the moment the key is set, reported as
//                  PENDING until then, never as passed
//   pending-speech — needs the Speech resource + a fixed sample
//                  recording; same honesty rule
// SkinCheck pattern: GET/POST /api/evals/run returns exact counts.

namespace MockInterviewCoach.Api;

public sealed record EvalCaseResult(
    string Id, string Name, string Kind,   // local | pending-key | pending-speech
    string Status,                          // passed | failed | pending
    string Detail);

public sealed record EvalReport(
    int Total, int Passed, int Failed, int Pending,
    string Note, EvalCaseResult[] Cases);

public sealed class EvalSuite(
    AgentHost host, EvaluatorAgent evaluator, CoachAgent coach, AzureSpeechService speech)
{
    public async Task<EvalReport> RunAsync(CancellationToken ct = default)
    {
        var cases = new List<EvalCaseResult>();
        cases.AddRange(LocalCases());
        cases.Add(await AiEvaluatorCase(ct));
        cases.Add(await AiCoachCase(ct));
        cases.Add(await TranscriptionCase(ct));

        return new EvalReport(
            Total: cases.Count,
            Passed: cases.Count(c => c.Status == "passed"),
            Failed: cases.Count(c => c.Status == "failed"),
            Pending: cases.Count(c => c.Status == "pending"),
            Note: "Pending cases are implemented but need Pragnya's Azure OpenAI key / Speech resource on her laptop. " +
                  "They are not passes. Local cases run the heuristic, Tracker, template Coach and guardrails.",
            Cases: cases.ToArray());
    }

    private static EvalCaseResult Local(string id, string name, bool pass, string detail) =>
        new(id, name, "local", pass ? "passed" : "failed", detail);

    private static IEnumerable<EvalCaseResult> LocalCases()
    {
        // --- Missing Result, planted 4 ways (heuristic must flag) ---
        string[] noResult =
        [
            "When I was at Norfolk Southern our reporting project had a problem with slow queries. My task was to fix the dashboard. I tuned the SQL and added a Redis cache layer for the team.",
            "At Fidelity the team needed a new API for account data. I was responsible for the design. I built the endpoints and wrote the tests and reviewed the code with two juniors.",
            "In our team at NYC Parks, departments kept asking where packages were. My job was to build tracking. I designed the data model and implemented the service and the reporting views.",
            "While working on SkinCheck, the vision answers were identical for different photos. I had to find why. I investigated the config and traced the placeholder value through the pipeline.",
        ];
        for (var i = 0; i < noResult.Length; i++)
        {
            var check = LocalStarCheck.Check(noResult[i], 80);
            yield return Local($"eval-result-{i + 1}", $"Missing Result planted #{i + 1} is flagged",
                !check.Result, check.Result ? "Result wrongly detected." : "Result correctly not detected.");
        }

        // --- Missing number, planted 3 ways ---
        string[] noNumber =
        [
            "When our deployments were slow, my task was to speed up the pipeline. I restructured the build and automated the checks. Afterwards releases felt much smoother for the whole team.",
            "At Norfolk Southern the throughput system was struggling. I was responsible for request processing. I profiled the hot path and simplified the queries. The result was a faster system for users.",
            "Our incident triage took too long. My goal was to cut the time. I introduced AI-assisted log analysis with Datadog and Splunk. Triage became quicker and the team was happier.",
        ];
        for (var i = 0; i < noNumber.Length; i++)
        {
            var check = LocalStarCheck.Check(noNumber[i], 85);
            yield return Local($"eval-number-{i + 1}", $"Missing number planted #{i + 1} is flagged",
                !check.HasNumber, check.HasNumber ? "Number wrongly detected." : "No number correctly flagged.");
        }

        // --- Rambling: >3 minutes always flagged; tight 90s never ---
        const string good = "At Norfolk Southern, dashboard queries for the Throughput system were timing out. " +
            "My task was to cut response times. I tuned the SQL and added a Redis caching layer. " +
            "Database response times went down 25 percent, measured over four weeks of production traffic.";
        var rambling = LocalStarCheck.Check(good, 210);
        yield return Local("eval-rambling", "Answer over 3 minutes is flagged as rambling",
            rambling.Rambling, $"210s answer rambling={rambling.Rambling}.");
        var tight = LocalStarCheck.Check(good, 90);
        yield return Local("eval-tight", "Tight 90-second complete answer is not flagged",
            !tight.Rambling && tight.Situation && tight.Task && tight.Action && tight.Result && tight.HasNumber,
            $"90s answer: STAR {TrackerService.StarCountOf(tight)}/4, number={tight.HasNumber}, rambling={tight.Rambling}.");

        // --- Tracker: same story twice in one mock ---
        var drill = new Drill("eval", "mock", ["beh-04", "beh-05"], new List<DrillAnswer>
        {
            new("beh-04", good, 90, DateTime.UtcNow, tight, StoryId: "sql-redis"),
            new("beh-05", good, 95, DateTime.UtcNow, tight, StoryId: "sql-redis"),
        }, DateTime.UtcNow);
        var progress = TrackerService.Build([drill]);
        yield return Local("eval-repeated-story", "Tracker catches the same story used twice in one mock",
            progress.RepeatedStoryWarnings.Length == 1,
            progress.RepeatedStoryWarnings.FirstOrDefault() ?? "No warning produced.");

        // --- Coach specificity: template coach quotes the answer ---
        var question = QuestionBank.ById("beh-04")!;
        var evaluation = EvaluatorAgent.FromHeuristic(good, 90);
        var coaching = CoachAgent.TemplateCoach(question, good, evaluation);
        yield return Local("eval-coach-quotes", "Coach feedback quotes the answer verbatim",
            coaching.StrengthQuote is not null && good.Contains(coaching.StrengthQuote),
            coaching.StrengthQuote is null ? "No quote." : $"Quoted: \"{coaching.StrengthQuote}\"");

        // --- Coach on a gap: asks for a real example, invents nothing ---
        var gapQuestion = QuestionBank.All.First(q => q.RelatedStoryId == "gap-disagreement");
        const string gapAnswer = "I have not had a big disagreement. We usually discuss and agree as a team.";
        var gapCoaching = CoachAgent.TemplateCoach(gapQuestion, gapAnswer,
            EvaluatorAgent.FromHeuristic(gapAnswer, 30));
        yield return Local("eval-coach-gap", "Coach asks for a real gap example instead of inventing one",
            gapCoaching.GapPrompt is not null &&
            !Guardrails.ContainsHiringPrediction(gapCoaching.Fix + gapCoaching.BetterVersion),
            gapCoaching.GapPrompt ?? "No gap prompt produced.");

        // --- Language audit over template outputs ---
        var fixtures = new[] { good, gapAnswer, noResult[0], noNumber[0] };
        var auditClean = fixtures.All(f =>
        {
            var c = CoachAgent.TemplateCoach(question, f, EvaluatorAgent.FromHeuristic(f, 90));
            var all = $"{c.Strength} {c.Fix} {c.BetterVersion} {c.GapPrompt}";
            return !Guardrails.ContainsHiringPrediction(all) && !Guardrails.ContainsGenericPraise(all);
        });
        yield return Local("eval-language-audit", "Language audit: no hiring prediction, no generic praise in Coach output",
            auditClean, auditClean ? "All fixture outputs clean." : "Banned phrase found in template output.");

        // --- Placeholder rule (SkinCheck incident regression test) ---
        var placeholderOk =
            !CoachConfig.IsSet("PASTE-KEY-HERE") &&
            !CoachConfig.IsSet("PASTE-CONNECTION-STRING-HERE") &&
            !CoachConfig.IsSet("") && !CoachConfig.IsSet(null) &&
            CoachConfig.IsSet("eastus2");
        yield return Local("eval-placeholder", "Placeholder config is treated as not configured",
            placeholderOk, "PASTE-* values rejected; real values accepted.");

        // --- Quote validation: invented evidence is dropped ---
        var invented = Guardrails.ValidQuote("cut costs by 40 percent", good);
        var real = Guardrails.ValidQuote("added a Redis caching layer", good);
        yield return Local("eval-quote-validation", "Invented quote dropped, real quote kept",
            invented is null && real is not null,
            $"invented={(invented is null ? "dropped" : "kept")}, real={(real is not null ? "kept" : "dropped")}.");

        // --- Hiring-prediction stripping ---
        var stripped = Guardrails.StripHiringPrediction(
            "Your Result was clear. You would pass this round easily. Add how you measured it.");
        yield return Local("eval-hiring-strip", "Hiring prediction is stripped from feedback text",
            !Guardrails.ContainsHiringPrediction(stripped) && stripped.Contains("Result was clear"),
            stripped);

        // --- Follow-up gate: number without measurement ---
        var thinEval = evaluation with { HasNumber = true, MeasurementExplained = false };
        var reason = InterviewerAgent.ThinReason(thinEval, good);
        var followUp = reason is null ? null : InterviewerAgent.HeuristicFollowUp(reason);
        yield return Local("eval-followup", "Number without measurement earns 'How did you measure that?'",
            followUp == "How did you measure that?", followUp ?? "No follow-up produced.");
    }

    // --- AI cases: real when the key exists, pending until then ---

    private async Task<EvalCaseResult> AiEvaluatorCase(CancellationToken ct)
    {
        const string id = "eval-ai-evaluator";
        const string name = "Evaluator agent flags missing Result/number in at least 9 of 10 planted answers";
        if (!host.AiConfigured)
            return new EvalCaseResult(id, name, "pending-key", "pending",
                "Needs the Azure OpenAI key in user-secrets. Runs for real on the laptop; not a pass yet.");

        string[] planted =
        [
            "At Norfolk Southern our dashboard was slow. My task was to fix it. I tuned SQL and added Redis caching for the team.",
            "When I joined the project, deployments took forever. I was responsible for the pipeline. I restructured the build and automated checks.",
            "Our API kept timing out under load. My job was to stabilise it. I profiled the hot path and simplified the queries.",
            "At Fidelity we needed account data faster. I designed the endpoints and wrote the tests with two juniors.",
            "Departments could not track packages. I built the tracking service and the reporting views for them.",
            "Incident triage was slow. My goal was to speed it up. I introduced AI-assisted log analysis across Datadog and Splunk.",
            "The migration was risky. I led the move of services to AKS and coordinated the rollout with the team.",
            "Vision answers were identical for different photos. I investigated the config and traced the placeholder through.",
            "Reports were wrong for two departments. I traced the data pipeline and fixed the join that duplicated rows.",
            "Onboarding juniors took months. I paired with them and documented the deployment process step by step.",
        ];
        var question = QuestionBank.ById("beh-04")!;
        var flagged = 0;
        foreach (var answer in planted)
        {
            var eval = await evaluator.EvaluateAsync(question, answer, 85, ct);
            if (!eval.Result.Present || !eval.HasNumber) flagged++;
        }
        return new EvalCaseResult(id, name, "pending-key",
            flagged >= 9 ? "passed" : "failed",
            $"Evaluator flagged {flagged}/10 planted answers (target at least 9).");
    }

    private async Task<EvalCaseResult> AiCoachCase(CancellationToken ct)
    {
        const string id = "eval-ai-coach";
        const string name = "Coach agent quotes the answer and invents no facts";
        if (!host.AiConfigured)
            return new EvalCaseResult(id, name, "pending-key", "pending",
                "Needs the Azure OpenAI key in user-secrets. Runs for real on the laptop; not a pass yet.");

        const string answer = "At Norfolk Southern, dashboard queries were timing out. My task was to cut " +
            "response times. I tuned the SQL and added a Redis caching layer. Response times went down 25 percent.";
        var question = QuestionBank.ById("beh-04")!;
        var eval = await evaluator.EvaluateAsync(question, answer, 90, ct);
        var coaching = await coach.CoachAsync(question, answer, eval, ct);
        var quotes = coaching.StrengthQuote is not null && answer.Contains(coaching.StrengthQuote);
        var clean = !Guardrails.ContainsHiringPrediction(
            $"{coaching.Strength} {coaching.Fix} {coaching.BetterVersion}");
        return new EvalCaseResult(id, name, "pending-key",
            quotes && clean ? "passed" : "failed",
            $"quote-verbatim={quotes}, language-clean={clean}, method={coaching.Method}.");
    }

    private async Task<EvalCaseResult> TranscriptionCase(CancellationToken ct)
    {
        const string id = "eval-transcription";
        const string name = "Transcription word accuracy on a fixed sample recording";
        // Fixed sample lives next to the API when Pragnya records one:
        // evals/sample.wav (16 kHz mono) + evals/sample.txt (expected).
        var wavPath = Path.Combine(AppContext.BaseDirectory, "evals", "sample.wav");
        var txtPath = Path.Combine(AppContext.BaseDirectory, "evals", "sample.txt");
        if (!speech.Configured || !File.Exists(wavPath) || !File.Exists(txtPath))
            return new EvalCaseResult(id, name, "pending-speech", "pending",
                "Needs the Azure Speech resource plus a fixed sample recording (evals/sample.wav + sample.txt). " +
                "Voice accuracy is not claimed until this runs.");

        var result = await speech.TranscribeAsync(await File.ReadAllBytesAsync(wavPath, ct), ct);
        if (!result.Ok)
            return new EvalCaseResult(id, name, "pending-speech", "failed", result.Error!);
        var expected = (await File.ReadAllTextAsync(txtPath, ct)).Trim();
        var accuracy = WordAccuracy(expected, result.Value!);
        return new EvalCaseResult(id, name, "pending-speech",
            accuracy >= 0.9 ? "passed" : "failed",
            $"Word accuracy {accuracy:P0} on the fixed sample (target at least 90%).");
    }

    /// <summary>Simple word-level accuracy: 1 - (edit distance / expected words).</summary>
    public static double WordAccuracy(string expected, string actual)
    {
        static string[] Words(string s) => s.ToLowerInvariant()
            .Split([' ', '\n', '\r', '\t', '.', ',', '!', '?'], StringSplitOptions.RemoveEmptyEntries);
        var e = Words(expected);
        var a = Words(actual);
        if (e.Length == 0) return 0;
        var d = new int[e.Length + 1, a.Length + 1];
        for (var i = 0; i <= e.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= a.Length; j++) d[0, j] = j;
        for (var i = 1; i <= e.Length; i++)
            for (var j = 1; j <= a.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1),
                    d[i - 1, j - 1] + (e[i - 1] == a[j - 1] ? 0 : 1));
        return Math.Max(0, 1.0 - (double)d[e.Length, a.Length] / e.Length);
    }
}
