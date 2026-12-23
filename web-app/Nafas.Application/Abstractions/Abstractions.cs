using Nafas.Application.Models;
using Nafas.Domain.Entities;

namespace Nafas.Application.Abstractions;

public interface IAiServiceClient
{
    Task<AiPredictionResult> PredictAsync(byte[] image, string fileName, CancellationToken ct = default);

    /// <summary>Cached. Returns null when the AI service is unreachable or the model is not loaded.</summary>
    Task<AiModelInfo?> GetModelInfoAsync(CancellationToken ct = default);
}

public interface IImageProcessor
{
    /// <summary>Validates the REAL format, dimensions and content; returns a clean re-encoded PNG (no metadata).</summary>
    ProcessedImage Sanitize(byte[] data);
}

public interface IImageStorage
{
    /// <returns>Path relative to the storage root.</returns>
    Task<string> SaveAsync(string userId, string kind, byte[] data, string extension, CancellationToken ct = default);
    Stream OpenRead(string relativePath);
    Task<byte[]> ReadAllBytesAsync(string relativePath, CancellationToken ct = default);
    Task DeleteAsync(string relativePath);
}

public interface IAnalysisRepository
{
    Task AddAsync(AnalysisRecord record, CancellationToken ct = default);
    Task<bool> PublicCodeExistsAsync(string code, CancellationToken ct = default);
    Task<AnalysisRecord?> GetForUserAsync(Guid id, string userId, CancellationToken ct = default);
    Task<PagedResult<AnalysisRecord>> QueryAsync(string userId, HistoryQuery query, CancellationToken ct = default);
    Task<UserStats> GetUserStatsAsync(string userId, CancellationToken ct = default);
    Task<GlobalStats> GetGlobalStatsAsync(CancellationToken ct = default);
    Task RemoveAsync(AnalysisRecord record, CancellationToken ct = default);
}

public interface IAnalysisService
{
    Task<AnalysisRecord> AnalyzeAsync(string userId, byte[] upload, CancellationToken ct = default);
    Task<bool> DeleteAsync(Guid id, string userId, CancellationToken ct = default);
}

public interface IReportService
{
    /// <param name="language">"ar" or "en"</param>
    byte[] BuildPdf(ReportData data, string language);
}

public interface IUserAdminService
{
    Task<IReadOnlyList<AdminUserInfo>> ListUsersAsync(CancellationToken ct = default);
    Task<IReadOnlyDictionary<string, int>> CountByRoleAsync(CancellationToken ct = default);

    /// <returns>null on success, otherwise a stable error code.</returns>
    Task<string?> SetRoleAsync(string actingAdminId, string userId, string role, CancellationToken ct = default);
    Task<string?> SetLockedAsync(string actingAdminId, string userId, bool locked, CancellationToken ct = default);
}
