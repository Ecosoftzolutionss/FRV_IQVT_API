using System.Text.Json;
using DFN_BMS.DB;
using DFN_BMS.Helpers;
using DFN_BMS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DFN_BMS.Controllers
{
    [Route("api/box-label-generation")]
    [ApiController]
    public class BoxLabelGenerationController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ILogger<BoxLabelGenerationController> _logger;

        public BoxLabelGenerationController(
            AppDbContext context,
            ILogger<BoxLabelGenerationController> logger)
        {
            _context = context;
            _logger = logger;
        }

        // GET: api/box-label-generation/boxes
        [HttpGet("boxes")]
        public async Task<IActionResult> GetBoxes()
        {
            var boxes = await (
                from b in _context.BoxMasters.AsNoTracking()
                join p in _context.PartMasters.AsNoTracking()
                    on b.PartId equals p.PartId
                join u in _context.UomTypeMasters.AsNoTracking()
                    on p.UomId equals u.UomId into uoms
                from u in uoms.DefaultIfEmpty()
                where b.IsActive && p.IsActive
                orderby b.BoxName
                select new
                {
                    b.BoxId,
                    b.BoxName,
                    b.PartId,
                    p.PartNumber,
                    p.PartName,
                    UomName = u != null ? u.UomName : string.Empty,
                    b.StuffQuantity,
                    BarcodeType = string.IsNullOrWhiteSpace(p.BarcodeType)
                        ? "TYPE1"
                        : p.BarcodeType
                }
            ).ToListAsync();

            return Ok(boxes);
        }

        // POST: api/box-label-generation/sessions
        [HttpPost("sessions")]
        public async Task<IActionResult> CreateSession(
            [FromBody] CreateBoxLabelSessionRequest request)
        {
            try
            {
                if (request == null || request.BoxId <= 0)
                    return BadRequest("Please select a valid Box Name");

                if (request.StuffQuantity <= 0)
                    return BadRequest("Stuff Quantity must be greater than zero");

                var box = await GetBoxDetails(request.BoxId);
                if (box == null)
                    return NotFound("Active Box Master record not found");

                var session = new BoxLabelGenerationSession
                {
                    SessionId = Guid.NewGuid(),
                    BoxId = request.BoxId,
                    StuffQuantity = request.StuffQuantity,
                    IsClosed = false,
                    CreatedOn = DateTime.Now
                };

                _context.BoxLabelGenerationSessions.Add(session);
                await _context.SaveChangesAsync();

                return Ok(new
                {
                    session.SessionId,
                    session.StuffQuantity,
                    Box = new
                    {
                        box.BoxId,
                        box.BoxName,
                        box.PartId,
                        box.PartNumber,
                        box.PartName,
                        box.UomName,
                        StuffQuantity = session.StuffQuantity,
                        box.BarcodeType
                    }
                });
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database error while creating Box Label session");
                return StatusCode(500, new
                {
                    message = "Database error while creating scanning session",
                    detail = ex.GetBaseException().Message
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating Box Label session");
                return StatusCode(500, new
                {
                    message = "Unable to create scanning session",
                    detail = ex.GetBaseException().Message
                });
            }
        }

        // GET: api/box-label-generation/sessions/{sessionId}
        [HttpGet("sessions/{sessionId:guid}")]
        public async Task<IActionResult> GetSession(Guid sessionId)
        {
            var session = await _context.BoxLabelGenerationSessions
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.SessionId == sessionId && !x.IsClosed);

            if (session == null)
                return NotFound("Scanning session not found or already closed");

            return Ok(new
            {
                session.SessionId,
                session.StuffQuantity,
                scans = await GetScans(sessionId)
            });
        }

        // PUT: api/box-label-generation/sessions/{sessionId}/quantity
        [HttpPut("sessions/{sessionId:guid}/quantity")]
        public async Task<IActionResult> UpdateSessionQuantity(
            Guid sessionId,
            [FromBody] UpdateSessionQuantityRequest request)
        {
            if (request == null || request.StuffQuantity <= 0)
                return BadRequest("Stuff Quantity must be greater than zero");

            var session = await _context.BoxLabelGenerationSessions
                .FirstOrDefaultAsync(x => x.SessionId == sessionId && !x.IsClosed);

            if (session == null)
                return NotFound("Scanning session not found or already closed");

            var scannedCount = await _context.BoxLabelGenerationScans
                .CountAsync(x => x.SessionId == sessionId && x.IsActive);

            if (request.StuffQuantity < scannedCount)
                return BadRequest(
                    $"Stuff Quantity cannot be less than scanned count ({scannedCount})");

            session.StuffQuantity = request.StuffQuantity;
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Stuff Quantity updated successfully",
                session.StuffQuantity
            });
        }

        // POST: api/box-label-generation/scan
        // Duplicate validation is based on Serial Number across both scan applications.
        [HttpPost("scan")]
        public async Task<IActionResult> ScanPart(
            [FromBody] ScanBoxPartRequest request)
        {
            if (request == null || request.SessionId == Guid.Empty)
                return BadRequest("Invalid scanning session");

            if (string.IsNullOrWhiteSpace(request.Barcode))
                return BadRequest("Please scan a part barcode");

            var rawBarcode = request.Barcode.Trim();
            if (rawBarcode.Length > 1000)
                return BadRequest("Scanned barcode is too long");

            var session = await _context.BoxLabelGenerationSessions
                .FirstOrDefaultAsync(x =>
                    x.SessionId == request.SessionId && !x.IsClosed);

            if (session == null)
                return NotFound("Scanning session not found or already closed");

            if (session.StuffQuantity <= 0)
                return BadRequest("Please enter a valid Stuff Quantity");

            var box = await GetBoxDetails(session.BoxId);
            if (box == null)
                return NotFound("The selected Box Master record is no longer active");

            var currentScans = await _context.BoxLabelGenerationScans
                .Where(x => x.SessionId == session.SessionId && x.IsActive)
                .ToListAsync();

            if (currentScans.Count >= session.StuffQuantity)
                return BadRequest(
                    "Required Stuff Quantity is already completed. No more scans are allowed");

            // Keep the existing Box Label parser for Part Number extraction.
            var parsedBoxBarcode = BoxLabelBarcodeHelper.Parse(rawBarcode, box.BarcodeType);
            var extractedPartNumber = parsedBoxBarcode.PartNo;

            if (string.IsNullOrWhiteSpace(extractedPartNumber))
                return BadRequest(
                    $"Unable to read Part Number from the {box.BarcodeType} barcode format");

            if (!PartNumbersMatch(extractedPartNumber, box.PartNumber))
                return BadRequest(
                    $"Scanned Part Number '{extractedPartNumber}' does not match selected Part Number '{box.PartNumber}'");

            // Use the same parser already used by PartScanController to extract Serial Number.
            string extractedSerialNumber;
            try
            {
                var (_, parsedSerialNo, _) = BarcodeParser.Parse(rawBarcode, box.BarcodeType);
                extractedSerialNumber = NormalizeSerialNumber(parsedSerialNo);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Unable to parse Serial Number. Barcode Type: {BarcodeType}",
                    box.BarcodeType);
                return BadRequest(
                    $"Unable to read Serial Number from the {box.BarcodeType} barcode format");
            }

            if (string.IsNullOrWhiteSpace(extractedSerialNumber))
                return BadRequest("Unable to read Serial Number from scanned barcode");

            // Check serial number in Part Scan application.
            // This check is global across invoices, not restricted to the current invoice.
            var existsInPartScan = await _context.PartScanSerials
                .AsNoTracking()
                .AnyAsync(x => x.Serial_No != null &&
                    x.Serial_No.Trim().ToUpper() == extractedSerialNumber);

            if (existsInPartScan)
                return BadRequest(
                    $"Duplicate Serial Number! '{extractedSerialNumber}' has already been scanned in Part Scan.");

            // Check serial number in all active Box Label Generation scans.
            var existsInBoxLabel = await _context.BoxLabelGenerationScans
                .AsNoTracking()
                .AnyAsync(x => x.IsActive && x.SerialNo != null &&
                    x.SerialNo.Trim().ToUpper() == extractedSerialNumber);

            if (existsInBoxLabel)
                return BadRequest(
                    $"Duplicate Serial Number! '{extractedSerialNumber}' has already been scanned in Box Label Generation.");

            // Save the raw barcode and its extracted Serial Number.
            var scan = new BoxLabelGenerationScan
            {
                SessionId = session.SessionId,
                RawBarcode = rawBarcode,
                ExtractedPartNumber = extractedPartNumber,
                SerialNo = extractedSerialNumber,
                ScannedOn = DateTime.Now,
                IsActive = true
            };

            _context.BoxLabelGenerationScans.Add(scan);
            await _context.SaveChangesAsync();

            var scans = await GetScans(session.SessionId);
            return Ok(new
            {
                message = $"Scan successful ({scans.Count}/{session.StuffQuantity})",
                scans
            });
        }

        // DELETE: api/box-label-generation/sessions/{sessionId}/scans/{scanId}
        [HttpDelete("sessions/{sessionId:guid}/scans/{scanId:long}")]
        public async Task<IActionResult> DeleteScan(Guid sessionId, long scanId)
        {
            var session = await _context.BoxLabelGenerationSessions
                .FirstOrDefaultAsync(x => x.SessionId == sessionId && !x.IsClosed);

            if (session == null)
                return NotFound("Scanning session not found or already closed");

            var scan = await _context.BoxLabelGenerationScans
                .FirstOrDefaultAsync(x =>
                    x.ScanId == scanId &&
                    x.SessionId == sessionId &&
                    x.IsActive);

            if (scan == null)
                return NotFound("Scanned part not found");

            scan.IsActive = false;
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Scanned part removed",
                scans = await GetScans(sessionId)
            });
        }

        // DELETE: api/box-label-generation/sessions/{sessionId}
        [HttpDelete("sessions/{sessionId:guid}")]
        public async Task<IActionResult> ClearSession(Guid sessionId)
        {
            var session = await _context.BoxLabelGenerationSessions
                .FirstOrDefaultAsync(x => x.SessionId == sessionId && !x.IsClosed);

            if (session == null)
                return NotFound("Scanning session not found or already closed");

            var scans = await _context.BoxLabelGenerationScans
                .Where(x => x.SessionId == sessionId && x.IsActive)
                .ToListAsync();

            foreach (var scan in scans)
                scan.IsActive = false;

            session.IsClosed = true;
            session.ClosedOn = DateTime.Now;
            await _context.SaveChangesAsync();

            return Ok("Scanning session cleared successfully");
        }

        // POST: api/box-label-generation/sessions/{sessionId}/generate
        [HttpPost("sessions/{sessionId:guid}/generate")]
        public async Task<IActionResult> GenerateLabel(Guid sessionId)
        {
            var session = await _context.BoxLabelGenerationSessions
                .FirstOrDefaultAsync(x => x.SessionId == sessionId && !x.IsClosed);

            if (session == null)
                return NotFound("Scanning session not found or already closed");

            var box = await GetBoxDetails(session.BoxId);
            if (box == null)
                return NotFound("Active Box Master record not found");

            var scans = await _context.BoxLabelGenerationScans
                .Where(x => x.SessionId == sessionId && x.IsActive)
                .OrderBy(x => x.ScannedOn)
                .ToListAsync();

            if (scans.Count < session.StuffQuantity)
                return BadRequest(
                    $"Cannot generate label. Required {session.StuffQuantity} scans, but only {scans.Count} completed");

            if (scans.Count > session.StuffQuantity)
                return BadRequest("Scanned quantity cannot exceed Stuff Quantity");

            var labelCode =
                $"BL-{DateTime.Now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

            var qrObject = new
            {
                LabelId = labelCode,
                PartNumber = box.PartNumber,
                PartName = box.PartName,
                BoxName = box.BoxName,
                StuffQuantity = session.StuffQuantity
            };

            var label = new BoxLabel
            {
                LabelCode = labelCode,
                BoxId = box.BoxId,
                PartId = box.PartId,
                BoxName = box.BoxName,
                PartNumber = box.PartNumber,
                PartName = box.PartName,
                UomName = box.UomName,
                StuffQuantity = session.StuffQuantity,
                QrPayload = JsonSerializer.Serialize(qrObject),
                GeneratedOn = DateTime.Now
            };

            _context.BoxLabels.Add(label);
            session.IsClosed = true;
            session.ClosedOn = DateTime.Now;
            await _context.SaveChangesAsync();

            return Ok(new
            {
                label.LabelId,
                label.LabelCode,
                label.BoxId,
                label.PartId,
                label.BoxName,
                label.PartNumber,
                label.PartName,
                label.UomName,
                label.StuffQuantity,
                label.QrPayload,
                label.GeneratedOn
            });
        }

        private async Task<BoxDetailsDto?> GetBoxDetails(int boxId)
        {
            return await (
                from b in _context.BoxMasters.AsNoTracking()
                join p in _context.PartMasters.AsNoTracking()
                    on b.PartId equals p.PartId
                join u in _context.UomTypeMasters.AsNoTracking()
                    on p.UomId equals u.UomId into uoms
                from u in uoms.DefaultIfEmpty()
                where b.BoxId == boxId && b.IsActive && p.IsActive
                select new BoxDetailsDto
                {
                    BoxId = b.BoxId,
                    BoxName = b.BoxName,
                    PartId = p.PartId,
                    PartNumber = p.PartNumber,
                    PartName = p.PartName,
                    UomName = u != null ? u.UomName : string.Empty,
                    StuffQuantity = b.StuffQuantity,
                    BarcodeType = string.IsNullOrWhiteSpace(p.BarcodeType)
                        ? "TYPE1"
                        : p.BarcodeType
                }
            ).FirstOrDefaultAsync();
        }

        private async Task<List<object>> GetScans(Guid sessionId)
        {
            var box = await GetBoxDetailsForSession(sessionId);
            var scans = await _context.BoxLabelGenerationScans
                .AsNoTracking()
                .Where(x => x.SessionId == sessionId && x.IsActive)
                .OrderBy(x => x.ScannedOn)
                .ToListAsync();

            return scans.Select((x, index) => (object)new
            {
                x.ScanId,
                SNo = index + 1,
                PartNumber = box?.PartNumber ?? x.ExtractedPartNumber,
                PartName = box?.PartName ?? string.Empty,
                BoxName = box?.BoxName ?? string.Empty,
                x.RawBarcode,
                Barcode = x.RawBarcode,
                x.ExtractedPartNumber,
                x.SerialNo,
                x.ScannedOn
            }).ToList();
        }

        private async Task<BoxDetailsDto?> GetBoxDetailsForSession(Guid sessionId)
        {
            var boxId = await _context.BoxLabelGenerationSessions
                .Where(x => x.SessionId == sessionId)
                .Select(x => (int?)x.BoxId)
                .FirstOrDefaultAsync();

            return boxId.HasValue
                ? await GetBoxDetails(boxId.Value)
                : null;
        }

        private static bool PartNumbersMatch(string scanned, string selected)
        {
            static string Normalize(string value)
            {
                var result = (value ?? string.Empty).Trim().ToUpperInvariant();
                return result.StartsWith("P", StringComparison.Ordinal)
                    ? result[1..]
                    : result;
            }

            return Normalize(scanned) == Normalize(selected);
        }

        private static string NormalizeSerialNumber(string? value)
        {
            return (value ?? string.Empty).Trim().ToUpperInvariant();
        }

        private sealed class BoxDetailsDto
        {
            public int BoxId { get; set; }
            public string BoxName { get; set; } = string.Empty;
            public int PartId { get; set; }
            public string PartNumber { get; set; } = string.Empty;
            public string PartName { get; set; } = string.Empty;
            public string UomName { get; set; } = string.Empty;
            public int StuffQuantity { get; set; }
            public string BarcodeType { get; set; } = "TYPE1";
        }
    }
}
