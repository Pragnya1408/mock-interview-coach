// Mock Interview Coach — API models.
// Week 1 records (Question, Story, StarCheck, DrillAnswer, Drill) keep
// their shape so the frontend contract stays stable; Weeks 2-3 add the
// Evaluator/Coach outputs and the persisted session record.

namespace MockInterviewCoach.Api;

public sealed record Question(
    string Id,
    string Group,
    string Title,
    string Prompt,
    string StrongAnswerMustContain,
    string? RelatedStoryId = null
);

public sealed record Story(
    string Id,
    string Title,
    string Evidence,
    string Status,   // "Strong" | "Needs detail" | "Quantify" | "Gap"
    string Notes,
    bool IsGap
);

public sealed record StartDrillRequest(
    string Mode,          // "drill" (3 questions) | "mock" (6 questions) | "single"
    string? QuestionId = null
);

public sealed record AnswerRequest(
    string AnswerText,
    int SecondsTaken,
    string? StoryId = null   // optional: which library story she used (Tracker input)
);

/// <summary>Week 1 local heuristic result. Still produced on every answer
/// (it is the fallback and a cross-check), always labelled heuristic.</summary>
public sealed record StarCheck(
    bool Situation,
    bool Task,
    bool Action,
    bool Result,
    bool HasNumber,
    int WordCount,
    int SecondsTaken,
    bool Rambling,
    string[] Flags,
    string Summary,
    string MethodNote
);

// ---- Week 2: Evaluator agent output ------------------------------------

/// <summary>One STAR part as judged by the Evaluator. Quote must be a
/// verbatim substring of the answer — validated server-side; a quote
/// that is not in the answer is dropped, never shown as evidence.</summary>
public sealed record StarPart(
    bool Present,
    string? Quote,
    string Comment
);

public sealed record Evaluation(
    StarPart Situation,
    StarPart Task,
    StarPart Action,
    StarPart Result,
    bool HasNumber,
    bool MeasurementExplained,
    string? NumberQuote,
    int ClarityScore,          // 1-5
    string ClarityComment,
    int SecondsTaken,
    bool Rambling,             // deterministic: > 180s, model cannot override
    string[] Flags,
    string Summary,
    string Method              // "evaluator-agent (Azure OpenAI gpt-4.1-mini)" or "local-heuristic-only"
)
{
    public int StarCount => new[] { Situation, Task, Action, Result }.Count(p => p.Present);
}

// ---- Week 3: Coach agent output ----------------------------------------

public sealed record Coaching(
    string Strength,           // specific, quoted from the answer
    string? StrengthQuote,
    string Fix,                // the single highest-value change
    string BetterVersion,      // tighter version, her facts only
    string? GapPrompt,         // set when a gap story needs a real example
    string Method              // "coach-agent (Azure OpenAI gpt-4.1-mini)" or "local-template"
);

// ---- Persisted session (Week 3 storage) --------------------------------

public sealed record DrillAnswer(
    string QuestionId,
    string AnswerText,
    int SecondsTaken,
    DateTime AnsweredAtUtc,
    StarCheck Check,
    Evaluation? Evaluation = null,
    Coaching? Coaching = null,
    string? FollowUpQuestion = null,
    string? FollowUpAnswerText = null,
    string? StoryId = null
);

public sealed record Drill(
    string Id,
    string Mode,
    string[] QuestionIds,
    List<DrillAnswer> Answers,
    DateTime StartedAtUtc,
    string? PendingFollowUpQuestionId = null,
    string? PendingFollowUpText = null
)
{
    public bool Done => Answers.Count >= QuestionIds.Length && PendingFollowUpQuestionId is null;
}

// ---- Voice --------------------------------------------------------------

public sealed record SpeakRequest(string Text);

public sealed record TranscribeResult(
    string Transcript,
    string Language,
    string Method   // "azure-speech" — only ever returned on real transcription
);

// ---- Tracker / progress (Week 3, deterministic) -------------------------

public sealed record StoryUsage(string StoryId, string Title, int TimesUsed, DateTime? LastUsedUtc);

public sealed record SessionSummary(
    string Id, string Mode, DateTime StartedAtUtc,
    int QuestionsAnswered, int TotalQuestions,
    double AverageStarCount, int RamblingCount, bool Done);

public sealed record ProgressReport(
    int TotalSessions,
    int TotalAnswers,
    double AverageStarCount,
    double AverageClarityScore,
    int RamblingAnswers,
    StoryUsage[] StoryUsage,
    string[] OpenGaps,
    string[] RepeatedStoryWarnings,
    string NextQuestionId,
    string NextQuestionReason,
    SessionSummary[] Sessions
);
