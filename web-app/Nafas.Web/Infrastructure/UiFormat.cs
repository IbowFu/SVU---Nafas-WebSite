using System.Globalization;
using Nafas.Domain.Enums;

namespace Nafas.Web.Infrastructure;

/// <summary>
/// Formatting that is identical in Arabic and English: Western digits (0-9) everywhere, a "." decimal
/// separator, and UTC timestamps. The browser re-renders timestamps in the viewer's local time.
/// </summary>
public static class UiFormat
{
    public static string Percent(double fraction, int decimals = 1) =>
        (fraction * 100).ToString("F" + decimals, CultureInfo.InvariantCulture);

    public static string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    public static string Fixed(double value, int decimals = 2) => value.ToString("F" + decimals, CultureInfo.InvariantCulture);

    public static string DateUtc(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";

    public static string Iso(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    public static string VerdictKey(Verdict v) => v == Verdict.Pneumonia ? "pneumonia" : "normal";

    public static bool IsArabic => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";
}
