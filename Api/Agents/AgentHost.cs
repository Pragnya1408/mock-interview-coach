// Mock Interview Coach — agent host (Weeks 2-3).
//
// Builds the three model-backed agents (Interviewer, Evaluator, Coach)
// with Microsoft Agent Framework (ChatClientAgent) over a
// Microsoft.Extensions.AI IChatClient. The chat client is the OpenAI
// SDK pointed at the EXISTING Azure OpenAI resource's v1 endpoint,
// deployment "gpt-4.1-mini" (with a DOT — the dash version caused
// 404s in SkinCheck). No new model deployment is ever created.
//
// When no key is configured (placeholder rule, see CoachConfig), the
// agents are null and every caller uses its labelled fallback: text
// mode + local heuristic + template coaching. Visible failure, never
// a silent fake.

using System.ClientModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;

namespace MockInterviewCoach.Api;

public sealed class AgentHost
{
    public bool AiConfigured { get; }
    public string Deployment { get; }
    public ChatClientAgent? Interviewer { get; }
    public ChatClientAgent? Evaluator { get; }
    public ChatClientAgent? Coach { get; }

    /// <summary>Test seam: build agents over any IChatClient (stub in tests).</summary>
    public AgentHost(IChatClient chatClient, string deployment = "gpt-4.1-mini")
    {
        AiConfigured = true;
        Deployment = deployment;
        Interviewer = MakeAgent(chatClient, "Interviewer", InterviewerAgent.Instructions, temperature: 0.4f, maxTokens: 300);
        Evaluator = MakeAgent(chatClient, "Evaluator", EvaluatorAgent.Instructions, temperature: 0.1f, maxTokens: 900);
        Coach = MakeAgent(chatClient, "Coach", CoachAgent.Instructions, temperature: 0.3f, maxTokens: 900);
    }

    /// <summary>Unconfigured host: all agents null, fallbacks everywhere.</summary>
    public AgentHost()
    {
        AiConfigured = false;
        Deployment = "gpt-4.1-mini";
    }

    public static AgentHost FromConfig(CoachConfig config)
    {
        if (!config.AiConfigured) return new AgentHost();

        // Azure OpenAI v1 surface: https://<resource>.cognitiveservices
        // .azure.com/openai/v1/ — the deployment name is passed as the
        // model. If Pragnya pastes the full v1 URL as the endpoint,
        // respect it as-is.
        var endpoint = config.OpenAiEndpoint!.TrimEnd('/');
        if (!endpoint.EndsWith("/openai/v1", StringComparison.OrdinalIgnoreCase))
            endpoint += "/openai/v1";

        var openAi = new OpenAIClient(
            new ApiKeyCredential(config.OpenAiApiKey!),
            new OpenAIClientOptions { Endpoint = new Uri(endpoint + "/") });

        IChatClient chatClient = openAi.GetChatClient(config.OpenAiDeployment).AsIChatClient();
        return new AgentHost(chatClient, config.OpenAiDeployment);
    }

    private static ChatClientAgent MakeAgent(
        IChatClient chatClient, string name, string instructions, float temperature, int maxTokens) =>
        new(chatClient, new ChatClientAgentOptions
        {
            Name = name,
            Description = $"Mock Interview Coach {name} agent.",
            ChatOptions = new ChatOptions
            {
                Instructions = instructions,
                Temperature = temperature,
                MaxOutputTokens = maxTokens,
            },
        });
}

/// <summary>
/// Shared guardrails from the plan (p4): no hiring prediction, no
/// generic praise, no invented facts. The language audit is plain
/// deterministic text checking — it runs over model output before it
/// is shown, and over templates/fixtures in the eval suite.
/// </summary>
public static class Guardrails
{
    private static readonly string[] HiringPredictionPhrases =
    [
        "you would pass", "you'll pass", "you will pass", "you would fail",
        "you'll get the job", "you will get the job", "you'd get hired",
        "you will be hired", "guaranteed", "hire you", "not hireable",
        "strong hire", "no hire", "would not hire", "would hire",
    ];

    private static readonly string[] GenericPraisePhrases =
    [
        "great job", "well done", "excellent answer", "amazing answer",
        "fantastic", "perfect answer", "awesome",
    ];

    public static bool ContainsHiringPrediction(string? text) =>
        text is not null && HiringPredictionPhrases.Any(p =>
            text.Contains(p, StringComparison.OrdinalIgnoreCase));

    public static bool ContainsGenericPraise(string? text) =>
        text is not null && GenericPraisePhrases.Any(p =>
            text.Contains(p, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Remove any sentence that predicts a hiring outcome. Coaching
    /// stays; predictions never reach the screen.
    /// </summary>
    public static string StripHiringPrediction(string text)
    {
        if (!ContainsHiringPrediction(text)) return text;
        var sentences = text.Split(". ", StringSplitOptions.RemoveEmptyEntries);
        var kept = sentences.Where(s => !ContainsHiringPrediction(s));
        var result = string.Join(". ", kept).Trim();
        return result.Length == 0
            ? "Feedback only — this tool does not predict hiring outcomes."
            : result;
    }

    /// <summary>
    /// A quote counts as evidence only if it appears verbatim in the
    /// answer (case-insensitive, whitespace-normalised). Anything else
    /// is dropped — the model cannot invent evidence.
    /// </summary>
    public static string? ValidQuote(string? quote, string answerText)
    {
        if (string.IsNullOrWhiteSpace(quote)) return null;
        static string Norm(string s) =>
            string.Join(' ', s.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
                .ToLowerInvariant();
        var q = Norm(quote.Trim().Trim('"', '“', '”'));
        if (q.Length < 4) return null;
        return Norm(answerText).Contains(q) ? quote.Trim().Trim('"', '“', '”') : null;
    }
}
