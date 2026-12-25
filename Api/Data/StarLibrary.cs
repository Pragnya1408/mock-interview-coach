// Mock Interview Coach — STAR story library (Week 1).
// Seeded ONLY from verified stories in the plan (p6) and her resume.
// Statuses come from the plan verbatim: Strong, Needs detail,
// Quantify, Gap. The three gaps are shown as OPEN with no invented
// example — the Coach asks for a real one, it never fabricates one.

namespace MockInterviewCoach.Api;

public static class StarLibrary
{
    public static readonly IReadOnlyList<Story> All = new[]
    {
        new Story(
            "etrip",
            "e-Trip package tracking",
            "Package-tracking system used by 38 departments at NYC Parks & Recreation. Reporting for the system; her exact role is still to pin down.",
            "Needs detail",
            "Open question from the prep plan: what e-Trip is, and what her role in it was. Fill in her own words before using this story in a mock.",
            false),
        new Story(
            "migration",
            ".NET 6 to 8 migration; 17 microservices on AKS",
            "Migrated a project from .NET 6 to .NET 8; separately migrated 17 services to .NET 8 microservices on AKS. Currently working on the .NET 10 migration.",
            "Strong",
            "Keep the two migrations separate: the .NET 6→8 project migration and the 17-service migration to microservices are two different pieces of work.",
            false),
        new Story(
            "throughput",
            "Throughput Equipment & Access Management",
            "Owns data products end to end for the Throughput system at Norfolk Southern; request processing ~40% faster.",
            "Quantify",
            "The number is on the resume, but how the ~40% was measured is unknown. Do not invent a baseline — say how it was measured, or say it plainly if pressed.",
            false),
        new Story(
            "sql-redis",
            "SQL tuning + Redis; CI/CD 2.5h to 30 min",
            "SQL tuning plus a Redis caching layer for dashboard/reporting queries — database response times down ~25%. CI/CD deployments cut from 2.5 hours to about 30 minutes.",
            "Strong",
            "Two quantified wins in one story; lead with the number that fits the question being asked.",
            false),
        new Story(
            "incident-triage",
            "Incident triage with Cursor / Copilot",
            "Log analysis and troubleshooting across Datadog, Splunk and Application Insights; incident triage ~30% faster with AI-assisted triage; MTTR ~15% lower.",
            "Strong",
            "This is the triage story. A full production-incident narrative (what broke, her role, root cause) is still an open gap — see below.",
            false),
        new Story(
            "skincheck",
            "SkinCheck AI",
            "Four agents (Vision, Knowledge, red-flag screening, ranking), Azure OpenAI gpt-4.1-mini, 16 conditions (10 skin, 6 wound), evals 24/24, red-flag recall 100% (15/15).",
            "Strong",
            "Results are ranked possibilities, not an exact diagnosis. Good for 'why four agents' and 'how did you design evals' questions.",
            false),

        // ---- Open gaps: no story exists. Shown, never filled in. ----
        new Story(
            "gap-disagreement",
            "Disagreement — no real example recorded yet",
            "No example on file. A disagreement with a teammate or manager about a technical decision, in her own words.",
            "Gap",
            "Hers to fill. The Tracker surfaces one gap at a time; write the real example, rehearse it with a one-question drill. It is never filled by the model.",
            true),
        new Story(
            "gap-deadline",
            "Missed deadline — no real example recorded yet",
            "No example on file. A deadline she missed, what she did about it, and what changed.",
            "Gap",
            "Hers to fill. Same rule: real example only, in her own words.",
            true),
        new Story(
            "gap-incident",
            "Production incident — no real example recorded yet",
            "No full incident narrative on file. The triage story above covers how she finds problems; this gap is the incident itself — what broke, her role, the fix, the follow-up.",
            "Gap",
            "Hers to fill. Do not reuse the triage numbers as an incident story.",
            true),
    };

    public static Story? ById(string id) =>
        All.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
}
