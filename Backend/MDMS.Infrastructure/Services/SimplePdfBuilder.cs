using System.Globalization;
using System.Text;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Dependency-free PDF 1.4 document builder supporting multi-page tabular reports.
/// Uses WinAnsiEncoding with standard Helvetica / Helvetica-Bold fonts.
/// </summary>
public static class SimplePdfBuilder
{
    public static byte[] BuildTableReport(
        string title,
        IReadOnlyList<string> metadataLines,
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string>> rows,
        IReadOnlyList<string>? footerSummary = null)
    {
        const double pageWidth = 595.0;   // A4 width in points
        const double pageHeight = 842.0;  // A4 height in points
        const double marginLeft = 40.0;
        const double usableWidth = pageWidth - marginLeft * 2;
        const double rowHeight = 16.0;

        var pageStreams = new List<string>();
        var currentOps = new StringBuilder();
        double y = pageHeight - 48.0;

        void StartNewPage(bool includeHeaderBanner)
        {
            currentOps = new StringBuilder();
            y = pageHeight - 48.0;

            if (includeHeaderBanner)
            {
                // Title
                DrawText(currentOps, "F2", 15, marginLeft, y, title);
                y -= 20;

                foreach (var meta in metadataLines)
                {
                    DrawText(currentOps, "F1", 9, marginLeft, y, meta);
                    y -= 13;
                }
                y -= 6;
                DrawLine(currentOps, marginLeft, y, pageWidth - marginLeft, y);
                y -= 18;
            }
            else
            {
                DrawText(currentOps, "F2", 11, marginLeft, y, $"{title} (cont.)");
                y -= 20;
            }

            // Table header bar
            if (headers.Count > 0)
            {
                DrawTableRow(currentOps, "F2", 9, marginLeft, y, usableWidth, headers, isHeader: true);
                y -= 14;
                DrawLine(currentOps, marginLeft, y + 8, pageWidth - marginLeft, y + 8);
                y -= 6;
            }
        }

        StartNewPage(includeHeaderBanner: true);

        foreach (var row in rows)
        {
            if (y < 60.0)
            {
                pageStreams.Add(currentOps.ToString());
                StartNewPage(includeHeaderBanner: false);
            }
            DrawTableRow(currentOps, "F1", 8.5, marginLeft, y, usableWidth, row, isHeader: false);
            y -= rowHeight;
        }

        if (footerSummary is { Count: > 0 })
        {
            if (y < 55.0 + footerSummary.Count * 14)
            {
                pageStreams.Add(currentOps.ToString());
                currentOps = new StringBuilder();
                y = pageHeight - 50.0;
            }
            y -= 8;
            DrawLine(currentOps, marginLeft, y, pageWidth - marginLeft, y);
            y -= 15;
            foreach (var line in footerSummary)
            {
                DrawText(currentOps, "F2", 9.5, marginLeft, y, line);
                y -= 14;
            }
        }

        pageStreams.Add(currentOps.ToString());
        return AssemblePdf(pageWidth, pageHeight, pageStreams);
    }

    private static void DrawTableRow(
        StringBuilder sb,
        string font,
        double fontSize,
        double startX,
        double y,
        double totalWidth,
        IReadOnlyList<string> cols,
        bool isHeader)
    {
        if (cols.Count == 0) return;
        var colWidth = totalWidth / cols.Count;
        var maxChars = Math.Max(6, (int)(colWidth / (fontSize * 0.52)));

        for (var i = 0; i < cols.Count; i++)
        {
            var text = cols[i] ?? string.Empty;
            if (text.Length > maxChars)
                text = text[..Math.Max(1, maxChars - 3)] + "...";
            DrawText(sb, font, fontSize, startX + i * colWidth, y, text);
        }
    }

