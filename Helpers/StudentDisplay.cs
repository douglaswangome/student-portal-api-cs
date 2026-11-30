using System.Globalization;
using Microsoft.AspNetCore.Html;

namespace student_portal_api_cs.Helpers;

/// <summary>Small helpers used by the Razor views to show student data nicely.</summary>
public static class StudentDisplay
{
    /// <summary>"2026-11-10" becomes "10 Nov 2026". Empty or unreadable values become a dash.</summary>
    public static string Date(string? iso) =>
        DateOnly.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("d MMM yyyy", CultureInfo.InvariantCulture)
            : "—";

    public static int? AgeYears(string? iso)
    {
        if (!DateOnly.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dob))
            return null;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var age = today.Year - dob.Year;
        if (today < dob.AddYears(age)) age--;
        return age;
    }

    /// <summary>The CSS class for a status badge. Brass is reserved for "still registering".</summary>
    public static string StatusClass(string? status)
    {
        var s = (status ?? "").ToLowerInvariant();
        if (s.Contains("current") || s.Contains("active")) return "status-current";
        if (s.Contains("registration")) return "status-registering";
        if (s.Contains("alumn") || s.Contains("graduat") || s.Contains("complet")) return "status-alumni";
        if (s.Contains("discontinu") || s.Contains("suspend") || s.Contains("expel")) return "status-stopped";
        return "status-other";
    }

    /// <summary>
    /// Shows <paramref name="text"/> with every match of <paramref name="term"/> wrapped in a
    /// highlight. The text is always HTML-encoded first, so a name like "&lt;script&gt;" can never run.
    /// </summary>
    public static IHtmlContent Highlight(string? text, string? term)
    {
        var builder = new HtmlContentBuilder();
        text ??= "";
        if (string.IsNullOrWhiteSpace(term) || term.Length < 2)
            return builder.Append(text); // Append() encodes the text for us

        var position = 0;
        while (position < text.Length)
        {
            var found = text.IndexOf(term, position, StringComparison.OrdinalIgnoreCase);
            if (found < 0) break;
            builder.Append(text[position..found]);
            builder.AppendHtml("<mark>");
            builder.Append(text.Substring(found, term.Length));
            builder.AppendHtml("</mark>");
            position = found + term.Length;
        }
        return builder.Append(text[position..]);
    }
}