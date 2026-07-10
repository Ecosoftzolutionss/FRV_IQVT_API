using DFN_BMS.DB;
using DFN_BMS.DTO;
using DFN_BMS.Helpers;
using DFN_BMS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace DFN_BMS.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PartScanController : ControllerBase
    {
        private readonly AppDbContext _context;

        public PartScanController(AppDbContext context)
        {
            _context = context;
        }

        // ── GET /api/partscan/pending/{userId} ────────────────────────────────
        [HttpGet("pending/{userId}")]
        public async Task<IActionResult> GetPendingParts(int userId)
        {
            var invoice = await _context.Invoices
                .Where(x => x.CreatedBy == userId && x.DispatchStatus == "Pending")
                .OrderByDescending(x => x.Id)
                .FirstOrDefaultAsync();

            if (invoice == null)
                return NotFound("No Pending Invoice");

            var customer = await _context.CustomerMasters
                .FirstOrDefaultAsync(x => x.CustomerId == invoice.CustomerId);

            bool isBoxTag = customer?.IsBox == true;
            bool isPart = customer?.IsPart == true;

            var invoiceLines = await _context.Invoices
                .Where(x =>
                    x.InvoiceNumber == invoice.InvoiceNumber &&
                    x.DispatchStatus == "Pending")
                .GroupBy(x => x.PartNumber)
                .Select(g => new { PartNo = g.Key, InvoiceQty = g.Sum(x => x.Quantity) })
                .ToListAsync();

            var header = await _context.PartScanHeader
                .FirstOrDefaultAsync(x =>
                    x.Invoice_Number == invoice.InvoiceNumber && x.Is_Active);

            List<PartScanDetail> existingDetails = new();
            if (header != null)
            {
                existingDetails = await _context.PartScanDetails
                    .Where(x => x.Header_Id == header.Id && x.Is_Active)
                    .ToListAsync();
            }

            var parts = invoiceLines.Select(line =>
            {
                var detail = existingDetails.FirstOrDefault(d => d.Part_No == line.PartNo);
                return new PartScanDto
                {
                    PartNo = line.PartNo,
                    InvoiceQty = line.InvoiceQty,
                    LabelCount = detail?.Label_Qty ?? 0,
                    BoxCount = isBoxTag ? (detail?.Box_Qty ?? 0) : 0,
                    PartCount = isPart ? (detail?.Part_Qty ?? 0) : 0,
                    IsBoxTag = isBoxTag,
                    IsPart = isPart,
                    Status = "Pending"
                };
            }).ToList();

            return Ok(new
            {
                Id = header?.Id ?? 0,
                CustomerName = customer?.CustomerName,
                CustomerId = invoice.CustomerId,
                InvoiceNumber = invoice.InvoiceNumber,
                InvoiceId = invoice.Id,
                IsBoxTag = isBoxTag,
                IsPart = isPart,
                Status = header?.Status ?? "IN PROGRESS",
                Parts = parts
            });
        }

        // ── POST /api/partscan/scan ───────────────────────────────────────────
        [HttpPost("scan")]
        public async Task<IActionResult> Scan([FromBody] ScanRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Barcode))
                return BadRequest("Barcode is empty");

            var barcode = req.Barcode.Trim();

            // ── Step 1: Parse barcode ─────────────────────────────────────────
            var (parsedPartNo, parsedSerialNo, scannedQty) =
    BarcodeParser.Parse(barcode);


            if (string.IsNullOrEmpty(parsedPartNo))
                return BadRequest($"Could not extract Part Number from barcode. Raw: '{barcode}'");

            if (string.IsNullOrEmpty(parsedSerialNo))
                return BadRequest($"Could not extract Serial Number from barcode. Raw: '{barcode}'");

            // ── Step 2: Find pending invoice ──────────────────────────────────
            var invoice = await _context.Invoices
                .Where(x => x.CreatedBy == req.UserId && x.DispatchStatus == "Pending")
                .OrderByDescending(x => x.Id)
                .FirstOrDefaultAsync();

            if (invoice == null)
                return BadRequest("No pending invoice found for this user");

            var allPendingLines = await _context.Invoices
                .Where(x =>
                    x.InvoiceNumber == invoice.InvoiceNumber &&
                    x.DispatchStatus == "Pending")
                .ToListAsync();

            // ── Step 3: Match part number ─────────────────────────────────────
            var matchedLine =
                allPendingLines.FirstOrDefault(x =>
                    string.Equals(x.PartNumber, parsedPartNo, StringComparison.OrdinalIgnoreCase)) ??
                allPendingLines.FirstOrDefault(x =>
                    parsedPartNo.Contains(x.PartNumber, StringComparison.OrdinalIgnoreCase));

            if (matchedLine == null)
                return BadRequest($"Part '{parsedPartNo}' not found in invoice {invoice.InvoiceNumber}");

            string partNo = matchedLine.PartNumber;
            int invoiceQty = allPendingLines
                .Where(x => x.PartNumber == partNo)
                .Sum(x => x.Quantity);

            // ── Step 4: Duplicate serial check ────────────────────────────────
            bool alreadyScanned = await _context.PartScanSerials
                .AnyAsync(x =>
                    x.Invoice_Number == invoice.InvoiceNumber &&
                    x.Serial_No == parsedSerialNo);

            if (alreadyScanned)
                return BadRequest($"Duplicate! Serial '{parsedSerialNo}' already scanned.");

            // ── Step 5: Ensure header ─────────────────────────────────────────
            var header = await _context.PartScanHeader
                .FirstOrDefaultAsync(x =>
                    x.Invoice_Number == invoice.InvoiceNumber && x.Is_Active);

            if (header == null)
            {
                var customer = await _context.CustomerMasters
                    .FirstOrDefaultAsync(x => x.CustomerId == invoice.CustomerId);

                header = new PartScanHeader
                {
                    Invoice_Number = invoice.InvoiceNumber,
                    Customer_Name = customer?.CustomerName ?? "",
                    Customer_No = invoice.CustomerId,
                    Status = "IN PROGRESS",
                    Total_Qty = allPendingLines.Sum(x => x.Quantity),
                    Scanned_Qty = 0,
                    Is_Active = true,
                    Created_By = req.UserId,
                    Created_On = DateTime.Now
                };
                _context.PartScanHeader.Add(header);
                await _context.SaveChangesAsync();
            }

            // ── Step 6: Ensure detail row ─────────────────────────────────────
            var detail = await _context.PartScanDetails
                .FirstOrDefaultAsync(x =>
                    x.Header_Id == header.Id &&
                    x.Part_No == partNo &&
                    x.Is_Active);

            if (detail == null)
            {
                detail = new PartScanDetail
                {
                    Header_Id = header.Id,
                    Part_No = partNo,
                    Invoice_Qty = invoiceQty,
                    Label_Qty = 0,
                    Box_Qty = 0,
                    Part_Qty = 0,
                    Is_Active = true,
                    Created_By = req.UserId,
                    Created_On = DateTime.Now
                };
                _context.PartScanDetails.Add(detail);
                await _context.SaveChangesAsync(); // flush to get detail.Id
            }

            // ── Step 7: Guard over-scan ───────────────────────────────────────
            // ── Step 7: Guard over-scan ───────────────────────────────────────

            bool isBoxBarcode =
     barcode.Contains(" ") &&
     Regex.IsMatch(barcode, @"\d{10,}");

            if (isBoxBarcode)
            {
                if (detail.Box_Qty >= invoiceQty)
                    return BadRequest(
                        $"Box {partNo} already fully scanned ({invoiceQty}/{invoiceQty})");
            }
            else
            {
                if (detail.Part_Qty >= invoiceQty)
                    return BadRequest(
                        $"Part {partNo} already fully scanned ({invoiceQty}/{invoiceQty})");
            }

            // ── Step 8: Record unique serial ──────────────────────────────────
            _context.PartScanSerials.Add(new PartScanSerial
            {
                Header_Id = header.Id,
                Detail_Id = detail.Id,
                Invoice_Number = invoice.InvoiceNumber,
                Part_No = partNo,
                Serial_No = parsedSerialNo,
                Raw_Barcode = barcode,
                Scanned_By = req.UserId,
                Scanned_On = DateTime.Now
            });

            // ── Step 9: Increment ─────────────────────────────────────────────
            // ── Step 9: Increment ─────────────────────────────────────────────

            detail.Label_Qty += scannedQty;



            if (isBoxBarcode)
            {
                detail.Box_Qty += scannedQty;
            }
            else
            {
                detail.Part_Qty += scannedQty;
            }

            detail.Last_Scan = DateTime.Now;
            detail.Modified_By = req.UserId;
            detail.Modified_On = DateTime.Now;

            header.Scanned_Qty++;
            header.Modified_By = req.UserId;
            header.Modified_On = DateTime.Now;

            // Recompute all-complete
            var allDetails = await _context.PartScanDetails
                .Where(x => x.Header_Id == header.Id && x.Is_Active)
                .ToListAsync();
            var customerInfo = await _context.CustomerMasters
                .FirstOrDefaultAsync(x => x.CustomerId == invoice.CustomerId);

            bool requireBox = customerInfo?.IsBox == true;
            bool requirePart = customerInfo?.IsPart == true;

            // Use the existing isBoxBarcode variable declared above
            if (isBoxBarcode && !requireBox)
            {
                return BadRequest("Box scanning is not required for this customer.");
            }

            if (!isBoxBarcode && !requirePart)
            {
                return BadRequest("Part scanning is not required for this customer.");
            }

            bool allComplete = allPendingLines
                .GroupBy(x => x.PartNumber)
                .All(g =>
                {
                    int reqQty = g.Sum(x => x.Quantity);

                    var d = g.Key == partNo
                        ? detail
                        : allDetails.FirstOrDefault(x => x.Part_No == g.Key);

                    bool boxDone =
                        !requireBox || (d?.Box_Qty ?? 0) >= reqQty;

                    bool partDone =
                        !requirePart || (d?.Part_Qty ?? 0) >= reqQty;

                    return boxDone && partDone;
                });

            if (allComplete)
                header.Status = "COMPLETED";

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Scanned Successfully",
                partNo,
                serialNo = parsedSerialNo,
                labelQty = detail.Label_Qty,
                boxQty = detail.Box_Qty,
                partQty = detail.Part_Qty,
                invoiceQty,
                headerId = header.Id,
                headerStatus = header.Status,
                scanType = isBoxBarcode ? "BOX SCAN" : "PART SCAN"
            });
        }

        // ── POST /api/partscan/confirm/{headerId} ─────────────────────────────
        [HttpPost("confirm/{headerId}")]
        public async Task<IActionResult> Confirm(int headerId, [FromQuery] int userId)
        {
            var header = await _context.PartScanHeader.FindAsync(headerId);
            if (header == null)
                return NotFound("Header not found");

            var details = await _context.PartScanDetails
                .Where(x => x.Header_Id == headerId && x.Is_Active)
                .ToListAsync();

            var customer = await _context.CustomerMasters
    .FirstOrDefaultAsync(x => x.CustomerId == header.Customer_No);

            bool requireBox = customer?.IsBox == true;
            bool requirePart = customer?.IsPart == true;

            var incomplete = details.Where(d =>
                (requireBox && d.Box_Qty < d.Invoice_Qty) ||
                (requirePart && d.Part_Qty < d.Invoice_Qty)
            ).ToList();
            if (incomplete.Any())
                return BadRequest(
                    $"Scan incomplete: {string.Join(", ", incomplete.Select(d => $"{d.Part_No} ({d.Part_Qty}/{d.Invoice_Qty})"))}");

            header.Status = "CONFIRMED";
            header.Modified_By = userId;
            header.Modified_On = DateTime.Now;

            var pendingLines = await _context.Invoices
                .Where(x =>
                    x.InvoiceNumber == header.Invoice_Number &&
                    x.DispatchStatus == "Pending")
                .ToListAsync();

            foreach (var line in pendingLines)
                line.DispatchStatus = "Dispatched";

            await _context.SaveChangesAsync();
            return Ok("Confirmed and saved successfully");
        }
    }

    public class ScanRequest
    {
        public int UserId { get; set; }
        public string Barcode { get; set; } = string.Empty;
    }
}
