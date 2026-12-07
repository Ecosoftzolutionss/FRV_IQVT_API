using DFN_BMS.DB;
using DFN_BMS.DTO;
using DFN_BMS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DFN_BMS.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class InvoicesController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IEmailService _emailService;
        private readonly ILogger<InvoicesController> _logger;

        public InvoicesController(AppDbContext context, IEmailService emailService, ILogger<InvoicesController> logger)
        {
            _context = context;
            _emailService = emailService;
            _logger = logger;
        }

        //public InvoicesController(AppDbContext context, IEmailService emailService)
        //{
        //    _context = context;
        //    _emailService = emailService;
        //}

        [HttpGet("checkinvoice")]
        public async Task<IActionResult> CheckInvoice(string invoiceNo, int userId)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(invoiceNo))
                {
                    return BadRequest(new
                    {
                        Exists = true,
                        Message = "Invoice number is required"
                    });
                }

                invoiceNo = invoiceNo.Trim();

                var openInvoice = await _context.Invoices
                    .Where(x =>
                        x.CreatedBy == userId &&
                        x.IsActive &&
                        x.DispatchStatus == "Pending")
                    .Select(x => x.InvoiceNumber)
                    .FirstOrDefaultAsync();

                if (!string.IsNullOrEmpty(openInvoice) && openInvoice != invoiceNo)
                {
                    return Ok(new
                    {
                        Exists = true,
                        InvoiceNo = openInvoice,
                        Message = $"You already have an open invoice ({openInvoice}). Please complete it before scanning a new invoice."
                    });
                }

                var sameInvoice = await _context.Invoices
                    .AnyAsync(x =>
                        x.InvoiceNumber == invoiceNo &&
                        x.IsActive &&
                        x.DispatchStatus != "Cancelled");

                if (sameInvoice)
                {
                    return Ok(new
                    {
                        Exists = true,
                        InvoiceNo = invoiceNo,
                        Message = $"Invoice {invoiceNo} already scanned."
                    });
                }

                return Ok(new
                {
                    Exists = false
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new
                {
                    Exists = false,
                    Message = ex.InnerException?.Message ?? ex.Message
                });
            }
            
        }

        [HttpGet]
        public async Task<IActionResult> GetInvoices()
        {
            var data = await _context.Invoices
                .Where(x => x.IsActive)
                .OrderByDescending(x => x.Id)
                .ToListAsync();

            return Ok(data);
        }
        

        [HttpPost("bulk")]
        public async Task<IActionResult> SaveBulk([FromBody] InvoiceBulkDto model)
        {
            try
            {
                if (model == null || model.Invoices == null || !model.Invoices.Any())
                {
                    return BadRequest(new { Message = "No invoice data found" });
                }

                _logger.LogInformation("SaveBulk called. CustomerId={CustomerId}, CreatedBy={CreatedBy}, InvoiceCount={Count}",
                    model.CustomerId, model.CreatedBy, model.Invoices.Count);

                foreach (var inv in model.Invoices)
                {
                    _logger.LogInformation("Invoice row: InvoiceNo={InvoiceNo}, PartNo={PartNo}, Qty={Qty}",
                        inv.InvoiceNo, inv.PartNo, inv.Qty);
                }

                var invoiceNos = model.Invoices.Select(x => x.InvoiceNo).Distinct().ToList();

                var alreadyExists = await _context.Invoices
                    .Where(x => invoiceNos.Contains(x.InvoiceNumber) && x.IsActive && x.DispatchStatus != "Cancelled")
                    .Select(x => x.InvoiceNumber)
                    .FirstOrDefaultAsync();

                if (!string.IsNullOrEmpty(alreadyExists))
                {
                    return BadRequest(new { Message = $"Invoice {alreadyExists} already scanned." });
                }

                int nextNumber;
                var connection = _context.Database.GetDbConnection();

                if (connection.State != System.Data.ConnectionState.Open)
                    await connection.OpenAsync();

                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT NEXT VALUE FOR dbo.DespatchSequence";
                    var result = await command.ExecuteScalarAsync();
                    _logger.LogInformation("DespatchSequence returned: {Result}", result);
                    nextNumber = Convert.ToInt32(result);
                }

                string dispatchId = $"FRV{nextNumber:D6}";
                _logger.LogInformation("Generated DispatchId: {DispatchId}", dispatchId);

                var invoices = model.Invoices.Select(x => new Invoice
                {
                    CustomerId = model.CustomerId,
                    InvoiceNumber = x.InvoiceNo,
                    PartNumber = x.PartNo,
                    Quantity = x.Qty,
                    DespatchID = dispatchId,
                    CreatedBy = model.CreatedBy,
                    CreatedOn = DateTime.Now,
                    IsActive = true,
                    Status = "ACTIVATE",
                    ApprovalStatus = "ACTIVATE",
                    DispatchStatus = "Pending"
                }).ToList();

                _context.Invoices.AddRange(invoices);

                await _context.SaveChangesAsync();

                _logger.LogInformation("SaveBulk succeeded. DispatchId={DispatchId}", dispatchId);

                return Ok(new { Message = "Saved Successfully", DespatchID = dispatchId });
            }
            catch (Exception ex)
            {
                // Log FULL exception including stack trace and inner exception chain
                _logger.LogError(ex, "SaveBulk failed. Model={@Model}", model);

                // TEMPORARY: return full detail to client while debugging.
                // Remove/replace with a generic message once fixed.
                return BadRequest(new
                {
                    Message = ex.Message,
                    InnerMessage = ex.InnerException?.Message,
                    StackTrace = ex.StackTrace,
                    InnerStackTrace = ex.InnerException?.StackTrace
                });
            }
        }
        //[HttpPost("bulk")]
        //public async Task<IActionResult> SaveBulk([FromBody] InvoiceBulkDto model)
        //{
        //    try
        //    {
        //        if (model == null || model.Invoices == null || !model.Invoices.Any())
        //        {
        //            return BadRequest(new
        //            {
        //                Message = "No invoice data found"
        //            });
        //        }

        //        var invoiceNos = model.Invoices
        //            .Select(x => x.InvoiceNo)
        //            .Distinct()
        //            .ToList();

        //        var alreadyExists = await _context.Invoices
        //            .Where(x =>
        //                invoiceNos.Contains(x.InvoiceNumber) &&
        //                x.IsActive &&
        //                x.DispatchStatus != "Cancelled")
        //            .Select(x => x.InvoiceNumber)
        //            .FirstOrDefaultAsync();

        //        if (!string.IsNullOrEmpty(alreadyExists))
        //        {
        //            return BadRequest(new
        //            {
        //                Message = $"Invoice {alreadyExists} already scanned."
        //            });
        //        }

        //        // Generate unique Despatch ID using SQL Sequence
        //        int nextNumber;

        //        var connection = _context.Database.GetDbConnection();

        //        if (connection.State != System.Data.ConnectionState.Open)
        //            await connection.OpenAsync();

        //        using (var command = connection.CreateCommand())
        //        {
        //            command.CommandText = "SELECT NEXT VALUE FOR dbo.DespatchSequence";
        //            nextNumber = Convert.ToInt32(await command.ExecuteScalarAsync());
        //        }

        //        string dispatchId = $"FRV{nextNumber:D6}";

        //        var invoices = model.Invoices.Select(x => new Invoice
        //        {
        //            CustomerId = model.CustomerId,
        //            InvoiceNumber = x.InvoiceNo,
        //            PartNumber = x.PartNo,
        //            Quantity = x.Qty,
        //            DespatchID = dispatchId,
        //            CreatedBy = model.CreatedBy,
        //            CreatedOn = DateTime.Now,
        //            IsActive = true,
        //            Status = "ACTIVATE",
        //            ApprovalStatus = "ACTIVATE",
        //            DispatchStatus = "Pending"
        //        }).ToList();

        //        _context.Invoices.AddRange(invoices);

        //        await _context.SaveChangesAsync();

        //        return Ok(new
        //        {
        //            Message = "Saved Successfully",
        //            DespatchID = dispatchId
        //        });
        //    }
        //    catch (Exception ex)
        //    {
        //        return BadRequest(new
        //        {
        //            Message = ex.InnerException?.Message ?? ex.Message
        //        });
        //    }
        //}
        [HttpGet("invoice/{invoiceNo}")]
        public async Task<IActionResult> GetInvoice(string invoiceNo)
        {
            if (string.IsNullOrWhiteSpace(invoiceNo))
            {
                return BadRequest(new
                {
                    Message = "Invoice number is required"
                });
            }

            invoiceNo = invoiceNo.Trim();

            var invoices = await _context.Invoices
                .Where(x =>
                    x.InvoiceNumber == invoiceNo &&
                    x.IsActive)
                .Select(x => new
                {
                    invoice_Number = x.InvoiceNumber,
                    part_Number = x.PartNumber,
                    quantity = x.Quantity,
                    despatchID = x.DespatchID,
                    dispatchStatus = x.DispatchStatus,
                    createdBy = x.CreatedBy,
                    createdOn = x.CreatedOn
                })
                .ToListAsync();

            if (!invoices.Any())
            {
                return NotFound(new
                {
                    Message = "Invoice Not Found"
                });
            }

            bool alreadyGateOut = await _context.GateExit
                .AnyAsync(x => x.Invoice_Number == invoiceNo);

            if (alreadyGateOut ||
                invoices.Any(x =>
                    x.dispatchStatus == "Gate Exit" ||
                    x.dispatchStatus == "GateExit"))
            {
                return BadRequest(new
                {
                    Message = "Invoice already Gate Out. Cancellation not allowed."
                });
            }

            return Ok(new
            {
                despatchID = invoices.First().despatchID,
                invoices = invoices
            });
        }

        [HttpPut("cancel-dispatch/{dispatchId}")]
        public async Task<IActionResult> CancelDispatch(
            string dispatchId,
            [FromBody] CancelDispatchDto model)
        {
            if (string.IsNullOrWhiteSpace(dispatchId))
            {
                return BadRequest(new
                {
                    Message = "Dispatch ID is required"
                });
            }

            var invoices = await _context.Invoices
                .Where(x =>
                    x.DespatchID == dispatchId &&
                    x.IsActive)
                .ToListAsync();

            if (!invoices.Any())
            {
                return NotFound(new
                {
                    Message = "Dispatch Not Found"
                });
            }

            var scanUserId = invoices.First().CreatedBy;

            if (scanUserId != model.UserId)
            {
                return BadRequest(new
                {
                    Message = "Only scanned user can cancel invoice"
                });
            }

            // CHECK GATE EXIT
            var invoiceNumbers = invoices
                .Select(x => x.InvoiceNumber)
                .Distinct()
                .ToList();

            bool alreadyGateOut = await _context.GateExit
                .AnyAsync(x => invoiceNumbers.Contains(x.Invoice_Number));

            if (alreadyGateOut ||
                invoices.Any(x => x.DispatchStatus == "Gate Exit"))
            {
                return BadRequest(new
                {
                    Message = "Invoice already Gate Out. Cancellation not allowed."
                });
            }

            foreach (var invoice in invoices)
            {
                invoice.Status = "DEACTIVATE";
                invoice.ApprovalStatus = "DEACTIVATE";
                invoice.DispatchStatus = "Cancelled";
                invoice.IsActive = false;
                invoice.ModifiedOn = DateTime.Now;
            }

            await _context.SaveChangesAsync();

            await _emailService.SendEmailAsync(
                "Invoice Cancelled",
                $@"
<!DOCTYPE html>
<html lang=""en"">
<head>
  <meta charset=""UTF-8"" />
  <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"" />
  <title>Invoice Cancelled</title>
</head>
<body style=""margin:0;padding:32px;background:#f4f4f4;font-family:sans-serif;"">
  <div style=""max-width:560px;margin:0 auto;background:#fff;border-radius:12px;overflow:hidden;border:1px solid #e5e5e5;"">
    <div style=""background:#A32D2D;padding:24px 32px;display:flex;align-items:center;gap:12px;"">
      <div style=""width:40px;height:40px;border-radius:50%;background:rgba(255,255,255,0.15);display:flex;align-items:center;justify-content:center;font-size:20px;color:#fff;"">✕</div>
      <div>
        <p style=""margin:0;font-size:12px;color:rgba(255,255,255,0.7);letter-spacing:0.05em;text-transform:uppercase;"">Invoice Notification</p>
        <h1 style=""margin:0;font-size:18px;font-weight:500;color:#fff;"">Invoice Cancelled</h1>
      </div>
    </div>

    <div style=""padding:28px 32px;"">
      <p style=""margin:0 0 24px;font-size:14px;color:#666;line-height:1.6;"">
        The following dispatch has been cancelled. You can scan the same invoice again if needed.
      </p>

      <div style=""background:#f9f9f9;border-radius:8px;padding:16px 20px;margin-bottom:24px;"">
        <table style=""width:100%;border-collapse:collapse;font-size:13px;"">
          <tr style=""border-bottom:1px solid #e5e5e5;"">
            <td style=""padding:10px 0;color:#888;"">Dispatch ID</td>
            <td style=""padding:10px 0;font-weight:500;text-align:right;font-family:monospace;"">{dispatchId}</td>
          </tr>
          <tr style=""border-bottom:1px solid #e5e5e5;"">
            <td style=""padding:10px 0;color:#888;"">Invoice number</td>
            <td style=""padding:10px 0;font-weight:500;text-align:right;font-family:monospace;"">{invoices.First().InvoiceNumber}</td>
          </tr>
          <tr>
            <td style=""padding:10px 0;color:#888;"">Cancelled on</td>
            <td style=""padding:10px 0;font-weight:500;text-align:right;"">{DateTime.Now:dd MMM yyyy, HH:mm}</td>
          </tr>
        </table>
      </div>

      <div style=""background:#FCEBEB;border-left:3px solid #A32D2D;border-radius:0 8px 8px 0;padding:12px 16px;margin-bottom:28px;"">
        <p style=""margin:0;font-size:13px;color:#791F1F;"">
          ⚠ This dispatch has been cancelled and marked inactive.
        </p>
      </div>

      <div style=""border-top:1px solid #eee;padding-top:20px;display:flex;justify-content:space-between;align-items:center;"">
        <span style=""font-size:12px;color:#aaa;"">This is an automated message — please do not reply.</span>
        <span style=""font-size:12px;background:#FCEBEB;color:#A32D2D;padding:3px 10px;border-radius:99px;font-weight:500;"">Cancelled</span>
      </div>
    </div>
  </div>
</body>
</html>"
            );
            return Ok(new
            {
                Message = $"Dispatch {dispatchId} Cancelled Successfully"
            });
        }
    }
}