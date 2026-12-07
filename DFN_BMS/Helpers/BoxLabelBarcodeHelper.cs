using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace DFN_BMS.Helpers
{
    /// <summary>
    /// Barcode parser used only by Box Label Generation.
    /// TYPE1 = Hyundai / GS1-128 DataMatrix.
    /// TYPE2 = KIA plain text: PartNo Date SerialNo.
    /// This class is independent from the existing Part Scan BarcodeParser.
    /// </summary>
    public static class BoxLabelBarcodeHelper
    {
        public static (string? PartNo, string? SerialNo, int Qty) Parse(
            string barcode,
            string? barcodeType)
        {
            if (string.IsNullOrWhiteSpace(barcode))
                return (null, null, 1);

            var type = (barcodeType ?? string.Empty).Trim().ToUpperInvariant();

            if (type == "TYPE1")
                return ParseHyundai(barcode);

            if (type == "TYPE2")
                return ParseKia(barcode);

            // Fallback only when the Part Master barcode type is not configured.
            return barcode.TrimStart().StartsWith("[)>", StringComparison.Ordinal)
                ? ParseHyundai(barcode)
                : ParseKia(barcode);
        }

        // TYPE2 / KIA format: 28530-08360 170726 101037
        private static (string?, string?, int) ParseKia(string barcode)
        {
            var clean = CleanTrailer(barcode.Trim());
            var tokens = Regex.Split(clean, @"\s+")
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToArray();

            if (tokens.Length < 3)
                return (null, null, 1);

            var partNo = CleanTrailer(tokens[0]);
            var serialNo = CleanTrailer(tokens[2]);

            return (string.IsNullOrWhiteSpace(partNo) ? null : partNo,
                    string.IsNullOrWhiteSpace(serialNo) ? null : serialNo,
                    1);
        }

        // TYPE1 / Hyundai GS1-128 DataMatrix format.
        private static (string?, string?, int) ParseHyundai(string barcode)
        {
            char[] separators = { '\u001D', '\u001E', '\u001C', '\u0004' };

            // Prefer actual GS / RS / FS / EOT separators when scanner sends them.
            if (barcode.IndexOfAny(separators) >= 0)
            {
                var fields = barcode
                    .Split(separators, StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim())
                    .Where(x => x.Length > 1)
                    .ToList();

                var pField = fields.FirstOrDefault(x =>
                    x.StartsWith("P", StringComparison.OrdinalIgnoreCase));

                var tField = fields.FirstOrDefault(x =>
                    x.StartsWith("T", StringComparison.OrdinalIgnoreCase) &&
                    x.Length > 7 && char.IsDigit(x[1]));

                if (pField != null && tField != null)
                {
                    return (
                        CleanTrailer(pField.Substring(1)),
                        CleanTrailer(tField.Substring(1)),
                        1);
                }
            }

            // Scanner may strip control characters. Extract P part and T serial fields.
            var partMatch = Regex.Match(
                barcode,
                @"P([0-9]{5}[A-Z][0-9A-Z]+)",
                RegexOptions.IgnoreCase);

            var serialMatch = Regex.Match(
                barcode,
                @"T(\d{6}[A-Z0-9]+)",
                RegexOptions.IgnoreCase);

            string? partNo = partMatch.Success
                ? CleanTrailer(partMatch.Groups[1].Value)
                : null;

            string? serialNo = serialMatch.Success
                ? CleanTrailer(serialMatch.Groups[1].Value)
                : null;

            // Fallback: any P-prefixed field with at least five characters.
            if (partNo == null)
            {
                var fallbackPart = Regex.Match(
                    barcode,
                    @"(?<![A-Z0-9])P([A-Z0-9]{5,})",
                    RegexOptions.IgnoreCase);

                if (fallbackPart.Success)
                    partNo = CleanTrailer(fallbackPart.Groups[1].Value);
            }

            // Optional box-QR pattern: 28700T12345 10 1234567890.
            var boxQrMatch = Regex.Match(
                barcode,
                @"(28700T\d+)\s+(\d+)\s+(\d{10,})\$?",
                RegexOptions.IgnoreCase);

            if (boxQrMatch.Success && int.TryParse(boxQrMatch.Groups[2].Value, out var qty))
            {
                return (
                    CleanTrailer(boxQrMatch.Groups[1].Value),
                    CleanTrailer(boxQrMatch.Groups[3].Value),
                    qty);
            }

            // Last serial fallback: choose the longest T-prefixed field.
            if (serialNo == null)
            {
                var tMatches = Regex.Matches(
                    barcode,
                    @"T([A-Z0-9]{6,})",
                    RegexOptions.IgnoreCase);

                serialNo = tMatches
                    .Cast<Match>()
                    .Select(x => CleanTrailer(x.Groups[1].Value))
                    .OrderByDescending(x => x.Length)
                    .FirstOrDefault();
            }

            return (partNo, serialNo, 1);
        }

        private static string CleanTrailer(string value)
        {
            return (value ?? string.Empty).Trim().TrimEnd('#', '$', ' ', '\0', '\r', '\n');
        }
    }
}
