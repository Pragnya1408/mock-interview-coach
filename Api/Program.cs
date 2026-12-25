// Mock Interview Coach — ASP.NET Core API (Weeks 1-4).
//
// Week 1: question bank, STAR library, text drills, local heuristic.
// Week 2: Interviewer + Evaluator agents (Microsoft Agent Framework +
//         Extensions.AI over the existing Azure OpenAI gpt-4.1-mini
//         deployment), Azure Speech voice in/out over REST.
// Week 3: Coach agent, deterministic Tracker, progress, session
//         persistence behind ISessionStore (Cosmos DB when configured,
//         local file otherwise), delete-my-data.
// Week 4: Key Vault config source, 20-case eval suite.
//
// Guardrails everywhere: placeholders count as not configured;
// visible failure with text fallback; never score a transcript that
// was not heard; no hiring prediction; no invented stories.
// No secrets in code or config — user-secrets / env / Key Vault only.

using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Identity;
using MockInterviewCoach.Api;

var builder = WebApplication.CreateBuilder(args);

// Key Vault (Week 4): only when a vault URI is configured. Locally
// this is empty and user-secrets/environment variables carry the
// keys. In Azure, DefaultAzureCredential uses the Container App's
// managed identity. No vault is created from code.
var keyVaultUri = builder.Configuration["KeyVault:Uri"];
if (CoachConfig.IsSet(keyVaultUri))
{
    builder.Configuration.AddAzureKeyVault(
        new Uri(keyVaultUri!), new DefaultAzureCredential(),
        new AzureKeyVaultConfigurationOptions
        {
            // Secret names use "--" for ":" (Key Vault naming rule),
            // e.g. AzureOpenAI--ApiKey -> AzureOpenAI:ApiKey.
            Manager = new KeyVaultSecretManager(),
        });
}

builder.AddServiceDefaults();

