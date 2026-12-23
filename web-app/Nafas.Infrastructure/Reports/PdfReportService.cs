using System.Globalization;
using System.Reflection;
using Nafas.Application.Abstractions;
using Nafas.Application.Models;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Nafas.Infrastructure.Reports;

/// <summary>
/// One-page A4 report in Arabic (RTL) or English (LTR). IBM Plex Sans Arabic is embedded and
/// covers both scripts. Numbers are wrapped in LRM so "92.4%" never gets reordered inside RTL text.
/// </summary>
public sealed class PdfReportService : IReportService
{
    private const string Font = "IBM Plex Sans Arabic";
    private const string Ink = "#0B1220";
    private const string Muted = "#4B5563";
    private const string Teal = "#0F7F73";
    private const string Coral = "#C0392B";
    private const string AmberBg = "#FFF6E5";
    private const string Amber = "#B7791F";

    // Brand logo (light-background lockup) embedded as a resource, one per language.
    private static readonly byte[] LogoAr = LoadResource("nafas-logo-ar-compact-light.png");
    private static readonly byte[] LogoEn = LoadResource("nafas-logo-en-compact-light.png");

    private static byte[] LoadResource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
                           ?? throw new InvalidOperationException($"Embedded resource {name} not found.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    static PdfReportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var asm = Assembly.GetExecutingAssembly();
        foreach (var name in new[] { "IBMPlexSansArabic-Regular.ttf", "IBMPlexSansArabic-Bold.ttf" })
        {
            using var stream = asm.GetManifestResourceStream(name)
                               ?? throw new InvalidOperationException($"Embedded font {name} not found.");
            FontManager.RegisterFont(stream);
        }
    }

