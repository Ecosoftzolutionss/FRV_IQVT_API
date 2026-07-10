using System.Text.RegularExpressions;

namespace DFN_BMS.Helpers
{
    public static class BarcodeParser
    {
        /// <summary>
        /// Parses a GS1-128 barcode that may or may not have control character separators.
        ///
        /// Known barcode structure (Notepad++ shows GS/RS as highlight blocks):
        ///   [)> RS 06 GS VT9JH GS P28700T7230 GS SYF51 GS GS T260516C1B2A00654484 GS 1A0000 GS GS GS RS EOT #$
        ///
        /// When browser strips control chars, it arrives as:
        ///   [)>06VT9JHP28700T7230SYF51T260516C1B2A00654851A0000#$
        ///
        /// Rules:
        ///   Part No  → the field starting with "P" that matches a known part number pattern
        ///              (alphanumeric, typically 10-15 chars)
        ///   Serial   → the field starting with "T" that is followed by a DATE (6 digits YYMMDD)
        ///              e.g. T260516C1B2A00654484  (260516 = 2026-05-16)
        ///              This distinguishes the serial "T260516..." from "T7230" inside the part no.
        /// </summary>
        public static (string? PartNo, string? SerialNo, int Qty) Parse(string barcode)
        {
            if (string.IsNullOrWhiteSpace(barcode))
                return (null, null, 1);

            // ── Strategy 1: split on real GS1 control characters ─────────────
            // GS=0x1D, RS=0x1E, FS=0x1C, EOT=0x04
            char[] ctrlSeparators = { '\u001D', '\u001E', '\u001C', '\u0004' };

            if (barcode.IndexOfAny(ctrlSeparators) >= 0)
            {
                var fields = barcode
                    .Split(ctrlSeparators, StringSplitOptions.RemoveEmptyEntries)
                    .Select(f => f.Trim())
                    .Where(f => f.Length > 1)
                    .ToList();

                string? pField = fields.FirstOrDefault(f => f.StartsWith("P"))?.Substring(1);
                // Serial: starts with T followed by 6 digits (date YYMMDD)
                string? tField = fields
                    .FirstOrDefault(f => f.StartsWith("T") && f.Length > 7 && char.IsDigit(f[1]))
                    ?.Substring(1);

                if (pField != null && tField != null)
                    return (
                        CleanTrailer(pField),
                        CleanTrailer(tField),
                        1
                    );
            }

            // ── Strategy 2: no control chars — use specific regex patterns ───
            // Part No pattern:  P followed by alphanumeric (not starting with digit date)
            //   e.g. P28700T7230  → group = 28700T7230
            var partMatch = Regex.Match(barcode, @"P([0-9]{5}[A-Z][0-9A-Z]+)");

            // Serial pattern: T followed by 6 digits (YYMMDD date) then alphanumeric
            //   e.g. T260516C1B2A00654484  → group = 260516C1B2A00654484
            //   This will NOT match T7230 because 7230 is only 4 digits (not a valid date)
            var serialMatch = Regex.Match(barcode, @"T(\d{6}[A-Z0-9]+)");

            string? partNo = partMatch.Success ? CleanTrailer(partMatch.Groups[1].Value) : null;
            string? serialNo = serialMatch.Success ? CleanTrailer(serialMatch.Groups[1].Value) : null;

            // ── Strategy 3: fallback — any P-field and longest T-field ────────
            if (partNo == null)
            {
                var pm = Regex.Match(barcode, @"(?<![A-Z0-9])P([A-Z0-9]{5,})");
                if (pm.Success) partNo = CleanTrailer(pm.Groups[1].Value);
            }

            // BOX QR
            var boxQrMatch = Regex.Match(
     barcode,
     @"(28700T\d+)\s+(\d+)\s+(\d{10,})\$?"
 );

            if (boxQrMatch.Success)
            {
                return (
                    boxQrMatch.Groups[1].Value,
                    boxQrMatch.Groups[3].Value,
                    int.Parse(boxQrMatch.Groups[2].Value)
                );
            }

            // GS1 fallback
            if (serialNo == null)
            {
                var tMatches = Regex.Matches(barcode, @"T([A-Z0-9]{6,})");
                serialNo = tMatches.Cast<Match>()
                    .Select(m => CleanTrailer(m.Groups[1].Value))
                    .OrderByDescending(s => s.Length)
                    .FirstOrDefault();
            }
            // BOX QR FORMAT
            // TK5C28700T7230 2 0704202660001$
            return (partNo, serialNo, 1);
        }
        private static string CleanTrailer(string s)
            => s.TrimEnd('#', '$', ' ', '\0');
    }
}
