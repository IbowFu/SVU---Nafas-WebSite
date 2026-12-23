namespace Nafas.Application.Exceptions;

/// <summary>Stable error codes. The web layer maps each to a localized message (resx key "err_{code}").</summary>
public static class AnalysisErrorCodes
{
    public const string EmptyFile = "empty_file";
    public const string FileTooLarge = "file_too_large";
    public const string UnsupportedMediaType = "unsupported_media_type";
    public const string InvalidImage = "invalid_image";
    public const string ImageTooSmall = "image_too_small";
    public const string ImageDimensionsTooLarge = "image_dimensions_too_large";
    public const string NotGrayscale = "not_grayscale";
    public const string AiUnavailable = "ai_unavailable";
    public const string AiBadResponse = "ai_bad_response";
    public const string Unknown = "unknown";

    public static readonly string[] All =
    {
        EmptyFile, FileTooLarge, UnsupportedMediaType, InvalidImage, ImageTooSmall,
        ImageDimensionsTooLarge, NotGrayscale, AiUnavailable, AiBadResponse, Unknown
    };
}

public sealed class AnalysisException : Exception
{
    public string Code { get; }

    public AnalysisException(string code, string? message = null, Exception? inner = null)
        : base(message ?? code, inner)
    {
        Code = code;
    }
}
