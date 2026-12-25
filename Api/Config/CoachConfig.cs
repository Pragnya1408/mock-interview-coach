// Mock Interview Coach — configuration and the placeholder rule.
//
// All Azure settings come from configuration only: user-secrets on the
// laptop, environment variables or Key Vault in Azure. appsettings.json
// ships clearly-labelled placeholders (PASTE-KEY-HERE etc.).
//
// THE PLACEHOLDER RULE (learned from the SkinCheck Dec 9-10 incident,
// where a literal PASTE-BLOB-CONNECTION-STRING-HERE was treated as real
// config and crashed every request): any value that is empty or starts
// with "PASTE-" is NOT configured. The app then runs in its visible
// fallback mode — text answers, local heuristic check, banner shown —
// instead of failing.

namespace MockInterviewCoach.Api;

public sealed class CoachConfig
{
    public string? OpenAiEndpoint { get; init; }
    public string OpenAiDeployment { get; init; } = "gpt-4.1-mini";
    public string? OpenAiApiKey { get; init; }

    public string? SpeechKey { get; init; }
    public string? SpeechRegion { get; init; }
    public string SpeechVoice { get; init; } = "en-US-AriaNeural";
    public string SpeechLanguage { get; init; } = "en-US";

    public string? CosmosConnectionString { get; init; }
    public string CosmosDatabase { get; init; } = "mock-interview-coach";
    public string CosmosContainer { get; init; } = "sessions";

    public string? KeyVaultUri { get; init; }
    public string DataFile { get; init; } = "data/sessions.json";

    /// <summary>True when the Evaluator/Coach/Interviewer agents can call Azure OpenAI.</summary>
    public bool AiConfigured => IsSet(OpenAiEndpoint) && IsSet(OpenAiApiKey) && IsSet(OpenAiDeployment);

    /// <summary>True when voice in/out via Azure Speech can run.</summary>
    public bool SpeechConfigured => IsSet(SpeechKey) && IsSet(SpeechRegion);

    /// <summary>True when sessions persist to Cosmos DB instead of the local file.</summary>
    public bool CosmosConfigured => IsSet(CosmosConnectionString);

    /// <summary>
    /// A config value counts as set only when it is non-empty and is not
    /// a placeholder. This one function is the whole placeholder rule.
    /// </summary>
    public static bool IsSet(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        !value.Trim().StartsWith("PASTE-", StringComparison.OrdinalIgnoreCase) &&
        !value.Trim().Equals("changeme", StringComparison.OrdinalIgnoreCase);

    public static CoachConfig FromConfiguration(IConfiguration config) => new()
    {
        OpenAiEndpoint = config["AzureOpenAI:Endpoint"],
        OpenAiDeployment = IsSet(config["AzureOpenAI:Deployment"]) ? config["AzureOpenAI:Deployment"]! : "gpt-4.1-mini",
        OpenAiApiKey = config["AzureOpenAI:ApiKey"],
        SpeechKey = config["AzureSpeech:Key"],
        SpeechRegion = config["AzureSpeech:Region"],
        SpeechVoice = IsSet(config["AzureSpeech:Voice"]) ? config["AzureSpeech:Voice"]! : "en-US-AriaNeural",
        SpeechLanguage = IsSet(config["AzureSpeech:Language"]) ? config["AzureSpeech:Language"]! : "en-US",
        CosmosConnectionString = config["Cosmos:ConnectionString"],
        CosmosDatabase = IsSet(config["Cosmos:Database"]) ? config["Cosmos:Database"]! : "mock-interview-coach",
        CosmosContainer = IsSet(config["Cosmos:Container"]) ? config["Cosmos:Container"]! : "sessions",
        KeyVaultUri = config["KeyVault:Uri"],
        DataFile = IsSet(config["Storage:DataFile"]) ? config["Storage:DataFile"]! : "data/sessions.json",
    };

    /// <summary>
    /// Human-readable status for /api/status and the frontend banner.
    /// Says plainly what is on, what is off, and what happens instead.
    /// Never includes key values.
    /// </summary>
    public object ToStatus() => new
    {
        aiConfigured = AiConfigured,
        aiDeployment = AiConfigured ? OpenAiDeployment : null,
        speechConfigured = SpeechConfigured,
        speechRegion = SpeechConfigured ? SpeechRegion : null,
        storage = CosmosConfigured ? "cosmos-db" : "local-file",
        evaluation = AiConfigured ? "evaluator-agent (Azure OpenAI)" : "local-heuristic-only",
        voice = SpeechConfigured ? "azure-speech" : "not-configured (text mode)",
        banners = Banners(),
    };

    public string[] Banners()
    {
        var banners = new List<string>();
        if (!AiConfigured)
            banners.Add("AI evaluation is not configured (no Azure OpenAI key in user-secrets). " +
                        "Answers get the local heuristic STAR check only — labelled as such, not AI scoring.");
        if (!SpeechConfigured)
            banners.Add("Voice is not configured (no Azure Speech key/region yet). " +
                        "Text mode is fully available — type your answer as you would say it.");
        if (!CosmosConfigured)
            banners.Add("Sessions are stored in a local file on this machine (Cosmos DB not configured). " +
                        "Progress and delete-my-data still work.");
        return banners.ToArray();
    }
}
