// Mock Interview Coach — local STAR check (Week 1, still the fallback).
//
// LOCAL DETERMINISTIC HEURISTIC ONLY. This is not AI evaluation and
// must never be presented as one: it looks for cue words, a number,
// and answer length/time. The real Evaluator agent arrives in Week 2
// with Azure OpenAI. Every response carries MethodNote saying so.

using System.Text.RegularExpressions;

namespace MockInterviewCoach.Api;

public static class LocalStarCheck
{
    private static readonly string[] SituationCues =
        ["when ", "while ", "at norfolk", "at fidelity", "at nyc", "in our team", "on the team",
         "project", "system", "department", "situation", "context", "the problem was"];
    private static readonly string[] TaskCues =
        ["task", "goal", "needed to", "had to", "responsible for", "asked to", "my job was",
         "the aim was", "objective"];
    private static readonly string[] ActionCues =
        ["i did", "i built", "i changed", "i implemented", "i wrote", "i led", "i fixed",
         "i designed", "i decided", "i introduced", "i set up", "i refactored", "we decided",
         "my approach", "i proposed", "i ran", "i shipped", "i tuned", "i added", "i created",
         "i removed", "i improved", "i reduced", "i migrated", "i owned", "i drove",
         "i coordinated", "i reviewed", "i mentored", "i presented", "i negotiated",
         "i tested", "i deployed", "i monitored", "i investigated", "i resolved",
         "i rewrote", "i split", "i automated", "i documented", "i paired", "i coached",
         "i pushed back", "i escalated", "i prioritised", "i prioritized", "i measured",
         "i profiled", "i traced", "i restructured", "i simplified"];
    private static readonly string[] ResultCues =
        ["result", "outcome", "faster", "reduced", "improved", "cut ", "saved", "shipped",
         "down from", "up from", "went from", "increased", "decreased", "minutes", "hours",
         "days", "weeks", "customers", "users", "team now", "afterwards", "after that"];

    private static readonly Regex NumberRegex =
        new(@"\d+(\.\d+)?\s*(%|percent|minutes?|mins?|hours?|hrs?|seconds?|secs?|ms|days?|weeks?|months?|x\b)?",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public const string MethodNote =
        "Local heuristic only — keyword/structure check, NOT AI evaluation. " +
        "Set the Azure OpenAI key in user-secrets to enable the Evaluator agent.";

    public static StarCheck Check(string answerText, int secondsTaken)
    {
        var text = (answerText ?? string.Empty).Trim();
        var lower = " " + text.ToLowerInvariant() + " ";
        var words = text.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries);

        var situation = SituationCues.Any(c => lower.Contains(c));
        var task = TaskCues.Any(c => lower.Contains(c));
        var action = ActionCues.Any(c => lower.Contains(c));
        var result = ResultCues.Any(c => lower.Contains(c));
        var hasNumber = NumberRegex.IsMatch(text);
        var rambling = secondsTaken > 180;

        var flags = new List<string>();
        if (!situation) flags.Add("Situation not detected — say when and where this happened.");
        if (!task) flags.Add("Task not detected — say what you were responsible for.");
        if (!action) flags.Add("Action not detected — say what YOU did (not just 'we').");
        if (!result) flags.Add("Result not detected — say what changed, ideally with a number.");
        if (!hasNumber) flags.Add("No number found — quantify the impact if you can.");
        if (words.Length < 30) flags.Add("Very short answer — under 30 words. Add the missing STAR parts.");
        if (rambling) flags.Add("Over 3 minutes — rambling is flagged. Aim for about 90 seconds.");

        var present = new[] { situation, task, action, result }.Count(b => b);
        var summary = present == 4
            ? "All four STAR parts detected by the keyword check. Read it back: is the Result specific and true?"
            : $"{present} of 4 STAR parts detected by the keyword check. Biggest gap: " +
              (new[] { ("Situation", situation), ("Task", task), ("Action", action), ("Result", result) }
                  .First(p => !p.Item2).Item1) + ".";

        return new StarCheck(
            Situation: situation,
            Task: task,
            Action: action,
            Result: result,
            HasNumber: hasNumber,
            WordCount: words.Length,
            SecondsTaken: secondsTaken,
            Rambling: rambling,
            Flags: flags.ToArray(),
            Summary: summary,
            MethodNote: MethodNote);
    }
}
