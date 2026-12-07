
using DFN_BMS.DB;
using DFN_BMS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DFN_BMS.Controllers
{
    [Route("api/box-label-generation/report")]
    [ApiController]
    public class BoxLabelReportController : ControllerBase
    {
        private readonly AppDbContext _context;

        public BoxLabelReportController(AppDbContext context)
        {
            _context = context;
        }

        // ==========================================
        // GET: api/box-label-generation/report
        // SEARCH + SERVER SIDE PAGINATION
        // ==========================================

        [HttpGet]
        public async Task<IActionResult> GetReport(
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] string? partName,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10)
        {
            try
            {
                if (page < 1)
                    page = 1;

                if (pageSize < 1)
                    pageSize = 10;

                pageSize = Math.Min(pageSize, 100);

                if (fromDate.HasValue &&
                    toDate.HasValue &&
                    fromDate.Value.Date > toDate.Value.Date)
                {
                    return BadRequest(new
                    {
                        message = "From Date cannot be greater than To Date."
                    });
                }

                // BASE QUERY
                var query = _context.BoxLabels
                    .AsNoTracking()
                    .AsQueryable();

                // FROM DATE FILTER
                if (fromDate.HasValue)
                {
                    DateTime startDate = fromDate.Value.Date;

                    query = query.Where(x =>
                        x.GeneratedOn >= startDate);
                }

                // TO DATE FILTER
                if (toDate.HasValue)
                {
                    DateTime endDate = toDate.Value.Date.AddDays(1);

                    query = query.Where(x =>
                        x.GeneratedOn < endDate);
                }

                // PART NAME FILTER
                if (!string.IsNullOrWhiteSpace(partName))
                {
                    string searchText = partName.Trim();

                    query = query.Where(x =>
                        x.PartName.Contains(searchText));
                }

                // TOTAL RECORD COUNT
                int totalCount = await query.CountAsync();

                // PAGINATION
                int totalPages = (int)Math.Ceiling(
                    totalCount / (double)pageSize
                );

                var data = await query
                    .OrderByDescending(x => x.GeneratedOn)
                    .ThenByDescending(x => x.LabelId)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(x => new
                    {
                        labelId = x.LabelId,
                        labelCode = x.LabelCode,
                        partNumber = x.PartNumber,
                        partName = x.PartName,
                        boxName = x.BoxName,
                        stuffQuantity = x.StuffQuantity,
                        uomName = x.UomName,
                        generatedOn = x.GeneratedOn
                    })
                    .ToListAsync();

                // RESPONSE
                return Ok(new
                {
                    success = true,
                    message = "Box Label Report fetched successfully",

                    data = data,

                    pagination = new
                    {
                        currentPage = page,
                        pageSize = pageSize,
                        totalRecords = totalCount,
                        totalPages = totalPages,
                        hasPreviousPage = page > 1,
                        hasNextPage = page < totalPages
                    }
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    success = false,
                    message = "Error fetching Box Label Report",
                    error = ex.Message
                });
            }
        }

        // ==========================================
        // GET: api/box-label-generation/report/export
        // EXPORT ALL FILTERED RECORDS
        // ==========================================

        [HttpGet("export")]
        public async Task<IActionResult> ExportReport(
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] string? partName)
        {
            try
            {
                if (fromDate.HasValue &&
                    toDate.HasValue &&
                    fromDate.Value.Date > toDate.Value.Date)
                {
                    return BadRequest(new
                    {
                        message = "Invalid date range."
                    });
                }

                var query = _context.BoxLabels
                    .AsNoTracking()
                    .AsQueryable();

                if (fromDate.HasValue)
                {
                    var startDate = fromDate.Value.Date;

                    query = query.Where(x =>
                        x.GeneratedOn >= startDate);
                }

                if (toDate.HasValue)
                {
                    var endDate = toDate.Value.Date.AddDays(1);

                    query = query.Where(x =>
                        x.GeneratedOn < endDate);
                }

                if (!string.IsNullOrWhiteSpace(partName))
                {
                    var searchText = partName.Trim();

                    query = query.Where(x =>
                        x.PartName.Contains(searchText));
                }

                var data = await query
                    .OrderByDescending(x => x.GeneratedOn)
                    .Select(x => new
                    {
                        labelCode = x.LabelCode,
                        partNumber = x.PartNumber,
                        partName = x.PartName,
                        boxName = x.BoxName,
                        stuffQuantity = x.StuffQuantity,
                        uomName = x.UomName,
                        generatedOn = x.GeneratedOn
                    })
                    .ToListAsync();

                return Ok(data);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    success = false,
                    message = "Error exporting Box Label Report",
                    error = ex.Message
                });
            }
        }

        // ==========================================
        // GET: api/box-label-generation/report/{id}
        // REPRINT EXISTING LABEL
        // ==========================================

        [HttpGet("{labelId:long}")]
        public async Task<IActionResult> GetLabelForReprint(long labelId)
        {
            try
            {
                var label = await _context.BoxLabels
                    .AsNoTracking()
                    .Where(x => x.LabelId == labelId)
                    .Select(x => new
                    {
                        labelId = x.LabelId,
                        labelCode = x.LabelCode,
                        boxId = x.BoxId,
                        partId = x.PartId,
                        boxName = x.BoxName,
                        partNumber = x.PartNumber,
                        partName = x.PartName,
                        uomName = x.UomName,
                        stuffQuantity = x.StuffQuantity,
                        qrPayload = x.QrPayload,
                        generatedOn = x.GeneratedOn
                    })
                    .FirstOrDefaultAsync();

                if (label == null)
                {
                    return NotFound(new
                    {
                        success = false,
                        message = "Box Label not found."
                    });
                }

                return Ok(label);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    success = false,
                    message = "Error fetching label details",
                    error = ex.Message
                });
            }
        }
    }
}
