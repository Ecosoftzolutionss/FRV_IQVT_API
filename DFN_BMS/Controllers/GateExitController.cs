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

        public GateExitController(
            AppDbContext context,
            IEmailService emailService)
        {
            _context = context;
            _emailService = emailService;
        }

        // ============================================================
        // GET GATE EXIT LIST
        // ============================================================
        [HttpGet]
        public async Task<IActionResult> GetGateExitList()
        {
            var list = await _context.GateExit
                .OrderByDescending(x => x.GateExit_ID)
                .ToListAsync();

            return Ok(list);
        }

        // ============================================================
        // GATE EXIT SCAN
        // ============================================================
        [HttpPost("scan")]
        public async Task<IActionResult> ScanGateExit(
            [FromBody] GateExitScanRequest req)
        {
            if (req == null)
            {
                return BadRequest(new
                {
                    message = "Invalid request."
                });
            }

            if (string.IsNullOrWhiteSpace(req.InvoiceNo))
            {
                return BadRequest(new
                {
                    message = "Invoice number is required."
                });
            }

            if (req.UserId <= 0)
            {
                return BadRequest(new
                {
                    message = "Valid logged-in user is required for Gate Exit."
                });
            }

            var invoiceNo = req.InvoiceNo.Trim();

            // ============================================================
            // 1. LOAD INVOICE
            // ============================================================
            // Do not filter Cancelled here because we need to show the
            // correct Cancelled validation below.
            var invoiceLines = await _context.Invoices
                .Where(x => x.InvoiceNumber == invoiceNo)
                .ToListAsync();

            if (!invoiceLines.Any())
            {
                return NotFound(new
                {
                    message = $"Invoice '{invoiceNo}' not found."
                });
            }

            var first = invoiceLines.First();

            // ============================================================
            // 2. CHECK CANCELLED
            // ============================================================
            if (invoiceLines.Any(x =>
                string.Equals(
                    x.DispatchStatus,
                    "Cancelled",
                    StringComparison.OrdinalIgnoreCase)))
            {
                return BadRequest(new
                {
                    message =
                        $"Invoice '{invoiceNo}' is cancelled. " +
                        "Gate Exit is not allowed."
                });
            }

            // ============================================================
            // 3. CHECK ALREADY GATE EXIT
            // ============================================================
            var existing = await _context.GateExit
                .FirstOrDefaultAsync(x =>
                    x.Invoice_Number == invoiceNo);

            if (existing != null)
            {
                return BadRequest(new
                {
                    message =
                        $"Invoice '{invoiceNo}' already exited on " +
                        $"{existing.Created_Date:dd-MM-yyyy HH:mm}."
                });
            }

            // ============================================================
            // 4. CHECK PART SCAN USER
            // ============================================================
            // IMPORTANT:
            // PartScanDetail does NOT contain Invoice_Number or Scanned_By.
            //
            // PartScanSerial contains:
            //   Invoice_Number
            //   Scanned_By
            //
            // Therefore Gate Exit user validation must be done using
            // PartScanSerial.
            // ============================================================
            var scannedByUsers = await _context.PartScanSerials
                .Where(x => x.Invoice_Number == invoiceNo)
                .Select(x => x.Scanned_By)
                .Distinct()
                .ToListAsync();

            // No serial scan found for this invoice.
            if (!scannedByUsers.Any())
            {
                return BadRequest(new
                {
                    message =
                        $"Invoice '{invoiceNo}' has not been scanned yet. " +
                        "Please complete Part Scan before Gate Exit."
                });
            }

            // ============================================================
            // 5. REQUIRE ONE SCANNING USER
            // ============================================================
            // The requirement is:
            //
            // Part Scan by User 1
            //       ↓
            // Gate Exit by User 1 = ALLOWED
            //
            // Part Scan by User 1
            //       ↓
            // Gate Exit by User 2 = BLOCKED + EMAIL
            //
            // If the same invoice has serials scanned by multiple users,
            // there is no single Part Scan user to authorize automatically.
            // Block Gate Exit and send an alert.
            // ============================================================
            if (scannedByUsers.Count != 1 ||
                scannedByUsers[0] != req.UserId)
            {
                // --------------------------------------------------------
                // Get Part Scan user details
                // --------------------------------------------------------
                var scannedUsers = await _context.UserMasters
                    .Where(x => scannedByUsers.Contains(x.Id))
                    .Select(x => new
                    {
                        UserId = x.Id,
                        UserName = x.UserName,
                        UserCode = x.UserCode
                    })
                    .ToListAsync();

                // --------------------------------------------------------
                // Get attempted Gate Exit user details
                // --------------------------------------------------------
                var gateExitUser = await _context.UserMasters
                    .Where(x => x.Id == req.UserId)
                    .Select(x => new
                    {
                        UserId = x.Id,
                        UserName = x.UserName,
                        UserCode = x.UserCode
                    })
                    .FirstOrDefaultAsync();

                var scannedUserNames = scannedUsers.Any()
                    ? string.Join(
                        ", ",
                        scannedUsers.Select(x =>
                            $"{x.UserName} ({x.UserCode})"))
                    : string.Join(", ", scannedByUsers);

                var scannedUserIds =
                    string.Join(", ", scannedByUsers);

                var attemptedUserName = gateExitUser != null
                    ? $"{gateExitUser.UserName} ({gateExitUser.UserCode})"
                    : $"User ID: {req.UserId}";

                // --------------------------------------------------------
                // Send unauthorized Gate Exit email.
                // Email failure must NOT allow Gate Exit.
                // --------------------------------------------------------
                await SendUnauthorizedGateExitEmailAsync(
                    invoiceNo,
                    scannedUserNames,
                    scannedUserIds,
                    attemptedUserName,
                    req.UserId);

                return BadRequest(new
                {
                    message =
                        $"Gate Exit not allowed. Invoice '{invoiceNo}' " +
                        "was scanned by another user. Only the same user " +
                        "who performed the Part Scan can perform Gate Exit."
                });
            }

            // ============================================================
            // 6. CHECK DISPATCH STATUS
            // ============================================================
            if (invoiceLines.Any(x =>
                !string.Equals(
                    x.DispatchStatus,
                    "Dispatched",
                    StringComparison.OrdinalIgnoreCase)))
            {
                await SendNotDispatchedEmailAsync(
                    invoiceNo,
                    first.DispatchStatus);

                return BadRequest(new
                {
                    message =
                        $"Invoice '{invoiceNo}' is not dispatched " +
                        $"(Status: {first.DispatchStatus})."
                });
            }

            // ============================================================
            // 7. CHECK DESPATCH ID
            // ============================================================
            if (invoiceLines.Any(x =>
                string.IsNullOrWhiteSpace(x.DespatchID)))
            {
                await SendMissingDespatchIdEmailAsync(invoiceNo);

                return BadRequest(new
                {
                    message =
                        $"Invoice '{invoiceNo}' has no Despatch ID."
                });
            }

            // ============================================================
            // 8. SAVE GATE EXIT
            // ============================================================
            var gateExit = new GateExit
            {
                Customer_ID = first.CustomerId,
                Invoice_Number = invoiceNo,
                DespatchID = first.DespatchID,

                Part_Number = string.Join(
                    ",",
                    invoiceLines
                        .Select(x => x.PartNumber)
                        .Distinct()),

                Quantity = invoiceLines.Sum(x => x.Quantity),
                Exit_Status = "Verified",

                // IMPORTANT:
                // Save the actual logged-in user who performed Gate Exit.
                Created_By = req.UserId,

                Created_Date = DateTime.Now
            };

            _context.GateExit.Add(gateExit);

            // Update invoice status only after every validation passes.
            foreach (var line in invoiceLines)
            {
                line.DispatchStatus = "Gate Exit";
            }

            await _context.SaveChangesAsync();

            // ============================================================
            // 9. GET CUSTOMER
            // ============================================================
            var customer = await _context.CustomerMasters
                .FirstOrDefaultAsync(x =>
                    x.CustomerId == first.CustomerId);

            // ============================================================
            // 10. SUCCESS RESPONSE
            // ============================================================
            return Ok(new
            {
                message =
                    $"Gate Exit recorded for Invoice {invoiceNo}",

                invoiceNo,

                despatchId = first.DespatchID,

                customerName =
                    customer?.CustomerName ?? "",

                totalQty =
                    gateExit.Quantity,

                exitTime =
                    gateExit.Created_Date
                        .ToString("dd-MM-yyyy HH:mm:ss")
            });
        }

        // ============================================================
        // UNAUTHORIZED GATE EXIT EMAIL
        // ============================================================
        private async Task SendUnauthorizedGateExitEmailAsync(
            string invoiceNo,
            string scannedUserNames,
            string scannedUserIds,
            string attemptedUserName,
            int attemptedUserId)
        {
            try
            {
                var subject =
                    $"Unauthorized Gate Exit Attempt - Invoice {invoiceNo}";

                var body = $@"
<!DOCTYPE html>
<html lang=""en"">
<head>
    <meta charset=""UTF-8"" />
    <meta name=""viewport""
          content=""width=device-width,initial-scale=1.0"" />
</head>

<body style=""
    margin:0;
    padding:32px;
    background:#f4f4f4;
    font-family:Arial,sans-serif;
"">

<div style=""
    max-width:600px;
    margin:0 auto;
    background:#ffffff;
    border-radius:12px;
    overflow:hidden;
    border:1px solid #e5e5e5;
"">

    <div style=""
        background:#A32D2D;
        padding:24px 32px;
        color:#ffffff;
    "">
        <div style=""
            font-size:12px;
            color:rgba(255,255,255,0.75);
            text-transform:uppercase;
            letter-spacing:0.05em;
        "">
            Gate Exit Security Alert
        </div>

        <h1 style=""
            margin:6px 0 0;
            font-size:20px;
            font-weight:600;
        "">
            Unauthorized Gate Exit Attempt
        </h1>
    </div>

    <div style=""padding:28px 32px;"">

        <p style=""
            margin:0 0 24px;
            font-size:14px;
            color:#555;
            line-height:1.6;
        "">
            A user attempted to perform Gate Exit using an invoice
            that was scanned by another user.
        </p>

        <table style=""
            width:100%;
            border-collapse:collapse;
            font-size:14px;
            margin-bottom:24px;
        "">

            <tr>
                <td style=""
                    padding:10px 0;
                    border-bottom:1px solid #eeeeee;
                    color:#777;
                "">
                    Invoice Number
                </td>

                <td style=""
                    padding:10px 0;
                    border-bottom:1px solid #eeeeee;
                    text-align:right;
                    font-weight:600;
                    font-family:monospace;
                "">
                    {invoiceNo}
                </td>
            </tr>

            <tr>
                <td style=""
                    padding:10px 0;
                    border-bottom:1px solid #eeeeee;
                    color:#777;
                "">
                    Part Scan User
                </td>

                <td style=""
                    padding:10px 0;
                    border-bottom:1px solid #eeeeee;
                    text-align:right;
                    font-weight:600;
                "">
                    {scannedUserNames}
                </td>
            </tr>

            <tr>
                <td style=""
                    padding:10px 0;
                    border-bottom:1px solid #eeeeee;
                    color:#777;
                "">
                    Part Scan User ID(s)
                </td>

                <td style=""
                    padding:10px 0;
                    border-bottom:1px solid #eeeeee;
                    text-align:right;
                    font-weight:600;
                "">
                    {scannedUserIds}
                </td>
            </tr>

            <tr>
                <td style=""
                    padding:10px 0;
                    border-bottom:1px solid #eeeeee;
                    color:#777;
                "">
                    Gate Exit Attempted By
                </td>

                <td style=""
                    padding:10px 0;
                    border-bottom:1px solid #eeeeee;
                    text-align:right;
                    font-weight:600;
                    color:#A32D2D;
                "">
                    {attemptedUserName}
                </td>
            </tr>

            <tr>
                <td style=""
                    padding:10px 0;
                    color:#777;
                "">
                    Attempted User ID
                </td>

                <td style=""
                    padding:10px 0;
                    text-align:right;
                    font-weight:600;
                "">
                    {attemptedUserId}
                </td>
            </tr>

        </table>

        <div style=""
            background:#FCEBEB;
            border-left:4px solid #A32D2D;
            border-radius:0 8px 8px 0;
            padding:14px 16px;
            margin-bottom:24px;
        "">

            <strong style=""color:#791F1F;"">
                Gate Exit Blocked
            </strong>

            <p style=""
                margin:6px 0 0;
                color:#791F1F;
                font-size:13px;
                line-height:1.5;
            "">
                Only the same user who performed the Part Scan
                is allowed to perform Gate Exit for this invoice.
            </p>

        </div>

        <div style=""
            border-top:1px solid #eeeeee;
            padding-top:18px;
            color:#999;
            font-size:12px;
        "">
            Attempt Time:
            {DateTime.Now:dd-MM-yyyy HH:mm:ss}
        </div>

    </div>

</div>

</body>
</html>";

                await _emailService.SendEmailAsync(
                    subject,
                    body);
            }

            catch
            {
                // Email failure must never allow Gate Exit.
                // The original validation remains blocked.
            }
        }

        // ============================================================
        // NOT DISPATCHED EMAIL
        // ============================================================
        private async Task SendNotDispatchedEmailAsync(
            string invoiceNo,
            string? dispatchStatus)
        {
            try
            {
                var subject =
                    $"Invoice '{invoiceNo}' Not Dispatched";

                var body = $@"
<!DOCTYPE html>
<html lang=""en"">
<head>
    <meta charset=""UTF-8""/>
    <meta name=""viewport""
          content=""width=device-width,initial-scale=1.0""/>
</head>

<body style=""
    margin:0;
    padding:32px;
    background:#f4f4f4;
    font-family:Arial,sans-serif;
"">

<div style=""
    max-width:560px;
    margin:0 auto;
    background:#fff;
    border-radius:12px;
    overflow:hidden;
    border:1px solid #e5e5e5;
"">

    <div style=""
        background:#854F0B;
        padding:24px 32px;
        color:#fff;
    "">
        <div style=""
            font-size:12px;
            color:rgba(255,255,255,0.7);
            text-transform:uppercase;
            letter-spacing:0.05em;
        "">
            Invoice Notification
        </div>

        <h1 style=""
            margin:6px 0 0;
            font-size:18px;
            font-weight:500;
        "">
            Invoice Not Dispatched
        </h1>
    </div>

    <div style=""padding:28px 32px;"">

        <p style=""
            margin:0 0 24px;
            font-size:14px;
            color:#666;
            line-height:1.6;
        "">
            This invoice could not be processed because it has not
            been dispatched yet.
        </p>

        <div style=""
            background:#f9f9f9;
            border-radius:8px;
            padding:16px 20px;
            margin-bottom:24px;
        "">

            <table style=""
                width:100%;
                border-collapse:collapse;
                font-size:13px;
            "">

                <tr style=""border-bottom:1px solid #e5e5e5;"">
                    <td style=""padding:10px 0;color:#888;"">
                        Invoice number
                    </td>

                    <td style=""
                        padding:10px 0;
                        font-weight:500;
                        text-align:right;
                        font-family:monospace;
                    "">
                        {invoiceNo}
                    </td>
                </tr>

                <tr>
                    <td style=""padding:10px 0;color:#888;"">
                        Current status
                    </td>

                    <td style=""padding:10px 0;text-align:right;"">
                        <span style=""
                            font-size:12px;
                            background:#FAEEDA;
                            color:#633806;
                            padding:3px 10px;
                            border-radius:99px;
                            font-weight:500;
                        "">
                            {dispatchStatus}
                        </span>
                    </td>
                </tr>

            </table>
        </div>

        <div style=""
            background:#FAEEDA;
            border-left:3px solid #854F0B;
            border-radius:0 8px 8px 0;
            padding:12px 16px;
            margin-bottom:28px;
        "">
            <p style=""
                margin:0;
                font-size:13px;
                color:#412402;
            "">
                Invoice must have a
                <strong>Dispatched</strong>
                status before it can be processed.
            </p>
        </div>

        <div style=""
            border-top:1px solid #eee;
            padding-top:20px;
            color:#aaa;
            font-size:12px;
        "">
            This is an automated message — please do not reply.
        </div>

    </div>
</div>

</body>
</html>";

                await _emailService.SendEmailAsync(
                    subject,
                    body);
            }
            catch
            {
                // Email failure must not change the validation response.
            }
        }

        // ============================================================
        // MISSING DESPATCH ID EMAIL
        // ============================================================
        private async Task SendMissingDespatchIdEmailAsync(
            string invoiceNo)
        {
            try
            {
                var subject =
                    $"Invoice '{invoiceNo}' Has No Despatch ID";

                var body = $@"
<!DOCTYPE html>
<html lang=""en"">
<head>
    <meta charset=""UTF-8""/>
    <meta name=""viewport""
          content=""width=device-width,initial-scale=1.0""/>
</head>

<body style=""
    margin:0;
    padding:32px;
    background:#f4f4f4;
    font-family:Arial,sans-serif;
"">

<div style=""
    max-width:560px;
    margin:0 auto;
    background:#fff;
    border-radius:12px;
    overflow:hidden;
    border:1px solid #e5e5e5;
"">

    <div style=""
        background:#A32D2D;
        padding:24px 32px;
        color:#fff;
    "">
        <div style=""
            font-size:12px;
            color:rgba(255,255,255,0.7);
            text-transform:uppercase;
            letter-spacing:0.05em;
        "">
            Invoice Notification
        </div>

        <h1 style=""
            margin:6px 0 0;
            font-size:18px;
            font-weight:500;
        "">
            Missing Despatch ID
        </h1>
    </div>

    <div style=""padding:28px 32px;"">

        <p style=""
            margin:0 0 24px;
            font-size:14px;
            color:#666;
            line-height:1.6;
        "">
            This invoice could not be processed because it has no
            despatch ID assigned.
        </p>

        <div style=""
            background:#f9f9f9;
            border-radius:8px;
            padding:16px 20px;
            margin-bottom:24px;
        "">

            <table style=""
                width:100%;
                border-collapse:collapse;
                font-size:13px;
            "">

                <tr>
                    <td style=""padding:10px 0;color:#888;"">
                        Invoice number
                    </td>

                    <td style=""
                        padding:10px 0;
                        font-weight:500;
                        text-align:right;
                        font-family:monospace;
                    "">
                        {invoiceNo}
                    </td>
                </tr>

            </table>
        </div>

        <div style=""
            background:#FCEBEB;
            border-left:3px solid #A32D2D;
            border-radius:0 8px 8px 0;
            padding:12px 16px;
            margin-bottom:28px;
        "">
            <p style=""
                margin:0;
                font-size:13px;
                color:#791F1F;
            "">
                A valid despatch ID is required.
                Please assign one before retrying.
            </p>
        </div>

        <div style=""
            border-top:1px solid #eee;
            padding-top:20px;
            color:#aaa;
            font-size:12px;
        "">
            This is an automated message — please do not reply.
        </div>

    </div>
</div>

</body>
</html>";

                await _emailService.SendEmailAsync(
                    subject,
                    body);
            }
            catch
            {
                // Email failure must not change the validation response.
            }
        }
    }

    public class GateExitScanRequest
    {
        public string InvoiceNo { get; set; } = string.Empty;

        public int UserId { get; set; }
    }
}
