// Mock Interview Coach — Coach agent (Week 3).
//
// One job: kind, specific feedback — one strength quoted from the
// answer, one fix (the single highest-value change), and a tighter
// better version in her own words. Wording suggestions only: the
// Coach uses facts from her answer and her story library, and never
// invents a story, a number, or a baseline. If the question maps to
// an open gap with no real example, the Coach asks for one instead
// of filling it in.
//
// Without a key, a deterministic template coach runs: it picks the
// strength and fix from the evaluation, quotes the answer, and
// restructures her own sentences into STAR order. Labelled
// "local-template", never presented as AI coaching.

using System.Text.Json;
using Microsoft.Agents.AI;

namespace MockInterviewCoach.Api;

public sealed class CoachAgent(AgentHost host)
{
    public const string Instructions = """
        You are the Coach in a mock interview coach. You give kind,
        specific feedback on one answer. You suggest wording only —
        the candidate keeps what is true.
        Rules you never break:
        - Never invent a story, a number, a baseline, or any fact not
          in the answer or the story library you are given.
        - Never predict a hiring outcome.
        - No generic praise. The strength must quote her exact words.
        - One strength, one fix, one tighter version. Not a list.
        - The better version uses only her facts, Result early, about
          90 seconds spoken. If a number's measurement is unknown,
          leave a bracketed prompt like [say how you measured it]
          instead of inventing one.
        - If the question needs a story she does not have yet (an
          open gap), say so and ask her to write the real example in
          her own words. Do not draft one for her.
        Reply with ONLY a JSON object, no markdown, in this shape:
        {
          "strength": string,
          "strengthQuote": string|null,
          "fix": string,
          "betterVersion": string,
          "gapPrompt": string|null
        }
        """;

    public async Task<Coaching> CoachAsync(
        Question question, string answerText, Evaluation evaluation, CancellationToken ct = default)
    {
        if (host.Coach is not null)
        {
            try
            {
                var story = question.RelatedStoryId is null ? null : StarLibrary.ById(question.RelatedStoryId);
                var response = await host.Coach.RunAsync(
                    $"""
                    Question ({question.Group}): "{question.Prompt}"
                    A strong answer must contain: {question.StrongAnswerMustContain}
                    {(story is null ? "" : $"Related library story: {story.Title} — {story.Evidence} Status: {story.Status}. Notes: {story.Notes}")}
                    Candidate's answer:
                    "{answerText}"
                    Evaluator summary: {evaluation.Summary}
                    STAR present: Situation={evaluation.Situation.Present}, Task={evaluation.Task.Present}, Action={evaluation.Action.Present}, Result={evaluation.Result.Present}. Number: {evaluation.HasNumber}, measurement explained: {evaluation.MeasurementExplained}. Time: {evaluation.SecondsTaken}s.
                    Coach her now. JSON only.
                    """,
                    cancellationToken: ct);
                var parsed = ParseCoaching(response.Text, answerText,
                    $"coach-agent (Azure OpenAI {host.Deployment})");
                if (parsed is not null) return parsed;
            }
            catch
            {
                // Fall through to the labelled template coach.
            }
        }
        return TemplateCoach(question, answerText, evaluation);
    }

