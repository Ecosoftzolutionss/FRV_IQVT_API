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
        // Requires: using System.Text.RegularExpressions;
        [HttpPost("scan")]
        public async Task<IActionResult> Scan([FromBody] ScanRequest req)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.Barcode))
                return BadRequest("Barcode is empty");

            var barcode = req.Barcode.Trim();

            // ── Step 1: Find pending invoice (need customer before parsing) ───
            var invoice = await _context.Invoices
                .AsNoTracking()
                .Where(x => x.CreatedBy == req.UserId && x.DispatchStatus == "Pending")
                .OrderByDescending(x => x.Id)
                .FirstOrDefaultAsync();

            if (invoice == null)
                return BadRequest("No pending invoice found for this user");

            var customer = await _context.CustomerMasters
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.CustomerId == invoice.CustomerId);

            // ── Step 2: Parse barcode using the customer's configured Barcode Type ──
            var (parsedPartNo, parsedSerialNo, scannedQty) =
                BarcodeParser.Parse(barcode, customer?.BarcodeType);

            if (string.IsNullOrEmpty(parsedPartNo))
                return BadRequest($"Could not extract Part Number from barcode. Raw: '{barcode}'");

            if (string.IsNullOrEmpty(parsedSerialNo))
                return BadRequest($"Could not extract Serial Number from barcode. Raw: '{barcode}'");

            if (scannedQty <= 0)
                return BadRequest("Scanned quantity must be greater than zero.");

            var allPendingLines = await _context.Invoices
                .AsNoTracking()
                .Where(x =>
                    x.InvoiceNumber == invoice.InvoiceNumber &&
                    x.DispatchStatus == "Pending")
                .ToListAsync();

            // ── Step 3: Match part number ─────────────────────────────────────
            // Compare with dashes/spaces stripped, since KIA barcodes print
            // "28530-08360" but invoice data stores "2853008360".
            static string NormalizePart(string s) =>
                Regex.Replace(s ?? "", @"[^A-Za-z0-9]", "").ToUpperInvariant();

            string normalizedScanned = NormalizePart(parsedPartNo);

            var matchedLine =
                allPendingLines.FirstOrDefault(x =>
                    NormalizePart(x.PartNumber) == normalizedScanned) ??
                allPendingLines.FirstOrDefault(x =>
                {
                    var p = NormalizePart(x.PartNumber);
                    return p.Length > 0 && normalizedScanned.Contains(p); // guard: empty part would match everything
                });

            if (matchedLine == null)
                return BadRequest($"Part '{parsedPartNo}' not found in invoice {invoice.InvoiceNumber}");

            string partNo = matchedLine.PartNumber;
            int invoiceQty = allPendingLines
                .Where(x => x.PartNumber == partNo)
                .Sum(x => x.Quantity);

            // Identify scan type
            bool isBoxBarcode =
                barcode.Contains(' ') &&
                Regex.IsMatch(barcode, @"\d{10,}");

            bool requireBox = customer?.IsBox == true;
            bool requirePart = customer?.IsPart == true;

            // Validate customer scan configuration BEFORE creating records
            if (isBoxBarcode && !requireBox)
                return BadRequest("Box scanning is not required for this customer.");

            if (!isBoxBarcode && !requirePart)
                return BadRequest("Part scanning is not required for this customer.");

            // ── Step 4+: Transactional work (retry-safe) ──────────────────────
            var strategy = _context.Database.CreateExecutionStrategy();

            // Explicit <IActionResult> is required: the lambda returns both
            // BadRequestObjectResult and OkObjectResult, which have no common inferred type.
            return await strategy.ExecuteAsync<IActionResult>(async () =>
            {
                // On a retry, drop entities left tracked by the failed attempt
                _context.ChangeTracker.Clear();

                await using var transaction =
                    await _context.Database.BeginTransactionAsync(
                        System.Data.IsolationLevel.Serializable);

                try
                {
                    // Step 4: Duplicate serial check
                    bool alreadyScanned = await _context.PartScanSerials
                        .AnyAsync(x =>
                            x.Invoice_Number == invoice.InvoiceNumber &&
                            x.Serial_No == parsedSerialNo);

                    if (alreadyScanned)
                    {
                        await transaction.RollbackAsync();
                        return BadRequest($"Duplicate! Serial '{parsedSerialNo}' already scanned.");
                    }

                    // Step 5: Ensure header
                    var header = await _context.PartScanHeader
                        .FirstOrDefaultAsync(x =>
                            x.Invoice_Number == invoice.InvoiceNumber && x.Is_Active);

                    if (header == null)
                    {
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

                    // Step 6: Ensure detail row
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
                        await _context.SaveChangesAsync();
                    }

                    // Step 7: Validate current quantity + scanned quantity
                    int currentQty = isBoxBarcode ? detail.Box_Qty : detail.Part_Qty;

                    if (currentQty + scannedQty > invoiceQty)
                    {
                        await transaction.RollbackAsync(); // also discards the header/detail just created
                        return BadRequest(
                            $"Scan quantity exceeded for {partNo}. " +
                            $"Current: {currentQty}, Scanned: {scannedQty}, " +
                            $"Invoice: {invoiceQty}");
                    }

                    // Step 8: Record unique serial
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

                    // Step 9: Increment
                    detail.Label_Qty += scannedQty;

                    if (isBoxBarcode)
                        detail.Box_Qty += scannedQty;
                    else
                        detail.Part_Qty += scannedQty;

                    detail.Last_Scan = DateTime.Now;
                    detail.Modified_By = req.UserId;
                    detail.Modified_On = DateTime.Now;

                    header.Scanned_Qty++;
                    header.Modified_By = req.UserId;
                    header.Modified_On = DateTime.Now;

                    // Tracked 'detail' is returned as the same instance by EF, so
                    // allDetails already reflects the unsaved increments above.
                    var allDetails = await _context.PartScanDetails
                        .Where(x => x.Header_Id == header.Id && x.Is_Active)
                        .ToListAsync();

                    bool allComplete = allPendingLines
                        .GroupBy(x => x.PartNumber)
                        .All(g =>
                        {
                            int reqQty = g.Sum(x => x.Quantity);

                            var d = g.Key == partNo
                                ? detail
                                : allDetails.FirstOrDefault(x => x.Part_No == g.Key);

                            bool boxDone = !requireBox || (d?.Box_Qty ?? 0) >= reqQty;
                            bool partDone = !requirePart || (d?.Part_Qty ?? 0) >= reqQty;

                            return boxDone && partDone;
                        });

                    if (allComplete)
                        header.Status = "COMPLETED";

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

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
                catch
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            });
        }

        // ── POST /api/partscan/scan ───────────────────────────────────────────
        //[HttpPost("scan")]
        //public async Task<IActionResult> Scan([FromBody] ScanRequest req)
        //{
        //    if (string.IsNullOrWhiteSpace(req.Barcode))
        //        return BadRequest("Barcode is empty");

        //    var barcode = req.Barcode.Trim();

        //    // ── Step 1: Find pending invoice (moved up — need customer before parsing) ──
        //    var invoice = await _context.Invoices
        //        .Where(x => x.CreatedBy == req.UserId && x.DispatchStatus == "Pending")
        //        .OrderByDescending(x => x.Id)
        //        .FirstOrDefaultAsync();

        //    if (invoice == null)
        //        return BadRequest("No pending invoice found for this user");

        //    var customer = await _context.CustomerMasters
        //        .FirstOrDefaultAsync(x => x.CustomerId == invoice.CustomerId);

        //    // ── Step 2: Parse barcode using the customer's configured Barcode Type ────
        //    var (parsedPartNo, parsedSerialNo, scannedQty) =
        //        BarcodeParser.Parse(barcode, customer?.BarcodeType);

        //    if (string.IsNullOrEmpty(parsedPartNo))
        //        return BadRequest($"Could not extract Part Number from barcode. Raw: '{barcode}'");

        //    if (string.IsNullOrEmpty(parsedSerialNo))
        //        return BadRequest($"Could not extract Serial Number from barcode. Raw: '{barcode}'");

        //    var allPendingLines = await _context.Invoices
        //        .Where(x =>
        //            x.InvoiceNumber == invoice.InvoiceNumber &&
        //            x.DispatchStatus == "Pending")
        //        .ToListAsync();

        //    // ── Step 3: Match part number ─────────────────────────────────────
        //    // ── Step 3: Match part number ─────────────────────────────────────
        //    // Compare with dashes/spaces stripped, since KIA barcodes print
        //    // "28530-08360" but invoice data stores "2853008360".
        //    string NormalizePart(string s) => Regex.Replace(s ?? "", @"[^A-Za-z0-9]", "").ToUpperInvariant();

        //    string normalizedScanned = NormalizePart(parsedPartNo);

        //    var matchedLine =
        //        allPendingLines.FirstOrDefault(x =>
        //            NormalizePart(x.PartNumber) == normalizedScanned) ??
        //        allPendingLines.FirstOrDefault(x =>
        //            normalizedScanned.Contains(NormalizePart(x.PartNumber)));

        //    if (matchedLine == null)
        //        return BadRequest($"Part '{parsedPartNo}' not found in invoice {invoice.InvoiceNumber}");

        //    string partNo = matchedLine.PartNumber;
        //    int invoiceQty = allPendingLines
        //        .Where(x => x.PartNumber == partNo)
        //        .Sum(x => x.Quantity);


        //    // Validate scanned quantity
        //    if (scannedQty <= 0)
        //        return BadRequest("Scanned quantity must be greater than zero.");

        //    // Identify scan type
        //    bool isBoxBarcode =
        //        barcode.Contains(" ") &&
        //        Regex.IsMatch(barcode, @"\d{10,}");

        //    bool requireBox = customer?.IsBox == true;
        //    bool requirePart = customer?.IsPart == true;

        //    // Validate customer scan configuration BEFORE creating records
        //    if (isBoxBarcode && !requireBox)
        //        return BadRequest("Box scanning is not required for this customer.");

        //    if (!isBoxBarcode && !requirePart)
        //        return BadRequest("Part scanning is not required for this customer.");


        //    // ── Step 4: Duplicate serial check ────────────────────────────────

        //    // Step 4: Start transaction and check duplicate serial
        //    await using var transaction = await _context.Database.BeginTransactionAsync(
        //        System.Data.IsolationLevel.Serializable);

        //    bool alreadyScanned = await _context.PartScanSerials
        //        .AnyAsync(x =>
        //            x.Invoice_Number == invoice.InvoiceNumber &&
        //            x.Serial_No == parsedSerialNo);

        //    if (alreadyScanned)
        //        return BadRequest($"Duplicate! Serial '{parsedSerialNo}' already scanned.");

        //    // ── Step 5: Ensure header ─────────────────────────────────────────
        //    var header = await _context.PartScanHeader
        //        .FirstOrDefaultAsync(x =>
        //            x.Invoice_Number == invoice.InvoiceNumber && x.Is_Active);

        //    if (header == null)
        //    {
        //        header = new PartScanHeader
        //        {
        //            Invoice_Number = invoice.InvoiceNumber,
        //            Customer_Name = customer?.CustomerName ?? "",
        //            Customer_No = invoice.CustomerId,
        //            Status = "IN PROGRESS",
        //            Total_Qty = allPendingLines.Sum(x => x.Quantity),
        //            Scanned_Qty = 0,
        //            Is_Active = true,
        //            Created_By = req.UserId,
        //            Created_On = DateTime.Now
        //        };
        //        _context.PartScanHeader.Add(header);
        //        await _context.SaveChangesAsync();
        //    }

        //    // ── Step 6: Ensure detail row ─────────────────────────────────────
        //    var detail = await _context.PartScanDetails
        //        .FirstOrDefaultAsync(x =>
        //            x.Header_Id == header.Id &&
        //            x.Part_No == partNo &&
        //            x.Is_Active);

        //    if (detail == null)
        //    {
        //        detail = new PartScanDetail
        //        {
        //            Header_Id = header.Id,
        //            Part_No = partNo,
        //            Invoice_Qty = invoiceQty,
        //            Label_Qty = 0,
        //            Box_Qty = 0,
        //            Part_Qty = 0,
        //            Is_Active = true,
        //            Created_By = req.UserId,
        //            Created_On = DateTime.Now
        //        };
        //        _context.PartScanDetails.Add(detail);
        //        await _context.SaveChangesAsync();
        //    }


        //    // Step 7: Validate current quantity + scanned quantity
        //    int currentQty = isBoxBarcode
        //        ? detail.Box_Qty
        //        : detail.Part_Qty;

        //    if (currentQty + scannedQty > invoiceQty)
        //    {
        //        return BadRequest(
        //            $"Scan quantity exceeded for {partNo}. " +
        //            $"Current: {currentQty}, Scanned: {scannedQty}, " +
        //            $"Invoice: {invoiceQty}");
        //    }


        //    // ── Step 8: Record unique serial ──────────────────────────────────
        //    _context.PartScanSerials.Add(new PartScanSerial
        //    {
        //        Header_Id = header.Id,
        //        Detail_Id = detail.Id,
        //        Invoice_Number = invoice.InvoiceNumber,
        //        Part_No = partNo,
        //        Serial_No = parsedSerialNo,
        //        Raw_Barcode = barcode,
        //        Scanned_By = req.UserId,
        //        Scanned_On = DateTime.Now
        //    });

        //    // ── Step 9: Increment ─────────────────────────────────────────────
        //    detail.Label_Qty += scannedQty;

        //    if (isBoxBarcode)
        //        detail.Box_Qty += scannedQty;
        //    else
        //        detail.Part_Qty += scannedQty;

        //    detail.Last_Scan = DateTime.Now;
        //    detail.Modified_By = req.UserId;
        //    detail.Modified_On = DateTime.Now;

        //    header.Scanned_Qty++;
        //    header.Modified_By = req.UserId;
        //    header.Modified_On = DateTime.Now;

        //    var allDetails = await _context.PartScanDetails
        //        .Where(x => x.Header_Id == header.Id && x.Is_Active)
        //        .ToListAsync();



        //    bool allComplete = allPendingLines
        //        .GroupBy(x => x.PartNumber)
        //        .All(g =>
        //        {
        //            int reqQty = g.Sum(x => x.Quantity);

        //            var d = g.Key == partNo
        //                ? detail
        //                : allDetails.FirstOrDefault(x => x.Part_No == g.Key);

        //            bool boxDone = !requireBox || (d?.Box_Qty ?? 0) >= reqQty;
        //            bool partDone = !requirePart || (d?.Part_Qty ?? 0) >= reqQty;

        //            return boxDone && partDone;
        //        });

        //    if (allComplete)
        //        header.Status = "COMPLETED";

        //    await _context.SaveChangesAsync();

        //    await transaction.CommitAsync();

        //    return Ok(new
        //    {
        //        message = "Scanned Successfully",
        //        partNo,
        //        serialNo = parsedSerialNo,
        //        labelQty = detail.Label_Qty,
        //        boxQty = detail.Box_Qty,
        //        partQty = detail.Part_Qty,
        //        invoiceQty,
        //        headerId = header.Id,
        //        headerStatus = header.Status,
        //        scanType = isBoxBarcode ? "BOX SCAN" : "PART SCAN"
        //    });
        //}
        // ── POST /api/partscan/confirm/{headerId} ─────────────────────────────

        [HttpPost("confirm/{headerId}")]
        public async Task<IActionResult> Confirm(int headerId, [FromQuery] int userId)
        {
            var header = await _context.PartScanHeader.FindAsync(headerId);

            if (header == null)
                return NotFound("Header not found");

            if (!header.Is_Active)
                return BadRequest("Inactive scan header cannot be confirmed.");

            if (header.Status == "CONFIRMED")
                return BadRequest("This invoice is already confirmed.");

            var customer = await _context.CustomerMasters
                .FirstOrDefaultAsync(x => x.CustomerId == header.Customer_No);

            bool requireBox = customer?.IsBox == true;
            bool requirePart = customer?.IsPart == true;

            // Get all pending invoice lines
            var pendingLines = await _context.Invoices
                .Where(x =>
                    x.InvoiceNumber == header.Invoice_Number &&
                    x.DispatchStatus == "Pending")
                .ToListAsync();

            if (!pendingLines.Any())
                return BadRequest("No pending invoice lines found.");

            // Get existing scan details
            var details = await _context.PartScanDetails
                .Where(x => x.Header_Id == headerId && x.Is_Active)
                .ToListAsync();

            // Validate every invoice part, including missing detail records
            var incompleteParts = pendingLines
                .GroupBy(x => x.PartNumber)
                .Select(g =>
                {
                    int requiredQty = g.Sum(x => x.Quantity);

                    var detail = details.FirstOrDefault(
                        d => d.Part_No == g.Key);

                    int boxQty = detail?.Box_Qty ?? 0;
                    int partQty = detail?.Part_Qty ?? 0;

                    bool incomplete =
                        (requireBox && boxQty < requiredQty) ||
                        (requirePart && partQty < requiredQty);

                    return new
                    {
                        PartNo = g.Key,
                        RequiredQty = requiredQty,
                        BoxQty = boxQty,
                        PartQty = partQty,
                        Incomplete = incomplete
                    };
                })
                .Where(x => x.Incomplete)
                .ToList();

            if (incompleteParts.Any())
            {
                var message = string.Join(", ",
                    incompleteParts.Select(x =>
                        $"{x.PartNo} " +
                        (requireBox
                            ? $"Box ({x.BoxQty}/{x.RequiredQty}) "
                            : "") +
                        (requirePart
                            ? $"Part ({x.PartQty}/{x.RequiredQty})"
                            : "")
                    ));

                return BadRequest($"Scan incomplete: {message}");
            }

            // Confirm header and dispatch invoice
            header.Status = "CONFIRMED";
            header.Modified_By = userId;
            header.Modified_On = DateTime.Now;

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
