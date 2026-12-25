// Mock Interview Coach — Evaluator agent (Week 2).
//
// One job: score the answer — STAR completeness, quantification
// (number present AND how it was measured), clarity, time. Every
// judgement must quote the answer; quotes are validated verbatim
// server-side and dropped if they are not in the text. Rambling
// (>3 minutes) is deterministic and the model cannot override it.
// No hiring prediction, no generic praise, no invented facts.
//
// Without a key — or if the model call fails or returns unusable
// JSON — the Week 1 local heuristic runs instead, labelled
// "local-heuristic-only". Never presented as AI evaluation.

using System.Text.Json;
using Microsoft.Agents.AI;

namespace MockInterviewCoach.Api;

public sealed class EvaluatorAgent(AgentHost host)
{
    public const string Instructions = """
        You are the Evaluator in a mock interview coach. You score one
        answer to one question. You are specific and evidence-based:
        every judgement quotes the candidate's exact words.
        Rules you never break:
        - Never predict a hiring outcome. No "pass", "fail", "hire".
        - No generic praise ("great job", "well done"). Specific only.
        - Never invent facts about the candidate. Judge only the text.
        - A STAR part is present only if the answer actually contains
          it. Missing Result is the most common flaw — check carefully.
        - Quantification needs two things: a number, and how it was
          measured. A bare number with no measurement is incomplete.
        - Quotes must be copied verbatim from the answer.
        Reply with ONLY a JSON object, no markdown, in this shape:
        {
          "situation": {"present": bool, "quote": string|null, "comment": string},
          "task":      {"present": bool, "quote": string|null, "comment": string},
          "action":    {"present": bool, "quote": string|null, "comment": string},
          "result":    {"present": bool, "quote": string|null, "comment": string},
          "hasNumber": bool,
          "measurementExplained": bool,
          "numberQuote": string|null,
          "clarityScore": 1-5,
          "clarityComment": string,
          "flags": [string],
          "summary": string
        }
        """;

    public async Task<Evaluation> EvaluateAsync(
        Question question, string answerText, int secondsTaken, CancellationToken ct = default)
    {
        if (host.Evaluator is not null)
        {
            try
            {
                var response = await host.Evaluator.RunAsync(
                    $"""
                    Question ({question.Group}): "{question.Prompt}"
                    A strong answer must contain: {question.StrongAnswerMustContain}
                    Answer time: {secondsTaken} seconds.
                    Candidate's answer:
                    "{answerText}"
                    Score it now. JSON only.
                    """,
                    cancellationToken: ct);
                var parsed = ParseEvaluation(response.Text, answerText, secondsTaken,
                    $"evaluator-agent (Azure OpenAI {host.Deployment})");
                if (parsed is not null) return parsed;
            }
            catch
            {
                // Fall through to the labelled heuristic. The banner
                // and the Method field say which one ran.
            }
        }
        return FromHeuristic(answerText, secondsTaken);
    }

    // Deterministic cues that a measurement method was explained.
    // Crude, but it stops the follow-up gate firing forever in
    // heuristic mode; the Evaluator agent judges this properly.
    private static readonly string[] MeasurementCues =
        ["measured", "averaged over", "compared", "before and after",
         "timestamps", "over four weeks", "over the", "baseline",
         "tracked in", "from the logs", "p95", "median"];

    /// <summary>Week 1 heuristic, shaped as an Evaluation and labelled.</summary>
    public static Evaluation FromHeuristic(string answerText, int secondsTaken)
    {
        var check = LocalStarCheck.Check(answerText, secondsTaken);
        static StarPart Part(bool present, string name) => new(
            present, null,
            present ? $"{name} cues detected by the keyword check."
                    : $"{name} not detected by the keyword check.");
        return new Evaluation(
            Situation: Part(check.Situation, "Situation"),
            Task: Part(check.Task, "Task"),
            Action: Part(check.Action, "Action"),
            Result: Part(check.Result, "Result"),
            HasNumber: check.HasNumber,
            MeasurementExplained: MeasurementCues.Any(c =>
                answerText.Contains(c, StringComparison.OrdinalIgnoreCase)),
            NumberQuote: null,
            ClarityScore: check.WordCount >= 60 ? 3 : 2,
            ClarityComment: "Clarity is not judged by the local heuristic — placeholder score only.",
            SecondsTaken: secondsTaken,
            Rambling: check.Rambling,
            Flags: check.Flags,
            Summary: check.Summary,
            Method: "local-heuristic-only");
    }

