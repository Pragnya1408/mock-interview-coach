// Mock Interview Coach — Interviewer agent (Week 2).
//
// One job: ask one question at a time and, when an answer is thin,
// ask ONE follow-up ("How did you measure that?"). Stays in role,
// never coaches mid-answer, never scores. Question SELECTION is
// deterministic (mode + bank + Tracker gaps) so coverage is
// predictable; the agent phrases the question and the follow-up.
// Without a key, the bank prompt is used as-is and the follow-up is
// chosen by a labelled heuristic — the flow still works in text mode.

using Microsoft.Agents.AI;

namespace MockInterviewCoach.Api;

public sealed class InterviewerAgent(AgentHost host)
{
    public const string Instructions = """
        You are the Interviewer in a mock interview for a Senior .NET
        Full-Stack Engineer role. You ask one question at a time, in a
        calm professional tone, exactly as a hiring manager would.
        Rules you never break:
        - Stay in role. Never coach, never score, never praise or
          criticise an answer.
        - Never predict a hiring outcome.
        - Ask only the question you are given, rephrased naturally.
          Do not add hints about what a strong answer contains.
        - A follow-up is one short question probing the thinnest part
          of the answer: how a number was measured, what she
          personally did (versus the team), or what the result was.
        - Reply with the question text only. No preamble, no numbering.
        """;

    /// <summary>Phrase the bank question as the interviewer would ask it.
    /// Falls back to the bank prompt verbatim when AI is unavailable or fails.</summary>
    public async Task<string> AskAsync(Question question, CancellationToken ct = default)
    {
        if (host.Interviewer is null) return question.Prompt;
        try
        {
            var response = await host.Interviewer.RunAsync(
                $"Ask this interview question in your own words, one or two sentences:\n\"{question.Prompt}\"",
                cancellationToken: ct);
            var text = response.Text?.Trim();
            return string.IsNullOrWhiteSpace(text) ? question.Prompt : text;
        }
        catch
        {
            // Visible-failure rule: a failed agent call must not break
            // the drill. The bank prompt is the honest fallback.
            return question.Prompt;
        }
    }

    /// <summary>
    /// Decide whether the answer earns one follow-up, and what it is.
    /// Returns null when the answer is complete enough to move on.
    /// </summary>
    public async Task<string?> FollowUpAsync(
        Question question, string answerText, Evaluation evaluation, CancellationToken ct = default)
    {
        // Deterministic gate first: only follow up when something is
        // actually thin. A complete answer moves on — like a real mock.
        var thin = ThinReason(evaluation, answerText);
        if (thin is null) return null;

        if (host.Interviewer is null) return HeuristicFollowUp(thin);

        try
        {
            var response = await host.Interviewer.RunAsync(
                $"""
                The candidate was asked: "{question.Prompt}"
                She answered: "{answerText}"
                The thinnest part of the answer is: {thin}
                Ask ONE short follow-up question about that. Question text only.
                """,
                cancellationToken: ct);
            var text = response.Text?.Trim();
            return string.IsNullOrWhiteSpace(text) ? HeuristicFollowUp(thin) : text;
        }
        catch
        {
            return HeuristicFollowUp(thin);
        }
    }

    /// <summary>Why an answer is thin, or null when it is complete.
    /// Pure and deterministic — unit-tested and used by the evals.</summary>
    public static string? ThinReason(Evaluation evaluation, string answerText)
    {
        var words = answerText.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries).Length;
        // A complete answer moves on, however concise: all four STAR
        // parts, a number, and how it was measured.
        if (evaluation.StarCount == 4 && evaluation.HasNumber && evaluation.MeasurementExplained)
            return null;
        if (!evaluation.Result.Present) return "the result — what actually changed";
        if (evaluation.HasNumber && !evaluation.MeasurementExplained)
            return "how the number was measured";
        if (!evaluation.HasNumber && words >= 40)
            return "a number that sizes the impact";
        if (!evaluation.Action.Present) return "what she personally did, versus the team";
        if (words < 40) return "detail — the answer was very short";
        return null;
    }

    public static string HeuristicFollowUp(string thinReason) => thinReason switch
    {
        var r when r.Contains("measured") => "How did you measure that?",
        var r when r.Contains("result") => "What was the result — what actually changed afterwards?",
        var r when r.Contains("number") => "Can you put a number on the impact?",
        var r when r.Contains("personally") => "What part of that did you personally do?",
        _ => "Can you say more about that?",
    };
}
