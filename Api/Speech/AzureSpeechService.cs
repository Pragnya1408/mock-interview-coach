// Mock Interview Coach — Azure Speech over REST (Week 2).
//
// Voice in: short-audio speech-to-text. The browser records, converts
// to 16 kHz mono WAV (wwwroot/js/voice.js), and posts the bytes here.
// Voice out: text-to-speech returns MP3 for playback.
// Plain HttpClient REST — no Speech SDK package needed.
//
// Config-driven only: key + region from user-secrets / env / Key
// Vault. No Speech resource is created from code; until Pragnya
// creates one and sets the secrets, SpeechConfigured is false, the
// endpoints return a clear 503 with the banner text, and text mode
// carries the drill. Audio is transcribed in memory and discarded —
// never stored, never scored unseen: the transcript comes back to
// the screen for her to read and edit before submitting.

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MockInterviewCoach.Api;

public sealed class AzureSpeechService(CoachConfig config, IHttpClientFactory httpFactory)
{
    public bool Configured => config.SpeechConfigured;

    public sealed record SpeechResult<T>(T? Value, string? Error)
    {
        public bool Ok => Error is null;
    }

    /// <summary>Transcribe 16 kHz mono WAV bytes. Error text is safe to show.</summary>
    public async Task<SpeechResult<string>> TranscribeAsync(byte[] wavBytes, CancellationToken ct = default)
    {
        if (!Configured)
            return new SpeechResult<string>(null,
                "Voice is not configured (no Azure Speech key/region yet). Use text mode — type your answer as you would say it.");
        if (wavBytes.Length == 0)
            return new SpeechResult<string>(null, "No audio received. Record again, or type your answer.");
        // Short-audio REST caps around 60 seconds; ~2 MB of 16 kHz WAV.
        if (wavBytes.Length > 4_000_000)
            return new SpeechResult<string>(null,
                "That recording is too long for short-audio transcription. Aim for about 90 seconds, or type your answer.");

        var url = $"https://{config.SpeechRegion}.stt.speech.microsoft.com" +
                  $"/speech/recognition/conversation/cognitiveservices/v1?language={config.SpeechLanguage}&format=detailed";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Add("Ocp-Apim-Subscription-Key", config.SpeechKey);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Content = new ByteArrayContent(wavBytes);
            request.Content.Headers.ContentType =
                MediaTypeHeaderValue.Parse("audio/wav; codecs=audio/pcm; samplerate=16000");

            var http = httpFactory.CreateClient("speech");
            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                return new SpeechResult<string>(null,
                    $"Azure Speech transcription failed ({(int)response.StatusCode}). " +
                    "Check the Speech key and region in user-secrets. Text mode still works.");

            using var doc = JsonDocument.Parse(body);
            var status = doc.RootElement.TryGetProperty("RecognitionStatus", out var rs) ? rs.GetString() : null;
            var text = doc.RootElement.TryGetProperty("DisplayText", out var dt) ? dt.GetString() : null;
            if (status != "Success" || string.IsNullOrWhiteSpace(text))
                return new SpeechResult<string>(null,
                    "Azure Speech heard no clear speech in that recording. Nothing was scored — record again closer to the mic, or type your answer.");
            return new SpeechResult<string>(text.Trim(), null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new SpeechResult<string>(null,
                "Could not reach Azure Speech. Nothing was scored — check the connection, or type your answer.");
        }
    }

    /// <summary>Synthesise speech (MP3 bytes) for a question or follow-up.</summary>
    public async Task<SpeechResult<byte[]>> SpeakAsync(string text, CancellationToken ct = default)
    {
        if (!Configured)
            return new SpeechResult<byte[]>(null,
                "Voice is not configured (no Azure Speech key/region yet). Read the question on screen instead.");
        if (string.IsNullOrWhiteSpace(text))
            return new SpeechResult<byte[]>(null, "Nothing to speak.");

        var url = $"https://{config.SpeechRegion}.tts.speech.microsoft.com/cognitiveservices/v1";
        var ssml = $"""
            <speak version='1.0' xml:lang='{config.SpeechLanguage}'>
              <voice name='{config.SpeechVoice}'>{EscapeXml(text)}</voice>
            </speak>
            """;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url);
            request.Headers.Add("Ocp-Apim-Subscription-Key", config.SpeechKey);
            request.Headers.Add("X-Microsoft-OutputFormat", "audio-16khz-128kbitrate-mono-mp3");
            request.Headers.Add("User-Agent", "MockInterviewCoach");
            request.Content = new StringContent(ssml, Encoding.UTF8, "application/ssml+xml");

            var http = httpFactory.CreateClient("speech");
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return new SpeechResult<byte[]>(null,
                    $"Azure Speech text-to-speech failed ({(int)response.StatusCode}). " +
                    "Check the Speech key, region and voice name. The question is on screen.");
            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            return bytes.Length == 0
                ? new SpeechResult<byte[]>(null, "Azure Speech returned no audio. The question is on screen.")
                : new SpeechResult<byte[]>(bytes, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new SpeechResult<byte[]>(null,
                "Could not reach Azure Speech. The question is on screen — read it and answer by voice or text.");
        }
    }

    private static string EscapeXml(string text) => text
        .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
        .Replace("\"", "&quot;").Replace("'", "&apos;");
}
