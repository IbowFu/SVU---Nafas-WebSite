namespace Nafas.Application.Options;

public sealed class AiServiceOptions
{
    public const string Section = "AiService";

    public string BaseUrl { get; set; } = "http://127.0.0.1:8000";
    public string? ApiKey { get; set; }

        public int AttemptTimeoutSeconds { get; set; } = 30;

        public int TotalTimeoutSeconds { get; set; } = 75;

    public int RetryCount { get; set; } = 2;
}

public sealed class StorageOptions
{
    public const string Section = "Storage";

        public string RootPath { get; set; } = "App_Data/storage";
}

public sealed class UploadOptions
{
    public const string Section = "Upload";

    public int MaxFileMb { get; set; } = 10;
    public int MinSidePx { get; set; } = 128;
    public int MaxSidePx { get; set; } = 12000;

        public int StoredMaxSidePx { get; set; } = 1600;

    public long MaxFileBytes => (long)MaxFileMb * 1024 * 1024;
}