var coachConfig = CoachConfig.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(coachConfig);
builder.Services.AddSingleton(_ => AgentHost.FromConfig(coachConfig));
builder.Services.AddSingleton<InterviewerAgent>();
builder.Services.AddSingleton<EvaluatorAgent>();
builder.Services.AddSingleton<CoachAgent>();
builder.Services.AddHttpClient("speech", c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddSingleton<AzureSpeechService>();
builder.Services.AddSingleton<EvalSuite>();
builder.Services.AddSingleton<ISessionStore>(sp =>
    coachConfig.CosmosConfigured
        ? new CosmosSessionStore(coachConfig)
        : new FileSessionStore(coachConfig, sp.GetRequiredService<IWebHostEnvironment>()));

var app = builder.Build();

// ---- Status / health -----------------------------------------------------

app.MapGet("/health", (CoachConfig config, ISessionStore store) => Results.Json(new
{
    status = "ok",
    service = "mock-interview-coach-api",
    week = 4,
    questions = QuestionBank.All.Count,
    stories = StarLibrary.All.Count,
    gapsOpen = StarLibrary.All.Count(s => s.IsGap),
    aiConfigured = config.AiConfigured,
    speechConfigured = config.SpeechConfigured,
    storage = store.Kind,
    evaluation = config.AiConfigured ? "evaluator-agent (Azure OpenAI)" : "local-heuristic-only",
    voice = config.SpeechConfigured ? "azure-speech" : "not-configured (text mode)",
}));

app.MapGet("/api/status", (CoachConfig config) => Results.Json(config.ToStatus()));

// ---- Bank + library -------------------------------------------------------

app.MapGet("/api/questions", () => Results.Json(QuestionBank.All));

app.MapGet("/api/questions/{id}", (string id) =>
{
    var q = QuestionBank.ById(id);
    return q is null ? Results.NotFound(new { error = $"No question '{id}'." }) : Results.Json(q);
});

app.MapGet("/api/stories", () => Results.Json(StarLibrary.All));

// ---- Drills ----------------------------------------------------------------

app.MapPost("/api/drills/start", async (
    StartDrillRequest req, ISessionStore store, InterviewerAgent interviewer,
    CoachConfig config, CancellationToken ct) =>
{
    var bank = QuestionBank.All;
    string[] questionIds = req.Mode switch
    {
        "single" => req.QuestionId is not null
            ? (QuestionBank.ById(req.QuestionId) is null
                ? Array.Empty<string>()
                : new[] { req.QuestionId })
            : new[] { "beh-01" },
        "mock" => bank
            .GroupBy(q => q.Group)
            .SelectMany(g => g.Take(1))
            .Select(q => q.Id)
            .Concat(new[] { "net-04" })
            .Distinct()
            .Take(6)
            .ToArray(),
        _ => new[] { "net-03", "sd-01", "beh-04" },
    };

    if (questionIds.Length == 0)
        return Results.BadRequest(new { error = $"Unknown question '{req.QuestionId}'." });

    var drill = await store.CreateAsync(req.Mode, questionIds, ct);
    var questions = questionIds.Select(QuestionBank.ById).Where(q => q is not null).Cast<Question>().ToList();
    // The Interviewer phrases the first question; the rest are phrased
    // as they come up (POST /api/drills/{id}/ask) or shown as bank text.
    var firstAsked = questions.Count > 0 ? await interviewer.AskAsync(questions[0], ct) : null;
    return Results.Json(new
    {
        drill.Id,
        drill.Mode,
        drill.QuestionIds,
        Questions = questions,
        FirstQuestionAsked = firstAsked,
        Banners = config.Banners(),
    });
});

// Ask (phrase) the current question — used when moving to the next one.
app.MapPost("/api/drills/{id}/ask", async (
    string id, ISessionStore store, InterviewerAgent interviewer, CancellationToken ct) =>
{
    var drill = await store.GetAsync(id, ct);
    if (drill is null) return Results.NotFound(new { error = $"No drill '{id}'." });
    var nextId = drill.QuestionIds.FirstOrDefault(q => drill.Answers.All(a => a.QuestionId != q));
    if (nextId is null) return Results.Json(new { done = true, asked = (string?)null });
    var question = QuestionBank.ById(nextId)!;
    var asked = await interviewer.AskAsync(question, ct);
    return Results.Json(new { done = false, question, asked });
});

app.MapPost("/api/drills/{id}/answer", async (
    string id, AnswerRequest req, ISessionStore store,
    InterviewerAgent interviewer, EvaluatorAgent evaluator, CoachAgent coach,
    CancellationToken ct) =>
{
    var drill = await store.GetAsync(id, ct);
    if (drill is null) return Results.NotFound(new { error = $"No drill '{id}'." });
    if (string.IsNullOrWhiteSpace(req.AnswerText))
        return Results.BadRequest(new { error = "AnswerText must not be empty." });
    if (drill.PendingFollowUpQuestionId is not null)
        return Results.BadRequest(new { error = "A follow-up is pending — answer it via /followup first." });

    var questionId = drill.QuestionIds.FirstOrDefault(q => drill.Answers.All(a => a.QuestionId != q));
    if (questionId is null)
        return Results.BadRequest(new { error = "All questions in this drill are already answered." });

    var question = QuestionBank.ById(questionId)!;
    var answerText = req.AnswerText.Trim();
    var check = LocalStarCheck.Check(answerText, req.SecondsTaken);
    var evaluation = await evaluator.EvaluateAsync(question, answerText, req.SecondsTaken, ct);
    var followUp = await interviewer.FollowUpAsync(question, answerText, evaluation, ct);

    if (followUp is not null)
    {
        // Hold the answer as pending: coaching waits until the
        // follow-up is answered, like a real mock. The evaluation so
        // far is returned so she can see why the follow-up came.
        var pending = drill with
        {
            PendingFollowUpQuestionId = questionId,
            PendingFollowUpText = followUp,
        };
        // Stash the partial answer on the session via a marker answer
        // is avoided; instead keep it in the pending fields' companion:
        // we store it as an answer only after the follow-up lands.
        PendingAnswers.Set(id, new DrillAnswer(
            questionId, answerText, req.SecondsTaken, DateTime.UtcNow, check,
            evaluation, Coaching: null, FollowUpQuestion: followUp, StoryId: req.StoryId));
        await store.SaveAsync(pending, ct);
        return Results.Json(new
        {
            DrillId = id,
            Question = question,
            Evaluation = evaluation,
            Check = check,
            FollowUp = followUp,
            AnsweredCount = drill.Answers.Count,
            TotalQuestions = drill.QuestionIds.Length,
            Done = false,
        });
    }

    var coaching = await coach.CoachAsync(question, answerText, evaluation, ct);
    var answer = new DrillAnswer(
        questionId, answerText, req.SecondsTaken, DateTime.UtcNow, check,
        evaluation, coaching, StoryId: req.StoryId);
    var updated = drill with { Answers = [.. drill.Answers, answer] };
    await store.SaveAsync(updated, ct);
    return Results.Json(new
    {
        DrillId = id,
        Question = question,
        Answer = answer,
        FollowUp = (string?)null,
        AnsweredCount = updated.Answers.Count,
        TotalQuestions = drill.QuestionIds.Length,
        Done = updated.Done,
    });
});

app.MapPost("/api/drills/{id}/followup", async (
    string id, AnswerRequest req, ISessionStore store,
    EvaluatorAgent evaluator, CoachAgent coach, CancellationToken ct) =>
{
    var drill = await store.GetAsync(id, ct);
    if (drill is null) return Results.NotFound(new { error = $"No drill '{id}'." });
    if (drill.PendingFollowUpQuestionId is null)
        return Results.BadRequest(new { error = "No follow-up is pending for this drill." });
    if (string.IsNullOrWhiteSpace(req.AnswerText))
        return Results.BadRequest(new { error = "AnswerText must not be empty." });

    var partial = PendingAnswers.Take(id);
    var question = QuestionBank.ById(drill.PendingFollowUpQuestionId)!;
    var combined = partial is null
        ? req.AnswerText.Trim()
        : partial.AnswerText + " " + req.AnswerText.Trim();
    var seconds = (partial?.SecondsTaken ?? 0) + req.SecondsTaken;

    var check = LocalStarCheck.Check(combined, seconds);
    var evaluation = await evaluator.EvaluateAsync(question, combined, seconds, ct);
    var coaching = await coach.CoachAsync(question, combined, evaluation, ct);
    var answer = new DrillAnswer(
        question.Id, combined, seconds, DateTime.UtcNow, check,
        evaluation, coaching,
        FollowUpQuestion: drill.PendingFollowUpText,
        FollowUpAnswerText: req.AnswerText.Trim(),
        StoryId: req.StoryId ?? partial?.StoryId);
    var updated = drill with
    {
        Answers = [.. drill.Answers, answer],
        PendingFollowUpQuestionId = null,
        PendingFollowUpText = null,
    };
    await store.SaveAsync(updated, ct);
    return Results.Json(new
    {
        DrillId = id,
        Question = question,
        Answer = answer,
        FollowUp = (string?)null,
        AnsweredCount = updated.Answers.Count,
        TotalQuestions = drill.QuestionIds.Length,
        Done = updated.Done,
    });
});

app.MapGet("/api/drills/{id}", async (string id, ISessionStore store, CancellationToken ct) =>
{
    var drill = await store.GetAsync(id, ct);
    if (drill is null) return Results.NotFound(new { error = $"No drill '{id}'." });
    return Results.Json(new
    {
        drill.Id,
        drill.Mode,
        drill.QuestionIds,
        drill.StartedAtUtc,
        drill.Answers,
        drill.PendingFollowUpQuestionId,
        drill.PendingFollowUpText,
        Done = drill.Done,
        Questions = drill.QuestionIds
            .Select(QuestionBank.ById).Where(q => q is not null).ToList(),
    });
});

// ---- Voice (Week 2) ---------------------------------------------------------

app.MapPost("/api/voice/transcribe", async (
    HttpRequest request, AzureSpeechService speech, CancellationToken ct) =>
{
    using var ms = new MemoryStream();
    await request.Body.CopyToAsync(ms, ct);
    var result = await speech.TranscribeAsync(ms.ToArray(), ct);
    return result.Ok
        ? Results.Json(new TranscribeResult(result.Value!, "en-US", "azure-speech"))
        : Results.Json(new { error = result.Error }, statusCode: StatusCodes.Status503ServiceUnavailable);
});

app.MapPost("/api/voice/speak", async (
    SpeakRequest req, AzureSpeechService speech, CancellationToken ct) =>
{
    var result = await speech.SpeakAsync(req.Text, ct);
    return result.Ok
        ? Results.File(result.Value!, "audio/mpeg")
        : Results.Json(new { error = result.Error }, statusCode: StatusCodes.Status503ServiceUnavailable);
});

// ---- Progress + delete-my-data (Week 3) -------------------------------------

app.MapGet("/api/progress", async (ISessionStore store, CancellationToken ct) =>
    Results.Json(TrackerService.Build(await store.ListAsync(ct))));

app.MapDelete("/api/my-data", async (ISessionStore store, CancellationToken ct) =>
{
    var deleted = await store.DeleteAllAsync(ct);
    PendingAnswers.Clear();
    var remaining = (await store.ListAsync(ct)).Count;
    return Results.Json(new
    {
        deletedSessions = deleted,
        remainingSessions = remaining,
        storage = store.Kind,
        note = "Sessions, transcripts and scores deleted together. Audio was never stored.",
    });
});

// ---- Evals (Week 4) ----------------------------------------------------------

app.MapMethods("/api/evals/run", ["GET", "POST"], async (EvalSuite evals, CancellationToken ct) =>
    Results.Json(await evals.RunAsync(ct)));

app.Run();

/// <summary>
/// Partial answers awaiting a follow-up, held in memory only. If the
/// API restarts mid-follow-up the partial is lost and the follow-up
/// answer is scored on its own — visible, never silently merged with
/// something else. (Persisting partials is a Week 5 nicety; sessions
/// themselves are persisted.)
/// </summary>
internal static class PendingAnswers
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DrillAnswer> Map = new();
    public static void Set(string drillId, DrillAnswer answer) => Map[drillId] = answer;
    public static DrillAnswer? Take(string drillId) =>
        Map.TryRemove(drillId, out var a) ? a : null;
    public static void Clear() => Map.Clear();
}
