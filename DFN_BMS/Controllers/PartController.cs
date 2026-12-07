
using DFN_BMS.DB;
using DFN_BMS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DFN_BMS.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PartController : ControllerBase
    {
        private readonly AppDbContext _context;

        public PartController(AppDbContext context)
        {
            _context = context;
        }

        // =========================================
        // GET DROPDOWN VALUES
        // =========================================

        [HttpGet("dropdown-values")]
        public async Task<IActionResult> GetDropdownValues()
        {
            var partTypes = await _context.PartTypeMasters
                .AsNoTracking()
                .Where(x => x.IsActive)
                .OrderBy(x => x.PartTypeName)
                .Select(x => new
                {
                    x.PartTypeId,
                    x.PartTypeName
                })
                .ToListAsync();

            var uoms = await _context.UomTypeMasters
                .AsNoTracking()
                .Where(x => x.IsActive)
                .OrderBy(x => x.UomName)
                .Select(x => new
                {
                    x.UomId,
                    x.UomName
                })
                .ToListAsync();

            return Ok(new { partTypes, uoms });
        }

        // =========================================
        // GET ALL PARTS
        // =========================================

        [HttpGet]
        public async Task<IActionResult> GetParts()
        {
            var parts = await (
                from p in _context.PartMasters.AsNoTracking()

                join pt in _context.PartTypeMasters.AsNoTracking()
                    on p.PartTypeId equals pt.PartTypeId into partTypes

                from pt in partTypes.DefaultIfEmpty()

                join u in _context.UomTypeMasters.AsNoTracking()
                    on p.UomId equals u.UomId into uoms

                from u in uoms.DefaultIfEmpty()

                where p.IsActive

                orderby p.PartId descending

                select new
                {
                    p.PartId,
                    p.PartNumber,
                    p.PartName,
                    p.PartTypeId,
                    PartTypeName = pt != null ? pt.PartTypeName : "",
                    p.Description,
                    p.UomId,
                    UomName = u != null ? u.UomName : "",
                    p.BarcodeType,
                    p.CreatedOn,
                    p.ModifiedOn
                }
            ).ToListAsync();

            return Ok(parts);
        }
        // =========================================
        // GET PART BY ID
        // =========================================

        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetPartById(int id)
        {
            var part = await (
                from p in _context.PartMasters.AsNoTracking()

                join pt in _context.PartTypeMasters.AsNoTracking()
                    on p.PartTypeId equals pt.PartTypeId into partTypes

                from pt in partTypes.DefaultIfEmpty()

                join u in _context.UomTypeMasters.AsNoTracking()
                    on p.UomId equals u.UomId into uoms

                from u in uoms.DefaultIfEmpty()

                where p.PartId == id && p.IsActive

                select new
                {
                    p.PartId,
                    p.PartNumber,
                    p.PartName,
                    p.PartTypeId,
                    PartTypeName = pt != null ? pt.PartTypeName : "",
                    p.Description,
                    p.UomId,
                    UomName = u != null ? u.UomName : "",
                    p.BarcodeType
                }
            ).FirstOrDefaultAsync();

            if (part == null)
                return NotFound("Part not found");

            return Ok(part);
        }

        // =========================================
        // CREATE PART
        // =========================================

        [HttpPost]
        public async Task<IActionResult> CreatePart(
            [FromBody] PartMasterRequest request)
        {
            if (request == null)
                return BadRequest("Invalid part data");

            var validation = ValidateRequest(request);

            if (validation != null)
                return BadRequest(validation);

            try
            {
                // IMPORTANT:
                // Execute the complete transaction inside
                // SQL Server's execution strategy.

                var strategy = _context.Database.CreateExecutionStrategy();

                return await strategy.ExecuteAsync<IActionResult>(
                    async () =>
                    {
                        await using var transaction =
                            await _context.Database.BeginTransactionAsync();

                        string partNumber =
                            request.PartNumber.Trim().ToUpperInvariant();

                        string partName =
                            request.PartName.Trim();

                        // Duplicate Part Number validation

                        bool numberExists =
                            await _context.PartMasters.AnyAsync(x =>
                                x.IsActive &&
                                x.PartNumber.ToUpper() == partNumber);

                        if (numberExists)
                            return BadRequest("Part Number already exists");

                        // Get or create Part Type
                        var partType = await GetOrCreatePartTypeAsync(
                            request.PartTypeName);

                        var uom = await GetOrCreateUomAsync(
                            request.UomName);

                        var part = new PartMaster
                        {
                            PartNumber = partNumber,
                            PartName = partName,
                            PartTypeId = partType.PartTypeId,
                            Description = request.Description,
                            UomId = uom.UomId,
                            BarcodeType = request.BarcodeType.Trim().ToUpperInvariant(),
                            IsActive = true,
                            CreatedOn = DateTime.Now
                        };

                        _context.PartMasters.Add(part);

                        await _context.SaveChangesAsync();

                        await transaction.CommitAsync();



                        return Ok(new
                        {
                            part.PartId,
                            part.PartNumber,
                            part.PartName,
                            part.PartTypeId,
                            PartTypeName = partType.PartTypeName,
                            part.Description,
                            part.UomId,
                            UomName = uom.UomName,
                            part.BarcodeType
                        });
                    });
            }
            catch (DbUpdateException ex)
            {
                return Conflict(
                    "Database error while saving Part. " +
                    ex.GetBaseException().Message);
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.GetBaseException().Message);
            }
        }

        // =========================================
        // UPDATE PART
        // =========================================

        [HttpPut("{id:int}")]
        public async Task<IActionResult> UpdatePart(
            int id,
            [FromBody] PartMasterRequest request)
        {
            if (request == null)
                return BadRequest("Invalid part data");

            var validation = ValidateRequest(request);

            if (validation != null)
                return BadRequest(validation);

            try
            {
                var strategy = _context.Database.CreateExecutionStrategy();

                return await strategy.ExecuteAsync<IActionResult>(
                    async () =>
                    {
                        await using var transaction =
                            await _context.Database.BeginTransactionAsync();

                        var existing = await _context.PartMasters
                            .FirstOrDefaultAsync(x =>
                                x.PartId == id && x.IsActive);

                        if (existing == null)
                            return NotFound("Part not found");

                        string partNumber =
                            request.PartNumber.Trim().ToUpperInvariant();

                        bool numberExists =
                            await _context.PartMasters.AnyAsync(x =>
                                x.IsActive &&
                                x.PartId != id &&
                                x.PartNumber.ToUpper() == partNumber);

                        if (numberExists)
                            return BadRequest("Part Number already exists");

                        // Get or create Part Type

                        var partType =
                            await GetOrCreatePartTypeAsync(
                                request.PartTypeName);

                        // Get or create UOM

                        var uom =
                            await GetOrCreateUomAsync(
                                request.UomName);

                        // Update Part

                        existing.PartNumber = partNumber;
                        existing.PartName = request.PartName.Trim();
                        existing.PartTypeId = partType.PartTypeId;

                        existing.Description =
                            string.IsNullOrWhiteSpace(request.Description)
                            ? null
                            : request.Description.Trim();

                        existing.UomId = uom.UomId;
                        existing.BarcodeType = request.BarcodeType.Trim().ToUpperInvariant();
                        existing.ModifiedOn = DateTime.Now;

                        await _context.SaveChangesAsync();

                        await transaction.CommitAsync();

                        return Ok(new
                        {
                            existing.PartId,
                            existing.PartNumber,
                            existing.PartName,
                            existing.PartTypeId,
                            PartTypeName = partType.PartTypeName,
                            existing.Description,
                            existing.UomId,
                            UomName = uom.UomName,
                            existing.BarcodeType
                        });
                    });
            }
            catch (DbUpdateException ex)
            {
                return Conflict(
                    "Database error while updating Part. " +
                    ex.GetBaseException().Message);
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.GetBaseException().Message);
            }
        }

        // =========================================
        // DELETE PART (SOFT DELETE)
        // =========================================

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeletePart(int id)
        {
            try
            {
                var part = await _context.PartMasters
                    .FirstOrDefaultAsync(x =>
                        x.PartId == id && x.IsActive);

                if (part == null)
                    return NotFound("Part not found");

                part.IsActive = false;
                part.ModifiedOn = DateTime.Now;

                await _context.SaveChangesAsync();

                return Ok("Part deleted successfully");
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.GetBaseException().Message);
            }
        }

        // =========================================
        // VALIDATION
        // =========================================

        private static string? ValidateRequest(
            PartMasterRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.PartNumber))
                return "Part Number required";

            if (string.IsNullOrWhiteSpace(request.PartName))
                return "Part Name required";

            if (string.IsNullOrWhiteSpace(request.PartTypeName))
                return "Part Type required";

            if (string.IsNullOrWhiteSpace(request.UomName))
                return "UOM required";

            var allowedBarcodeTypes = new[] { "TYPE1", "TYPE2" };
            if (string.IsNullOrWhiteSpace(request.BarcodeType) ||
                !allowedBarcodeTypes.Contains(request.BarcodeType.Trim().ToUpperInvariant()))
                return "Barcode Type must be TYPE1 or TYPE2";

            if (request.PartNumber.Trim().Length > 50)
                return "Part Number cannot exceed 50 characters";

            if (request.PartName.Trim().Length > 150)
                return "Part Name cannot exceed 150 characters";

            if (request.PartTypeName.Trim().Length > 100)
                return "Part Type cannot exceed 100 characters";

            if (request.UomName.Trim().Length > 30)
                return "UOM cannot exceed 30 characters";

            if (request.Description?.Trim().Length > 500)
                return "Description cannot exceed 500 characters";

            return null;
        }

        // =========================================
        // GET OR CREATE PART TYPE
        // =========================================

        private async Task<PartTypeMaster> GetOrCreatePartTypeAsync(string value)
        {
            string name = value.Trim();

            var item = await _context.PartTypeMasters
                .FirstOrDefaultAsync(x =>
                    x.PartTypeName.ToUpper() == name.ToUpper());

            if (item != null)
            {
                if (!item.IsActive)
                {
                    item.IsActive = true;
                    await _context.SaveChangesAsync();
                }

                return item;
            }

            item = new PartTypeMaster
            {
                PartTypeName = name,
                IsActive = true,
                CreatedOn = DateTime.Now
            };

            _context.PartTypeMasters.Add(item);

            // IMPORTANT: Generate PartTypeId from database
            await _context.SaveChangesAsync();

            return item;
        }

        // =========================================
        // GET OR CREATE UOM
        // =========================================

        private async Task<UomTypeMaster> GetOrCreateUomAsync(string value)
        {
            string name = value.Trim().ToUpperInvariant();

            var item = await _context.UomTypeMasters
                .FirstOrDefaultAsync(x =>
                    x.UomName.ToUpper() == name);

            if (item != null)
            {
                if (!item.IsActive)
                {
                    item.IsActive = true;
                    await _context.SaveChangesAsync();
                }

                return item;
            }

            item = new UomTypeMaster
            {
                UomName = name,
                IsActive = true,
                CreatedOn = DateTime.Now
            };

            _context.UomTypeMasters.Add(item);

            // IMPORTANT: Generate UomId from database
            await _context.SaveChangesAsync();

            return item;
        }
    }
}
