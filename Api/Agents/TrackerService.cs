// Mock Interview Coach — Tracker (Week 3).
//
// Plain deterministic logic over session history — no model needed to
// notice a repeated story (plan p4). Tracks: stories used, the same
// story twice in one mock, gaps still open (disagreement, missed
// deadline, production incident, e-Trip detail, quantified wins),
// progress over time, and the next question to practise.
//
// A story counts as "used" when she tags it on an answer, or when the
// answered question's related story matches. Gaps stay open until a
// real example exists — the Tracker surfaces them, never fills them.

namespace MockInterviewCoach.Api;

public static class TrackerService
{
    public static ProgressReport Build(IReadOnlyList<Drill> sessions)
    {
        var ordered = sessions.OrderBy(s => s.StartedAtUtc).ToList();
        var answers = ordered.SelectMany(s => s.Answers.Select(a => (Session: s, Answer: a))).ToList();

        // Story usage.
        var usage = StarLibrary.All.Select(story =>
        {
            var uses = answers.Where(x => StoryUsedIn(x.Answer, story.Id)).ToList();
            return new StoryUsage(
                story.Id, story.Title, uses.Count,
                uses.Count == 0 ? null : uses.Max(x => x.Answer.AnsweredAtUtc));
        }).ToArray();

        // Repeated story inside one session.
        var repeated = new List<string>();
        foreach (var session in ordered)
        {
            var byStory = session.Answers
                .Select(a => EffectiveStoryId(a))
                .Where(id => id is not null)
                .GroupBy(id => id!)
                .Where(g => g.Count() > 1);
            foreach (var g in byStory)
            {
                var title = StarLibrary.ById(g.Key)?.Title ?? g.Key;
                repeated.Add($"\"{title}\" was used {g.Count()} times in one {session.Mode} " +
                             $"({session.StartedAtUtc:yyyy-MM-dd}). Vary the evidence across questions.");
            }
        }

        // Open gaps: the three story gaps, plus e-Trip detail and
        // quantified wins while their stories carry those statuses.
        var openGaps = new List<string>();
        foreach (var story in StarLibrary.All.Where(s => s.IsGap))
            openGaps.Add($"{story.Title} — write the real example in your own words, then rehearse it.");
        var etrip = StarLibrary.ById("etrip");
        if (etrip is { Status: "Needs detail" })
            openGaps.Add("e-Trip detail — what the system is and what her exact role was, still to pin down.");
        var throughput = StarLibrary.ById("throughput");
        if (throughput is { Status: "Quantify" })
            openGaps.Add("Quantified wins — how the Throughput ~40% was measured, still to pin down. No invented baseline.");

        var (nextId, nextReason) = NextQuestion(ordered, answers.Select(x => x.Answer).ToList());

        double Avg(IEnumerable<double> xs) => xs.Any() ? Math.Round(xs.Average(), 2) : 0;

        return new ProgressReport(
            TotalSessions: ordered.Count,
            TotalAnswers: answers.Count,
            AverageStarCount: Avg(answers.Select(x => (double)(x.Answer.Evaluation?.StarCount ?? StarCountOf(x.Answer.Check)))),
            // Heuristic clarity is a placeholder score — excluded so
            // progress never averages a number nobody judged.
            AverageClarityScore: Avg(answers.Where(x => x.Answer.Evaluation is { Method: not "local-heuristic-only" })
                                            .Select(x => (double)x.Answer.Evaluation!.ClarityScore)),
            RamblingAnswers: answers.Count(x => x.Answer.Check.Rambling),
            StoryUsage: usage,
            OpenGaps: openGaps.ToArray(),
            RepeatedStoryWarnings: repeated.ToArray(),
            NextQuestionId: nextId,
            NextQuestionReason: nextReason,
            Sessions: ordered.Select(s => new SessionSummary(
                s.Id, s.Mode, s.StartedAtUtc,
                s.Answers.Count, s.QuestionIds.Length,
                Avg(s.Answers.Select(a => (double)(a.Evaluation?.StarCount ?? StarCountOf(a.Check)))),
                s.Answers.Count(a => a.Check.Rambling),
                s.Done)).ToArray());
    }

    public static int StarCountOf(StarCheck c) =>
        new[] { c.Situation, c.Task, c.Action, c.Result }.Count(b => b);

    public static string? EffectiveStoryId(DrillAnswer answer) =>
        answer.StoryId ?? QuestionBank.ById(answer.QuestionId)?.RelatedStoryId;

    private static bool StoryUsedIn(DrillAnswer answer, string storyId) =>
        EffectiveStoryId(answer) == storyId;

    /// <summary>
    /// Next question to practise: gap questions first (one gap at a
    /// time), then the question with the weakest recent STAR score,
    /// then the least-recently practised question.
    /// </summary>
    public static (string Id, string Reason) NextQuestion(
        IReadOnlyList<Drill> sessions, IReadOnlyList<DrillAnswer> answers)
    {
        // 1. A gap question never answered yet.
        foreach (var gap in StarLibrary.All.Where(s => s.IsGap))
        {
            var q = QuestionBank.All.FirstOrDefault(x => x.RelatedStoryId == gap.Id);
            if (q is not null && answers.All(a => a.QuestionId != q.Id))
                return (q.Id, $"Open gap first: {gap.Title}. One gap at a time.");
        }

        // 2. Weakest recent score.
        var scored = answers
            .GroupBy(a => a.QuestionId)
            .Select(g => (Id: g.Key, Latest: g.OrderBy(a => a.AnsweredAtUtc).Last()))
            .Select(x => (x.Id, Star: x.Latest.Evaluation?.StarCount ?? StarCountOf(x.Latest.Check)))
            .Where(x => x.Star < 4)
            .OrderBy(x => x.Star)
            .FirstOrDefault();
        if (scored.Id is not null)
            return (scored.Id, $"Weakest recent answer ({scored.Star}/4 STAR parts). Rehearse it until the Result and the number arrive without prompting.");

        // 3. Least recently practised (or never).
        var lastPractised = answers
            .GroupBy(a => a.QuestionId)
            .ToDictionary(g => g.Key, g => g.Max(a => a.AnsweredAtUtc));
        var next = QuestionBank.All
            .OrderBy(q => lastPractised.TryGetValue(q.Id, out var t) ? t : DateTime.MinValue)
            .First();
        return (next.Id, "Least recently practised question in the bank.");
    }
}
