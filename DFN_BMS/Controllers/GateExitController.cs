using DFN_BMS.DB;
using DFN_BMS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DFN_BMS.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class GateExitController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IEmailService _emailService;

        public GateExitController(AppDbContext context, IEmailService emailService)
        {
            _context = context;
            _emailService = emailService;
        }

        [HttpGet]
        public async Task<IActionResult> GetGateExitList()
        {
            var list = await _context.GateExit
                .OrderByDescending(x => x.GateExit_ID)
                .ToListAsync();
            return Ok(list);
        }

        [HttpPost("scan")]
        public async Task<IActionResult> ScanGateExit([FromBody] GateExitScanRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.InvoiceNo))
                return BadRequest("Invoice number is required");

            var invoiceNo = req.InvoiceNo.Trim();

            // 1. Load invoice lines
            var invoiceLines = await _context.Invoices
     .Where(x => x.InvoiceNumber == invoiceNo
              && x.DispatchStatus != "Cancelled")
     .ToListAsync();

            if (!invoiceLines.Any())
                return NotFound($"Invoice '{invoiceNo}' not found");

            var first = invoiceLines.First();

            // 2. Already exited?
            var existing = await _context.GateExit
                .FirstOrDefaultAsync(x => x.Invoice_Number == invoiceNo);

            if (existing != null)
            {
                return BadRequest(
                    $"Invoice '{invoiceNo}' already exited on " +
                    $"{existing.Created_Date:dd-MM-yyyy HH:mm}");
            }
            if (invoiceLines.Any(x => x.DispatchStatus == "Cancelled"))
            {
                return BadRequest(new
                {
                    message = $"Invoice '{invoiceNo}' is cancelled. Please scan invoice again before Gate Exit."
                });
            }
            // 3. Check dispatched
            if (invoiceLines.Any(x => x.DispatchStatus != "Dispatched"))
            {
                await _emailService.SendEmailAsync(
                    $"Invoice '{invoiceNo}' Not Dispatched",
                    $@"<!DOCTYPE html>
<html lang=""en"">
<head><meta charset=""UTF-8""/><meta name=""viewport"" content=""width=device-width,initial-scale=1.0""/></head>
<body style=""margin:0;padding:32px;background:#f4f4f4;font-family:sans-serif;"">
  <div style=""max-width:560px;margin:0 auto;background:#fff;border-radius:12px;overflow:hidden;border:1px solid #e5e5e5;"">

    <div style=""background:#854F0B;padding:24px 32px;display:flex;align-items:center;gap:12px;"">
      <div style=""width:40px;height:40px;border-radius:50%;background:rgba(255,255,255,0.15);display:flex;align-items:center;justify-content:center;font-size:20px;color:#fff;"">⚠</div>
      <div>
        <p style=""margin:0;font-size:12px;color:rgba(255,255,255,0.7);text-transform:uppercase;letter-spacing:0.05em;"">Invoice Notification</p>
        <h1 style=""margin:0;font-size:18px;font-weight:500;color:#fff;"">Invoice Not Dispatched</h1>
      </div>
    </div>

    <div style=""padding:28px 32px;"">
      <p style=""margin:0 0 24px;font-size:14px;color:#666;line-height:1.6;"">
        This invoice could not be processed because it has not been dispatched yet.
      </p>

      <div style=""background:#f9f9f9;border-radius:8px;padding:16px 20px;margin-bottom:24px;"">
        <table style=""width:100%;border-collapse:collapse;font-size:13px;"">
          <tr style=""border-bottom:1px solid #e5e5e5;"">
            <td style=""padding:10px 0;color:#888;"">Invoice number</td>
            <td style=""padding:10px 0;font-weight:500;text-align:right;font-family:monospace;"">{invoiceNo}</td>
          </tr>
          <tr>
            <td style=""padding:10px 0;color:#888;"">Current status</td>
            <td style=""padding:10px 0;text-align:right;"">
              <span style=""font-size:12px;background:#FAEEDA;color:#633806;padding:3px 10px;border-radius:99px;font-weight:500;"">{first.DispatchStatus}</span>
            </td>
          </tr>
        </table>
      </div>

      <div style=""background:#FAEEDA;border-left:3px solid #854F0B;border-radius:0 8px 8px 0;padding:12px 16px;margin-bottom:28px;"">
        <p style=""margin:0;font-size:13px;color:#412402;"">
          ⚠ Invoice must have a <strong>Dispatched</strong> status before it can be processed.
        </p>
      </div>

      <div style=""border-top:1px solid #eee;padding-top:20px;display:flex;justify-content:space-between;align-items:center;"">
        <span style=""font-size:12px;color:#aaa;"">This is an automated message — please do not reply.</span>
        <span style=""font-size:12px;background:#FAEEDA;color:#854F0B;padding:3px 10px;border-radius:99px;font-weight:500;"">Not Dispatched</span>
      </div>
    </div>
  </div>
</body>
</html>");

                return BadRequest($"Invoice '{invoiceNo}' is not dispatched (Status: {first.DispatchStatus})");
            }

            // 4. Check DespatchID
            if (invoiceLines.Any(x => string.IsNullOrWhiteSpace(x.DespatchID)))
            {
                await _emailService.SendEmailAsync(
                    $"Invoice '{invoiceNo}' Has No Despatch ID",
                    $@"<!DOCTYPE html>
<html lang=""en"">
<head><meta charset=""UTF-8""/><meta name=""viewport"" content=""width=device-width,initial-scale=1.0""/></head>
<body style=""margin:0;padding:32px;background:#f4f4f4;font-family:sans-serif;"">
  <div style=""max-width:560px;margin:0 auto;background:#fff;border-radius:12px;overflow:hidden;border:1px solid #e5e5e5;"">

    <div style=""background:#A32D2D;padding:24px 32px;display:flex;align-items:center;gap:12px;"">
      <div style=""width:40px;height:40px;border-radius:50%;background:rgba(255,255,255,0.15);display:flex;align-items:center;justify-content:center;font-size:20px;color:#fff;"">✕</div>
      <div>
        <p style=""margin:0;font-size:12px;color:rgba(255,255,255,0.7);text-transform:uppercase;letter-spacing:0.05em;"">Invoice Notification</p>
        <h1 style=""margin:0;font-size:18px;font-weight:500;color:#fff;"">Missing Despatch ID</h1>
      </div>
    </div>

    <div style=""padding:28px 32px;"">
      <p style=""margin:0 0 24px;font-size:14px;color:#666;line-height:1.6;"">
        This invoice could not be processed because it has no despatch ID assigned.
      </p>

      <div style=""background:#f9f9f9;border-radius:8px;padding:16px 20px;margin-bottom:24px;"">
        <table style=""width:100%;border-collapse:collapse;font-size:13px;"">
          <tr>
            <td style=""padding:10px 0;color:#888;"">Invoice number</td>
            <td style=""padding:10px 0;font-weight:500;text-align:right;font-family:monospace;"">{invoiceNo}</td>
          </tr>
        </table>
      </div>

      <div style=""background:#FCEBEB;border-left:3px solid #A32D2D;border-radius:0 8px 8px 0;padding:12px 16px;margin-bottom:28px;"">
        <p style=""margin:0;font-size:13px;color:#791F1F;"">
          ✕ A valid despatch ID is required. Please assign one before retrying.
        </p>
      </div>

      <div style=""border-top:1px solid #eee;padding-top:20px;display:flex;justify-content:space-between;align-items:center;"">
        <span style=""font-size:12px;color:#aaa;"">This is an automated message — please do not reply.</span>
        <span style=""font-size:12px;background:#FCEBEB;color:#A32D2D;padding:3px 10px;border-radius:99px;font-weight:500;"">Missing ID</span>
      </div>
    </div>
  </div>
</body>
</html>");

                return BadRequest($"Invoice '{invoiceNo}' has no Despatch ID");
            }

            // 5. Save Gate Exit
            var gateExit = new GateExit
            {
                Customer_ID = first.CustomerId,
                Invoice_Number = invoiceNo,
                DespatchID = first.DespatchID,
                Part_Number = string.Join(",",
                invoiceLines.Select(x => x.PartNumber).Distinct()),
                Quantity = invoiceLines.Sum(x => x.Quantity),
                Exit_Status = "Verified",
                Created_By = req.UserId,
                Created_Date = DateTime.Now
            };

            _context.GateExit.Add(gateExit);

            foreach (var line in invoiceLines)
            {
                line.DispatchStatus = "Gate Exit";
            }

            await _context.SaveChangesAsync();

            var customer = await _context.CustomerMasters
                .FirstOrDefaultAsync(x => x.CustomerId == first.CustomerId);

            return Ok(new
            {
                message = $"Gate Exit recorded for Invoice {invoiceNo}",
                invoiceNo,
                despatchId = first.DespatchID,
                customerName = customer?.CustomerName ?? "",
                totalQty = gateExit.Quantity,
                exitTime = gateExit.Created_Date.ToString("dd-MM-yyyy HH:mm:ss")
            });
        }
    }

    public class GateExitScanRequest
    {
        public string InvoiceNo { get; set; } = string.Empty;
        public int UserId { get; set; }
    }
}
