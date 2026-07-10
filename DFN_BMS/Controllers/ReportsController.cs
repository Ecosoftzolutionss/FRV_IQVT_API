using DFN_BMS.DB;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Reflection.PortableExecutable;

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

        // ── GET /api/reports ──────────────────────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> GetReports(
       string? fromDate,
       string? toDate,
       string? despatchId,
       string? search,
       int page = 1,
       int pageSize = 10)
        {
            DateTime? from = string.IsNullOrEmpty(fromDate)
                ? null
                : DateTime.TryParse(fromDate, out var f) ? f : null;

            DateTime? to = string.IsNullOrEmpty(toDate)
                ? null
                : DateTime.TryParse(toDate, out var t) ? t.AddDays(1).AddTicks(-1) : null;

            var invoices = await _context.Invoices
                .OrderByDescending(x => x.CreatedOn)
                .ToListAsync();

            var gateExits = await _context.GateExit.ToListAsync();

            var users = await _context.UserMasters.ToListAsync();

         

            var headers = await _context.PartScanHeader.ToListAsync();
            var details = await _context.PartScanDetails.ToListAsync();
            var customers = await _context.CustomerMasters.ToListAsync();

            var rows = invoices.Select(i =>
            {
                var gate = gateExits.FirstOrDefault(g =>
                    g.Invoice_Number == i.InvoiceNumber &&
                    g.DespatchID == i.DespatchID);

                var user = users.FirstOrDefault(u => u.Id == i.CreatedBy);

                var header = headers.FirstOrDefault(h =>
                    h.Invoice_Number == i.InvoiceNumber);

                var detail = details.FirstOrDefault(d =>
                    d.Header_Id == header?.Id &&
                    d.Part_No == i.PartNumber);

                var customer = customers.FirstOrDefault(c =>
                    c.CustomerId == i.CustomerId);

                string status = gate != null && gate.Exit_Status == "Verified"
                    ? "CLOSED"
                    : i.ApprovalStatus;

                return new
                {
                    despatch_ID = i.DespatchID ?? "-",
                    invoice_Number = i.InvoiceNumber,
                    part_Number = i.PartNumber,
                    invoice_Qty = i.Quantity,

                box_Qty = customer?.IsBox == true
    ? (detail?.Box_Qty ?? 0).ToString()
    : "-",

part_Qty = customer?.IsPart == true
    ? (detail?.Part_Qty ?? 0).ToString()
    : "-",
                    status,
                    time = i.CreatedOn.ToString("dd-MM-yyyy hh:mm tt"),
                    user_Name = user?.UserName ?? "-",
                    gate = user?.GateId ?? "-",
                    gate_Out_Status = gate?.Exit_Status ?? "Pending",
                    gate_Out_No = gate == null
                        ? "-"
                        : $"GE{gate.GateExit_ID:D7}",
                    created_Date = i.CreatedOn
                };
            }).ToList();

            if (from.HasValue)
                rows = rows.Where(r => r.created_Date.Date >= from.Value.Date).ToList();

            if (to.HasValue)
                rows = rows.Where(r => r.created_Date.Date <= to.Value.Date).ToList();

            if (!string.IsNullOrWhiteSpace(despatchId))
            {
                rows = rows.Where(r =>
                    r.despatch_ID.Contains(despatchId, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                rows = rows.Where(r =>
                    r.invoice_Number.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    r.part_Number.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    r.despatch_ID.Contains(search, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            var query = rows
                .OrderByDescending(r => r.created_Date)
                .ToList();

            var totalRecords = query.Count;

            var pagedData = query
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

        // ── GET /api/reports/export ───────────────────────────────────────────
        [HttpGet("export")]
        public async Task<IActionResult> Export(
            string? fromDate,
            string? toDate,
            string? despatchId,
            string? search)
        {
            // Re-use same logic — get the data
            var dataResult = await GetReports(fromDate, toDate, despatchId, search);
            var okResult = dataResult as OkObjectResult;
            var data = okResult?.Value as IEnumerable<dynamic>;

            if (data == null) return BadRequest("No data");

            // Build CSV
            var csv = new System.Text.StringBuilder();
            csv.AppendLine(
                "SL.NO,DESPATCH ID,INVOICE NO,PART NO,INVOICE QTY," +
                "BOX QTY,PART QTY,STATUS,TIME,USER NAME,GATE,GATE OUT STATUS,GATE OUT NO");

            int i = 1;
            foreach (dynamic row in data)
            {
                csv.AppendLine(
                    $"{i++},{row.despatch_ID},{row.invoice_Number},{row.part_Number}," +
                    $"{row.invoice_Qty},{row.box_Qty},{row.part_Qty},{row.status}," +
                    $"{row.time},{row.user_Name},{row.gate},{row.gate_Out_Status},{row.gate_Out_No}");
            }

            var bytes = System.Text.Encoding.UTF8.GetBytes(csv.ToString());
            return File(bytes, "text/csv",
                $"Report_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
        }
    }
}
