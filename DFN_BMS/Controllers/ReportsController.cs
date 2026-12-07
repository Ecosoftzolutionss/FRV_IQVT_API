using DFN_BMS.DB;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DFN_BMS.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ReportsController : ControllerBase
    {
        private readonly AppDbContext _context;

        public ReportsController(AppDbContext context)
        {
            _context = context;
        }

        // GET /api/reports
        [HttpGet]
        public async Task<IActionResult> GetReports(
            string? fromDate,
            string? toDate,
            string? despatchId,
            string? search,
            int page = 1,
            int pageSize = 10)
        {
            try
            {
                if (page < 1)
                    page = 1;

                if (pageSize < 1)
                    pageSize = 10;

                var rows = await BuildReportRows(
                    fromDate,
                    toDate,
                    despatchId,
                    search);

                var totalRecords = rows.Count;

                var pagedData = rows
                    .OrderByDescending(r => r.created_Date)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .ToList();

                return Ok(new
                {
                    totalRecords,
                    page,
                    pageSize,
                    data = pagedData
                });
            }
            catch (Exception ex)
            {
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new
                    {
                        message = "Failed to load reports.",
                        error = ex.Message
                    });
            }
        }

        // GET /api/reports/export
        // Returns all filtered records for Excel export.
        [HttpGet("export")]
        public async Task<IActionResult> Export(
            string? fromDate,
            string? toDate,
            string? despatchId,
            string? search)
        {
            try
            {
                var rows = await BuildReportRows(
                    fromDate,
                    toDate,
                    despatchId,
                    search);

                var data = rows
                    .OrderByDescending(r => r.created_Date)
                    .ToList();

                return Ok(new
                {
                    totalRecords = data.Count,
                    data
                });
            }
            catch (Exception ex)
            {
                return StatusCode(
                    StatusCodes.Status500InternalServerError,
                    new
                    {
                        message = "Failed to export report.",
                        error = ex.Message
                    });
            }
        }

        private async Task<List<ReportRow>> BuildReportRows(
            string? fromDate,
            string? toDate,
            string? despatchId,
            string? search)
        {
            DateTime? from = string.IsNullOrEmpty(fromDate)
                ? null
                : DateTime.TryParse(fromDate, out var f)
                    ? f
                    : null;

            DateTime? to = string.IsNullOrEmpty(toDate)
                ? null
                : DateTime.TryParse(toDate, out var t)
                    ? t.Date.AddDays(1).AddTicks(-1)
                    : null;

            var invoices = await _context.Invoices
                .OrderByDescending(x => x.CreatedOn)
                .ToListAsync();

            var gateExits = await _context.GateExit
                .ToListAsync();

            var users = await _context.UserMasters
                .ToListAsync();

            var headers = await _context.PartScanHeader
                .ToListAsync();

            var details = await _context.PartScanDetails
                .ToListAsync();

            var customers = await _context.CustomerMasters
                .ToListAsync();

            var rows = invoices.Select(i =>
            {
                // IMPORTANT:
                // GateExitController creates one GateExit record per invoice.
                // Therefore, match GateExit using Invoice Number.
                // Trim + OrdinalIgnoreCase also avoids false Pending status
                // caused by spaces/case differences.
                var gate = gateExits.FirstOrDefault(g =>
                    string.Equals(
                        g.Invoice_Number?.Trim(),
                        i.InvoiceNumber?.Trim(),
                        StringComparison.OrdinalIgnoreCase));

                var user = users.FirstOrDefault(u =>
                    u.Id == i.CreatedBy);

                // Match the active PartScan header for the invoice.
                var header = headers.FirstOrDefault(h =>
                    string.Equals(
                        h.Invoice_Number?.Trim(),
                        i.InvoiceNumber?.Trim(),
                        StringComparison.OrdinalIgnoreCase)
                    && h.Is_Active);

                var detail = details.FirstOrDefault(d =>
                    d.Header_Id == header?.Id &&
                    string.Equals(
                        d.Part_No?.Trim(),
                        i.PartNumber?.Trim(),
                        StringComparison.OrdinalIgnoreCase));

                var customer = customers.FirstOrDefault(c =>
                    c.CustomerId == i.CustomerId);

                // Gate Exit status:
                // Verified in GateExit means CLOSED in the report.
                string status =
                    gate != null &&
                    string.Equals(
                        gate.Exit_Status?.Trim(),
                        "Verified",
                        StringComparison.OrdinalIgnoreCase)
                        ? "CLOSED"
                        : (i.ApprovalStatus ?? "-");

                // Part scan is complete only after Confirm.
                bool isPartScanCompleted =
                    header != null &&
                    string.Equals(
                        header.Status,
                        "CONFIRMED",
                        StringComparison.OrdinalIgnoreCase);

                return new ReportRow
                {
                    despatch_ID = i.DespatchID ?? "-",
                    invoice_Number = i.InvoiceNumber ?? "-",
                    part_Number = i.PartNumber ?? "-",
                    invoice_Qty = i.Quantity,

                    is_Part_Scan_Completed =
                        isPartScanCompleted,

                    box_Qty = customer?.IsBox == true
                        ? (detail?.Box_Qty ?? 0).ToString()
                        : "-",

                    part_Qty = customer?.IsPart == true
                        ? (detail?.Part_Qty ?? 0).ToString()
                        : "-",

                    status = status,

                    time = i.CreatedOn.ToString(
                        "dd-MM-yyyy hh:mm tt"),

                    user_Name = user?.UserName ?? "-",

                    gate = user?.GateId ?? "-",

                    // Do NOT depend on DespatchID for GateExit matching.
                    // GateExit is already matched above using Invoice Number.
                    gate_Out_Status =
                        gate != null &&
                        string.Equals(
                            gate.Exit_Status?.Trim(),
                            "Verified",
                            StringComparison.OrdinalIgnoreCase)
                            ? "Verified"
                            : "Pending",

                    gate_Out_No = gate == null
                        ? "-"
                        : $"GE{gate.GateExit_ID:D7}",

                    created_Date = i.CreatedOn
                };
            }).ToList();

            // From date
            if (from.HasValue)
            {
                rows = rows
                    .Where(r =>
                        r.created_Date.Date >= from.Value.Date)
                    .ToList();
            }

            // To date
            if (to.HasValue)
            {
                rows = rows
                    .Where(r =>
                        r.created_Date.Date <= to.Value.Date)
                    .ToList();
            }

            // Dispatch ID filter
            if (!string.IsNullOrWhiteSpace(despatchId))
            {
                var dispatchSearch = despatchId.Trim();

                rows = rows
                    .Where(r =>
                        r.despatch_ID.Contains(
                            dispatchSearch,
                            StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            // Global report search
            if (!string.IsNullOrWhiteSpace(search))
            {
                var searchValue = search.Trim();

                rows = rows
                    .Where(r =>
                        r.invoice_Number.Contains(
                            searchValue,
                            StringComparison.OrdinalIgnoreCase)
                        ||
                        r.part_Number.Contains(
                            searchValue,
                            StringComparison.OrdinalIgnoreCase)
                        ||
                        r.despatch_ID.Contains(
                            searchValue,
                            StringComparison.OrdinalIgnoreCase)
                        ||
                        r.user_Name.Contains(
                            searchValue,
                            StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            return rows
                .OrderByDescending(r => r.created_Date)
                .ToList();
        }

        private sealed class ReportRow
        {
            public string despatch_ID { get; set; } = "-";
            public string invoice_Number { get; set; } = "-";
            public string part_Number { get; set; } = "-";

            public int invoice_Qty { get; set; }

            public bool is_Part_Scan_Completed { get; set; }

            public string box_Qty { get; set; } = "-";
            public string part_Qty { get; set; } = "-";

            public string status { get; set; } = "-";

            public string time { get; set; } = "-";

            public string user_Name { get; set; } = "-";

            public string gate { get; set; } = "-";

            public string gate_Out_Status { get; set; } = "Pending";

            public string gate_Out_No { get; set; } = "-";

            public DateTime created_Date { get; set; }
        }
    }
}
