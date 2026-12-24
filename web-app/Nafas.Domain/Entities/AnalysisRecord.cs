using Nafas.Domain.Enums;

namespace Nafas.Domain.Entities;

public class AnalysisRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();

        public string PublicCode { get; set; } = string.Empty;

    public string UserId { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public Verdict Verdict { get; set; }

        public double Confidence { get; set; }

        public double PneumoniaProbability { get; set; }

        public double Threshold { get; set; }

        public bool Borderline { get; set; }

    public int InferenceMs { get; set; }
    public string ModelVersion { get; set; } = string.Empty;

        public string OriginalPath { get; set; } = string.Empty;
    public string HeatmapPath { get; set; } = string.Empty;
    public string HeatmapContentType { get; set; } = "image/jpeg";

        public string? LocalizationStatus { get; set; }

        public string? LocalizationJson { get; set; }

        public string? LocalizedPath { get; set; }

        public string? DetectorVersion { get; set; }
}
