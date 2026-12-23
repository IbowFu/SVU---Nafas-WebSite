using Nafas.Domain.Enums;

namespace Nafas.Domain.Entities;

/// <summary>
/// One analysed X-ray. Holds NO patient data: the public code is random and anonymous,
/// and the stored image is re-encoded (EXIF/ICC/XMP removed).
/// </summary>
public class AnalysisRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Anonymous, human-friendly id printed on reports, e.g. NF-7K2Q9.</summary>
    public string PublicCode { get; set; } = string.Empty;

    public string UserId { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public Verdict Verdict { get; set; }

    /// <summary>Probability of the predicted class (raw model output, not calibrated).</summary>
    public double Confidence { get; set; }

    /// <summary>P(PNEUMONIA) as produced by the model.</summary>
    public double PneumoniaProbability { get; set; }

    /// <summary>Operating threshold used when this record was produced.</summary>
    public double Threshold { get; set; }

    /// <summary>True when the score was close to the threshold (advise extra caution).</summary>
    public bool Borderline { get; set; }

    public int InferenceMs { get; set; }
    public string ModelVersion { get; set; } = string.Empty;

    /// <summary>Paths are relative to the storage root.</summary>
    public string OriginalPath { get; set; } = string.Empty;
    public string HeatmapPath { get; set; } = string.Empty;
    public string HeatmapContentType { get; set; } = "image/jpeg";

    // ---- Lesion localization (added later). ALL nullable: records created before the upgrade keep working. ----

    /// <summary>localized | diffuse_no_box | negative | detector_unavailable. Null = analysed before localization existed.</summary>
    public string? LocalizationStatus { get; set; }

    /// <summary>Serialized detector result (boxes as fractions of the original image + review flags). Null = none.</summary>
    public string? LocalizationJson { get; set; }

    /// <summary>Stored JPEG with the boxes drawn (used by the PDF report), relative to the storage root. Null = none.</summary>
    public string? LocalizedPath { get; set; }

    /// <summary>Version of the detector that produced the boxes (from detector_meta.json).</summary>
    public string? DetectorVersion { get; set; }
}