    private static void DrawText(StringBuilder sb, string font, double size, double x, double y, string text)
    {
        var safe = EscapePdfString(SanitizeWinAnsi(text));
        sb.Append("BT /").Append(font).Append(' ')
          .Append(size.ToString("0.##", CultureInfo.InvariantCulture)).Append(" Tf ")
          .Append(x.ToString("0.##", CultureInfo.InvariantCulture)).Append(' ')
          .Append(y.ToString("0.##", CultureInfo.InvariantCulture)).Append(" Td (")
          .Append(safe).Append(") Tj ET\n");
    }

    private static void DrawLine(StringBuilder sb, double x1, double y1, double x2, double y2)
    {
        sb.Append("0.5 w ")
          .Append(x1.ToString("0.##", CultureInfo.InvariantCulture)).Append(' ')
          .Append(y1.ToString("0.##", CultureInfo.InvariantCulture)).Append(" m ")
          .Append(x2.ToString("0.##", CultureInfo.InvariantCulture)).Append(' ')
          .Append(y2.ToString("0.##", CultureInfo.InvariantCulture)).Append(" l S\n");
    }

    private static string SanitizeWinAnsi(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var replaced = input
            .Replace("₹", "Rs.")
            .Replace("—", "-")
            .Replace("–", "-")
            .Replace("•", "*");
        var sb = new StringBuilder(replaced.Length);
        foreach (var ch in replaced)
            sb.Append(ch >= 32 && ch <= 126 ? ch : ' ');
        return sb.ToString();
    }

    private static string EscapePdfString(string input) =>
        input.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

    private static byte[] AssemblePdf(double pageWidth, double pageHeight, List<string> pageStreams)
    {
        // Object layout:
        // 1: Catalog
        // 2: Pages
        // 3: Font F1 (Helvetica)
        // 4: Font F2 (Helvetica-Bold)
        // For each page i (0..n-1):
        //   5 + i*2: Page object
        //   6 + i*2: Content stream object

        using var ms = new MemoryStream();
        var offsets = new List<long> { 0 }; // index 0 unused

        void WriteAscii(string text)
        {
            var bytes = Encoding.ASCII.GetBytes(text);
            ms.Write(bytes, 0, bytes.Length);
        }

        WriteAscii("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n");

        var pageObjIds = new List<int>();
        for (var i = 0; i < pageStreams.Count; i++)
            pageObjIds.Add(5 + i * 2);

        // 1: Catalog
        offsets.Add(ms.Position);
        WriteAscii("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        // 2: Pages
        offsets.Add(ms.Position);
        var kids = string.Join(" ", pageObjIds.Select(id => $"{id} 0 R"));
        WriteAscii($"2 0 obj\n<< /Type /Pages /Kids [ {kids} ] /Count {pageObjIds.Count} >>\nendobj\n");

        // 3: F1 Helvetica
        offsets.Add(ms.Position);
        WriteAscii("3 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n");

        // 4: F2 Helvetica-Bold
        offsets.Add(ms.Position);
        WriteAscii("4 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>\nendobj\n");

        var wStr = pageWidth.ToString("0.##", CultureInfo.InvariantCulture);
        var hStr = pageHeight.ToString("0.##", CultureInfo.InvariantCulture);

        for (var i = 0; i < pageStreams.Count; i++)
        {
            var pageId = 5 + i * 2;
            var contentId = 6 + i * 2;
            var streamBytes = Encoding.ASCII.GetBytes(pageStreams[i]);

            offsets.Add(ms.Position);
            WriteAscii($"{pageId} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {wStr} {hStr}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {contentId} 0 R >>\nendobj\n");

            offsets.Add(ms.Position);
            WriteAscii($"{contentId} 0 obj\n<< /Length {streamBytes.Length} >>\nstream\n");
            ms.Write(streamBytes, 0, streamBytes.Length);
            WriteAscii("\nendstream\nendobj\n");
        }

        var xrefPos = ms.Position;
        WriteAscii($"xref\n0 {offsets.Count}\n");
        WriteAscii("0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++)
            WriteAscii($"{offsets[i]:D10} 00000 n \n");

        WriteAscii($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF\n");
        return ms.ToArray();
    }
}
