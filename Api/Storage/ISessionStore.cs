// Mock Interview Coach — session storage behind an interface (Week 3).
//
// The plan chose Cosmos DB over Azure SQL because a session is a nested
// document (questions, answers, transcripts, scores, coaching) read and
// written whole. The interface keeps that swap possible, and the local
// file implementation means the app fully works with zero Azure setup —
// same pattern as SkinCheck's FileCheckStore.
//
// Delete-my-data goes through DeleteAllAsync: sessions, transcripts and
// scores live inside the session document, so deleting the documents
// deletes all of it together. Audio is never stored (transcribed in
// memory, then discarded), so there is no audio to delete.

namespace MockInterviewCoach.Api;

public interface ISessionStore
{
    /// <summary>"local-file" or "cosmos-db" — shown in /api/status.</summary>
    string Kind { get; }

    Task<Drill> CreateAsync(string mode, string[] questionIds, CancellationToken ct = default);
    Task<Drill?> GetAsync(string id, CancellationToken ct = default);
    Task SaveAsync(Drill drill, CancellationToken ct = default);
    Task<IReadOnlyList<Drill>> ListAsync(CancellationToken ct = default);

    /// <summary>Delete every session. Returns how many were deleted.</summary>
    Task<int> DeleteAllAsync(CancellationToken ct = default);
}