    /// <summary>
    /// Parse and validate model JSON. Returns null on anything
    /// unusable so the caller falls back to the heuristic. Quotes are
    /// validated verbatim; rambling is recomputed deterministically;
    /// hiring predictions are stripped from free text.
    /// </summary>
    public static Evaluation? ParseEvaluation(
        string? modelText, string answerText, int secondsTaken, string method)
    {
        if (string.IsNullOrWhiteSpace(modelText)) return null;
        var json = ExtractJson(modelText);
        if (json is null) return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            StarPart Part(string name)
            {
                if (!root.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.Object)
                    return new StarPart(false, null, "Not assessed.");
                var present = el.TryGetProperty("present", out var p) && p.ValueKind == JsonValueKind.True;
                var quote = el.TryGetProperty("quote", out var q) && q.ValueKind == JsonValueKind.String
                    ? Guardrails.ValidQuote(q.GetString(), answerText) : null;
                var comment = el.TryGetProperty("comment", out var c) && c.ValueKind == JsonValueKind.String
                    ? Guardrails.StripHiringPrediction(c.GetString() ?? "") : "";
                // Present without a verifiable quote is not evidence.
                if (present && quote is null)
                    comment = (comment + " (No verifiable quote — treat as unproven.)").Trim();
                return new StarPart(present, quote, comment);
            }

            bool Bool(string name) =>
                root.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.True;

            var clarity = root.TryGetProperty("clarityScore", out var cs) && cs.TryGetInt32(out var n)
                ? Math.Clamp(n, 1, 5) : 3;

            var flags = new List<string>();
            if (root.TryGetProperty("flags", out var fl) && fl.ValueKind == JsonValueKind.Array)
                foreach (var f in fl.EnumerateArray())
                    if (f.ValueKind == JsonValueKind.String && f.GetString() is { Length: > 0 } s)
                        flags.Add(Guardrails.StripHiringPrediction(s));

            var rambling = secondsTaken > 180;
            if (rambling && !flags.Any(f => f.Contains("rambling", StringComparison.OrdinalIgnoreCase)
                                            || f.Contains("3 minutes", StringComparison.OrdinalIgnoreCase)))
                flags.Add("Over 3 minutes — rambling is flagged. Aim for about 90 seconds.");

            var result = Part("result");
            if (!result.Present && !flags.Any(f => f.Contains("result", StringComparison.OrdinalIgnoreCase)))
                flags.Add("Result missing — say what changed, ideally with a number.");

            return new Evaluation(
                Situation: Part("situation"),
                Task: Part("task"),
                Action: Part("action"),
                Result: result,
                HasNumber: Bool("hasNumber"),
                MeasurementExplained: Bool("measurementExplained"),
                NumberQuote: root.TryGetProperty("numberQuote", out var nq) && nq.ValueKind == JsonValueKind.String
                    ? Guardrails.ValidQuote(nq.GetString(), answerText) : null,
                ClarityScore: clarity,
                ClarityComment: root.TryGetProperty("clarityComment", out var cc) && cc.ValueKind == JsonValueKind.String
                    ? Guardrails.StripHiringPrediction(cc.GetString() ?? "") : "",
                SecondsTaken: secondsTaken,
                Rambling: rambling,
                Flags: flags.ToArray(),
                Summary: root.TryGetProperty("summary", out var sm) && sm.ValueKind == JsonValueKind.String
                    ? Guardrails.StripHiringPrediction(sm.GetString() ?? "") : "",
                Method: method);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ExtractJson(string text)
    {
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        return start >= 0 && end > start ? text[start..(end + 1)] : null;
    }
}