    public byte[] BuildPdf(ReportData d, string language)
    {
        var rtl = language != "en";
        var s = ReportStrings.For(rtl ? "ar" : "en");
        var pneumonia = d.Verdict.Equals("Pneumonia", StringComparison.OrdinalIgnoreCase);
        var accent = pneumonia ? Coral : Teal;

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(34);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(t =>
                {
                    var style = t.FontFamily(Font).FontSize(10.5f).FontColor(Ink).LineHeight(1.35f);
                    return rtl ? style.DirectionFromRightToLeft() : style.DirectionFromLeftToRight();
                });

                var header = page.Header();
                var content = page.Content();
                var footer = page.Footer();
                if (rtl)
                {
                    header = header.ContentFromRightToLeft();
                    content = content.ContentFromRightToLeft();
                    footer = footer.ContentFromRightToLeft();
                }

                var logo = rtl ? LogoAr : LogoEn;
                header.Element(c => ComposeHeader(c, s, d, logo));
                content.Element(c => ComposeBody(c, s, d, pneumonia, accent, rtl));
                footer.Element(c => ComposeFooter(c, s));
            });
        });

        return document.GeneratePdf();
    }

    // ------------------------------------------------------------------ parts
    private static void ComposeHeader(IContainer c, ReportStrings s, ReportData d, byte[] logo)
    {
        c.PaddingBottom(10).BorderBottom(1).BorderColor("#D6DAE0").Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                col.Item().Height(46).Image(logo).FitArea();
                col.Item().PaddingTop(2).Text(s.BrandSub).FontSize(9).FontColor(Muted);
            });

            row.AutoItem().AlignMiddle().Text(Ltr(d.PublicCode)).FontSize(13).Bold().FontColor(Ink);
        });
    }

    private static void ComposeBody(IContainer c, ReportStrings s, ReportData d, bool pneumonia, string accent, bool rtl)
    {
        c.PaddingTop(14).Column(col =>
        {
            col.Spacing(12);

            col.Item().Text(s.Title).FontSize(16).Bold();

            // Verdict panel
            col.Item().Border(1.5f).BorderColor(accent).Background(pneumonia ? "#FDF0EE" : "#EAF7F5")
                .Padding(14).Column(v =>
                {
                    v.Spacing(4);
                    v.Item().Text(pneumonia ? s.VerdictPneumonia : s.VerdictNormal)
                        .FontSize(20).Bold().FontColor(accent);
                    if (d.Borderline)
                        v.Item().Text(s.BorderlineNote).FontSize(10).FontColor(Amber).SemiBold();
                });

            // Key numbers
            col.Item().Row(row =>
            {
                row.Spacing(8);
                Stat(row.RelativeItem(), s.IndicatorLabel, Pct(d.PneumoniaProbability));
                Stat(row.RelativeItem(), s.ConfidenceLabel, Pct(d.Confidence));
                Stat(row.RelativeItem(), s.ThresholdLabel, Pct(d.Threshold));
            });

            // Metadata
            col.Item().Column(m =>
            {
                m.Spacing(2);
                Meta(m, s.ReportId, Ltr(d.PublicCode));
                Meta(m, s.Date, Ltr(d.CreatedAtUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC"));
                Meta(m, s.ModelVersion, Ltr(d.ModelVersion));
                Meta(m, s.InferenceTime, Ltr(d.InferenceMs.ToString(CultureInfo.InvariantCulture) + " ms"));
            });

            // Images
            col.Item().Row(row =>
            {
                row.Spacing(10);
                ImageBox(row.RelativeItem(), s.OriginalImage, d.OriginalImage);
                ImageBox(row.RelativeItem(), s.HeatmapImage, d.HeatmapImage);
            });
            col.Item().Text(s.HeatmapCaption).FontSize(8.5f).FontColor(Muted).Italic();

            // Lesion localization (only for records that have it; older records render exactly as before)
            if (HasLocalizationSection(d))
                col.Item().ShowEntire().Element(x => ComposeFoci(x, s, d, rtl));

            // Explanation
            col.Item().Column(e =>
            {
                e.Spacing(3);
                e.Item().Text(s.ExplainHeading).FontSize(12).Bold();
                e.Item().Text(pneumonia ? s.ExplainPneumonia : s.ExplainNormal);
            });

            // Mandatory disclaimer
            col.Item().Border(1).BorderColor(Amber).Background(AmberBg).Padding(10).Column(x =>
            {
                x.Spacing(3);
                x.Item().Text(s.Disclaimer).Bold().FontSize(11.5f);
                x.Item().Text(s.DisclaimerExtra).FontSize(9).FontColor(Muted);
            });
        });
    }

    private static bool HasBoxes(ReportData d) => d.Detections is { Count: > 0 };

    private static bool HasLocalizationSection(ReportData d) =>
        HasBoxes(d) || d.LocalizationStatus == "diffuse_no_box" || d.ReviewRequired;

    private static void ComposeFoci(IContainer c, ReportStrings s, ReportData d, bool rtl)
    {
        c.Column(col =>
        {
            col.Spacing(6);
            col.Item().Text(s.FociHeading).FontSize(12).Bold();

            if (HasBoxes(d))
            {
                col.Item().Row(row =>
                {
                    row.Spacing(10);
                    if (d.LocalizedImage is { Length: > 0 })
                        ImageBox(row.RelativeItem(), s.FociImage, d.LocalizedImage);

                    row.RelativeItem().Column(list =>
                    {
                        list.Spacing(3);
                        list.Item().Row(h =>
                        {
                            h.ConstantItem(20).Text(string.Empty);
                            h.RelativeItem().Text(s.FociColRegion).FontSize(8.5f).FontColor(Muted).SemiBold();
                            h.ConstantItem(52).Text(s.FociColConfidence).FontSize(8.5f).FontColor(Muted).SemiBold();
                        });
                        var index = 0;
                        foreach (var det in d.Detections!)
                        {
                            index++;
                            var number = index;
                            var region = rtl ? det.RegionAr : det.RegionEn;
                            list.Item().BorderTop(1).BorderColor("#D6DAE0").PaddingTop(3).Row(r =>
                            {
                                r.ConstantItem(20).Text(Ltr(number.ToString(CultureInfo.InvariantCulture))).FontSize(9.5f).Bold();
                                r.RelativeItem().Text(region).FontSize(9.5f);
                                r.ConstantItem(52).Text(Pct(det.Confidence)).FontSize(9.5f).Bold();
                            });
                        }
                    });
                });
            }
            else if (d.LocalizationStatus == "diffuse_no_box")
            {
                col.Item().Text(s.FociNone).FontSize(10);
            }

            if (d.SecondaryAttempted && HasBoxes(d))
                col.Item().Text(s.FociSecondary).FontSize(9.5f).FontColor(Amber).SemiBold();
            if (d.ReviewRequired)
                col.Item().Text(s.FociReview).FontSize(9.5f).FontColor(Coral).SemiBold();

            col.Item().Text(s.FociCaption).FontSize(8.5f).FontColor(Muted).Italic();
        });
    }

    private static void ComposeFooter(IContainer c, ReportStrings s)
    {
        c.BorderTop(1).BorderColor("#D6DAE0").PaddingTop(6).Row(row =>
        {
            row.RelativeItem().Text(s.Disclaimer).FontSize(8.5f).FontColor(Muted);
            row.AutoItem().Text(t =>
            {
                t.DefaultTextStyle(x => x.FontSize(8.5f).FontColor(Muted));
                t.Span($"{s.Page} ");
                t.CurrentPageNumber();
                t.Span($" {s.Of} ");
                t.TotalPages();
            });
        });
    }

    // ---------------------------------------------------------------- helpers
    private static void Stat(IContainer c, string label, string value)
    {
        c.Border(1).BorderColor("#D6DAE0").Padding(8).Column(col =>
        {
            col.Item().Text(label).FontSize(8.5f).FontColor(Muted);
            col.Item().Text(value).FontSize(17).Bold();
        });
    }

    private static void Meta(ColumnDescriptor col, string label, string value)
    {
        col.Item().Row(r =>
        {
            r.ConstantItem(110).Text(label).FontColor(Muted).FontSize(9.5f);
            r.RelativeItem().Text(value).FontSize(9.5f);
        });
    }

    private static void ImageBox(IContainer c, string caption, byte[] image)
    {
        c.Column(col =>
        {
            col.Spacing(4);
            col.Item().Text(caption).FontSize(9).SemiBold();
            col.Item().Border(1).BorderColor("#D6DAE0").Background("#0B1220").Height(210).AlignCenter().AlignMiddle()
                .Image(image).FitArea();
        });
    }

    private static string Pct(double v) => Ltr((v * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%");

    /// <summary>Wraps text in LEFT-TO-RIGHT MARKs so digits/Latin never reorder inside RTL text.</summary>
    private static string Ltr(string s) => "\u200E" + s + "\u200E";
}