    public static Coaching? ParseCoaching(string? modelText, string answerText, string method)
    {
        if (string.IsNullOrWhiteSpace(modelText)) return null;
        var start = modelText.IndexOf('{');
        var end = modelText.LastIndexOf('}');
        if (start < 0 || end <= start) return null;
        try
        {
            using var doc = JsonDocument.Parse(modelText[start..(end + 1)]);
            var root = doc.RootElement;
            string Str(string name) =>
                root.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String
                    ? Guardrails.StripHiringPrediction(el.GetString() ?? "") : "";
            var strength = Str("strength");
            var fix = Str("fix");
            var better = Str("betterVersion");
            if (strength.Length == 0 || fix.Length == 0) return null;
            return new Coaching(
                Strength: strength,
                StrengthQuote: root.TryGetProperty("strengthQuote", out var sq) && sq.ValueKind == JsonValueKind.String
                    ? Guardrails.ValidQuote(sq.GetString(), answerText) : null,
                Fix: fix,
                BetterVersion: better,
                GapPrompt: Str("gapPrompt") is { Length: > 0 } g ? g : null,
                Method: method);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Deterministic fallback coach. Quotes her words, names the one
    /// fix the evaluation points to, and restructures her own answer
    /// with STAR signposts — no new facts, no invented numbers.
    /// </summary>
    public static Coaching TemplateCoach(Question question, string answerText, Evaluation evaluation)
    {
        var story = question.RelatedStoryId is null ? null : StarLibrary.ById(question.RelatedStoryId);
        var isGap = story is { IsGap: true };

        // Strength: quote the strongest evidenced part we have.
        var (strengthQuote, strength) =
            evaluation.Result.Quote is not null
                ? (evaluation.Result.Quote, "You landed the Result with evidence — that is the part interviewers listen for.")
            : evaluation.Action.Quote is not null
                ? (evaluation.Action.Quote, "Your Action is concrete — what you personally did comes through.")
            : evaluation.NumberQuote is not null
                ? (evaluation.NumberQuote, "You put a number on it early — quantified evidence is your edge.")
                : (FirstSentence(answerText), "You answered directly. Now the evidence needs to carry it.");

        var fix =
            isGap ? "This question needs a real example that is not in your library yet. Write one in your own words first — do not borrow another story's numbers."
            : !evaluation.Result.Present ? "Add the Result: one sentence on what changed afterwards, with the number if you have one."
            : evaluation.HasNumber && !evaluation.MeasurementExplained ? "Say how the number was measured — what you compared, over what period. That is the follow-up you will get."
            : !evaluation.HasNumber ? "Put a number on the impact — size, time saved, error rate, anything true and checkable."
            : !evaluation.Action.Present ? "Say what YOU did, not just what the team did. Interviewers hire the person in the story."
            : evaluation.Rambling ? "Cut to about 90 seconds: Result first, then the one Action that mattered most."
            : "Tighten the opening: first sentence answers the question, then STAR in order.";

        var gapPrompt = isGap
            ? $"Open gap: {story!.Title}. {story.Notes}"
            : story is { Status: "Quantify" }
                ? "Before the next rehearsal, pin down how that number was measured — in your own words, no invented baseline."
                : story is { Status: "Needs detail" }
                    ? "Before the next rehearsal, pin down your exact role in this story, in your own words."
                    : null;

        return new Coaching(
            Strength: strength,
            StrengthQuote: Guardrails.ValidQuote(strengthQuote, answerText),
            Fix: fix,
            BetterVersion: Restructure(answerText, evaluation),
            GapPrompt: gapPrompt,
            Method: "local-template");
    }

    private static string FirstSentence(string text)
    {
        var trimmed = text.Trim();
        var dot = trimmed.IndexOf(". ", StringComparison.Ordinal);
        var sentence = dot > 0 ? trimmed[..(dot + 1)] : trimmed;
        return sentence.Length > 160 ? sentence[..160].TrimEnd() + "…" : sentence;
    }

    /// <summary>Her sentences, signposted. Nothing added but structure
    /// and bracketed prompts where evidence is missing.</summary>
    private static string Restructure(string answerText, Evaluation evaluation)
    {
        var body = answerText.Trim();
        var prompts = new List<string>();
        if (!evaluation.Result.Present) prompts.Add("[Result: what changed afterwards, with the number]");
        if (evaluation.HasNumber && !evaluation.MeasurementExplained) prompts.Add("[say how you measured it]");
        if (!evaluation.HasNumber) prompts.Add("[add a true number that sizes the impact]");
        return prompts.Count == 0
            ? body
            : body + " " + string.Join(" ", prompts);
    }
}
