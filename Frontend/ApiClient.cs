// Mock Interview Coach — API client for the Blazor frontend.
// Weeks 1-4: bank, library, drills with follow-ups, voice
// transcribe/speak, progress, delete-my-data, status banners.
// No secrets here — keys live in the API's configuration only.

using System.Net.Http.Json;

namespace MockInterviewCoach.Web;

public sealed class ApiClient(HttpClient http)
{
    public async Task<ApiStatus?> GetStatusAsync(CancellationToken ct = default) =>
        await http.GetFromJsonAsync<ApiStatus>("/api/status", ct);

    public async Task<List<ApiQuestion>?> GetQuestionsAsync(CancellationToken ct = default) =>
        await http.GetFromJsonAsync<List<ApiQuestion>>("/api/questions", ct);

    public async Task<List<ApiStory>?> GetStoriesAsync(CancellationToken ct = default) =>
        await http.GetFromJsonAsync<List<ApiStory>>("/api/stories", ct);

    public async Task<DrillStartResult?> StartDrillAsync(string mode, string? questionId = null, CancellationToken ct = default)
    {
        var response = await http.PostAsJsonAsync("/api/drills/start", new { mode, questionId }, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<DrillStartResult>(ct);
    }

    public async Task<AskResult?> AskCurrentAsync(string drillId, CancellationToken ct = default)
    {
        var response = await http.PostAsync($"/api/drills/{drillId}/ask", null, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<AskResult>(ct);
    }

    public async Task<AnswerResult?> SubmitAnswerAsync(
        string drillId, string answerText, int secondsTaken, string? storyId = null, CancellationToken ct = default)
    {
        var response = await http.PostAsJsonAsync($"/api/drills/{drillId}/answer",
            new { answerText, secondsTaken, storyId }, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<AnswerResult>(ct);
    }

    public async Task<AnswerResult?> SubmitFollowUpAsync(
        string drillId, string answerText, int secondsTaken, CancellationToken ct = default)
    {
        var response = await http.PostAsJsonAsync($"/api/drills/{drillId}/followup",
            new { answerText, secondsTaken }, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<AnswerResult>(ct);
    }

    /// <summary>Send WAV bytes for transcription. Returns (transcript, error);
    /// exactly one is non-null. On error nothing was scored.</summary>
    public async Task<(string? Transcript, string? Error)> TranscribeAsync(byte[] wavBytes, CancellationToken ct = default)
    {
        using var content = new ByteArrayContent(wavBytes);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("audio/wav");
        var response = await http.PostAsync("/api/voice/transcribe", content, ct);
        if (response.IsSuccessStatusCode)
        {
            var result = await response.Content.ReadFromJsonAsync<TranscribeResult>(ct);
            return (result?.Transcript, null);
        }
        var err = await response.Content.ReadFromJsonAsync<ApiError>(ct);
        return (null, err?.Error ?? "Transcription failed. Text mode still works.");
    }

    /// <summary>Ask the API to speak text. Returns (mp3Base64, error).</summary>
    public async Task<(string? Mp3Base64, string? Error)> SpeakAsync(string text, CancellationToken ct = default)
    {
        var response = await http.PostAsJsonAsync("/api/voice/speak", new { text }, ct);
        if (response.IsSuccessStatusCode)
        {
            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            return (Convert.ToBase64String(bytes), null);
        }
        var err = await response.Content.ReadFromJsonAsync<ApiError>(ct);
        return (null, err?.Error ?? "Text-to-speech failed. The question is on screen.");
    }

    public async Task<ApiProgress?> GetProgressAsync(CancellationToken ct = default) =>
        await http.GetFromJsonAsync<ApiProgress>("/api/progress", ct);

    public async Task<DeleteResult?> DeleteMyDataAsync(CancellationToken ct = default)
    {
        var response = await http.DeleteAsync("/api/my-data", ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<DeleteResult>(ct);
    }
}

// JSON shapes mirror the API records (camelCase).
public sealed record ApiStatus(
    bool AiConfigured, string? AiDeployment, bool SpeechConfigured, string? SpeechRegion,
    string Storage, string Evaluation, string Voice, string[] Banners);

public sealed record ApiQuestion(
    string Id, string Group, string Title, string Prompt,
    string StrongAnswerMustContain, string? RelatedStoryId);

public sealed record ApiStory(
    string Id, string Title, string Evidence, string Status,
    string Notes, bool IsGap);

public sealed record DrillStartResult(
    string Id, string Mode, string[] QuestionIds,
    List<ApiQuestion> Questions, string? FirstQuestionAsked, string[] Banners);

public sealed record AskResult(bool Done, ApiQuestion? Question = null, string? Asked = null);

public sealed record ApiStarCheck(
    bool Situation, bool Task, bool Action, bool Result,
    bool HasNumber, int WordCount, int SecondsTaken, bool Rambling,
    string[] Flags, string Summary, string MethodNote);

public sealed record ApiStarPart(bool Present, string? Quote, string Comment);

public sealed record ApiEvaluation(
    ApiStarPart Situation, ApiStarPart Task, ApiStarPart Action, ApiStarPart Result,
    bool HasNumber, bool MeasurementExplained, string? NumberQuote,
    int ClarityScore, string ClarityComment, int SecondsTaken, bool Rambling,
    string[] Flags, string Summary, string Method);

public sealed record ApiCoaching(
    string Strength, string? StrengthQuote, string Fix,
    string BetterVersion, string? GapPrompt, string Method);

public sealed record ApiDrillAnswer(
    string QuestionId, string AnswerText, int SecondsTaken,
    DateTime AnsweredAtUtc, ApiStarCheck Check,
    ApiEvaluation? Evaluation = null, ApiCoaching? Coaching = null,
    string? FollowUpQuestion = null, string? FollowUpAnswerText = null, string? StoryId = null);

public sealed record AnswerResult(
    string DrillId, ApiQuestion Question, ApiDrillAnswer? Answer = null,
    ApiEvaluation? Evaluation = null, ApiStarCheck? Check = null, string? FollowUp = null,
    int AnsweredCount = 0, int TotalQuestions = 0, bool Done = false);

public sealed record TranscribeResult(string Transcript, string Language, string Method);
public sealed record ApiError(string Error);
public sealed record DeleteResult(int DeletedSessions, int RemainingSessions, string Storage, string Note);

public sealed record ApiStoryUsage(string StoryId, string Title, int TimesUsed, DateTime? LastUsedUtc);
public sealed record ApiSessionSummary(
    string Id, string Mode, DateTime StartedAtUtc, int QuestionsAnswered,
    int TotalQuestions, double AverageStarCount, int RamblingCount, bool Done);
public sealed record ApiProgress(
    int TotalSessions, int TotalAnswers, double AverageStarCount,
    double AverageClarityScore, int RamblingAnswers,
    ApiStoryUsage[] StoryUsage, string[] OpenGaps,
    string[] RepeatedStoryWarnings, string NextQuestionId,
    string NextQuestionReason, ApiSessionSummary[] Sessions);
