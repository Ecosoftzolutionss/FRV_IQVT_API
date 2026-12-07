
using DFN_BMS.DB;
using DFN_BMS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DFN_BMS.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class BoxController : ControllerBase
    {
        private readonly AppDbContext _context;

        public BoxController(AppDbContext context)
        {
            _context = context;
        }

        // =========================================
        // GET PART NUMBERS FOR DROPDOWN
        // =========================================

        [HttpGet("parts")]
        public async Task<IActionResult> GetParts()
        {
            var parts = await (
                from p in _context.PartMasters.AsNoTracking()

                join pt in _context.PartTypeMasters.AsNoTracking()
                    on p.PartTypeId equals pt.PartTypeId into types

                from pt in types.DefaultIfEmpty()

                join u in _context.UomTypeMasters.AsNoTracking()
                    on p.UomId equals u.UomId into uoms

                from u in uoms.DefaultIfEmpty()

                where p.IsActive

                orderby p.PartNumber

                select new
                {
                    p.PartId,
                    p.PartNumber,
                    p.PartName,
                    p.PartTypeId,
                    PartType = pt != null ? pt.PartTypeName : "",
                    p.UomId,
                    Uom = u != null ? u.UomName : ""
                }
            ).ToListAsync();

            return Ok(parts);
        }

        // =========================================
        // GET ALL BOX MASTER RECORDS
        // =========================================

        [HttpGet]
        public async Task<IActionResult> GetBoxes()
        {
            var boxes = await (
                from b in _context.BoxMasters.AsNoTracking()

                join p in _context.PartMasters.AsNoTracking()
                    on b.PartId equals p.PartId into parts

                from p in parts.DefaultIfEmpty()

                join pt in _context.PartTypeMasters.AsNoTracking()
                    on p!.PartTypeId equals pt.PartTypeId into types

                from pt in types.DefaultIfEmpty()

                join u in _context.UomTypeMasters.AsNoTracking()
                    on p!.UomId equals u.UomId into uoms

                from u in uoms.DefaultIfEmpty()

                where b.IsActive

                orderby b.BoxId descending

                select new
                {
                    b.BoxId,
                    b.PartId,

                    PartNumber = p != null ? p.PartNumber : "",
                    PartName = p != null ? p.PartName : "",

                    PartType = pt != null ? pt.PartTypeName : "",
                    Uom = u != null ? u.UomName : "",

                    b.BoxName,
                    b.StuffQuantity,
                    b.CreatedOn,
                    b.ModifiedOn
                }
            ).ToListAsync();

            return Ok(boxes);
        }

        // =========================================
        // GET BOX BY ID
        // =========================================

        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetBoxById(int id)
        {
            var box = await _context.BoxMasters
                .AsNoTracking()
                .Where(x => x.BoxId == id && x.IsActive)
                .Select(x => new
                {
                    x.BoxId,
                    x.PartId,
                    x.BoxName,
                    x.StuffQuantity
                })
                .FirstOrDefaultAsync();

            if (box == null)
                return NotFound("Box not found");

            return Ok(box);
        }

        // =========================================
        // CREATE BOX
        // =========================================

        [HttpPost]
        public async Task<IActionResult> CreateBox(
            [FromBody] BoxMasterRequest request)
        {
            try
            {
                var validation = ValidateRequest(request);

                if (validation != null)
                    return BadRequest(validation);

                var part = await _context.PartMasters
                    .FirstOrDefaultAsync(x =>
                        x.PartId == request.PartId &&
                        x.IsActive);

                if (part == null)
                    return BadRequest("Selected Part Number not found");

                string boxName = request.BoxName.Trim();

                bool duplicate = await _context.BoxMasters
                    .AnyAsync(x =>
                        x.PartId == request.PartId &&
                        x.BoxName.ToUpper() == boxName.ToUpper() &&
                        x.IsActive);

                if (duplicate)
                    return BadRequest(
                        "Box Name already exists for this Part Number");

                var box = new BoxMaster
                {
                    PartId = request.PartId,
                    BoxName = boxName,
                    StuffQuantity = request.StuffQuantity,
                    IsActive = true,
                    CreatedOn = DateTime.Now
                };

                _context.BoxMasters.Add(box);

                await _context.SaveChangesAsync();

                return Ok(new
                {
                    message = "Box saved successfully",
                    box.BoxId,
                    box.PartId,
                    box.BoxName,
                    box.StuffQuantity
                });
            }
            catch (DbUpdateException ex)
            {
                return StatusCode(
                    500,
                    ex.GetBaseException().Message);
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        // =========================================
        // UPDATE BOX
        // =========================================

        [HttpPut("{id:int}")]
        public async Task<IActionResult> UpdateBox(
            int id,
            [FromBody] BoxMasterRequest request)
        {
            try
            {
                var validation = ValidateRequest(request);

                if (validation != null)
                    return BadRequest(validation);

                var existing = await _context.BoxMasters
                    .FirstOrDefaultAsync(x =>
                        x.BoxId == id && x.IsActive);

                if (existing == null)
                    return NotFound("Box not found");

                var part = await _context.PartMasters
                    .FirstOrDefaultAsync(x =>
                        x.PartId == request.PartId &&
                        x.IsActive);

                if (part == null)
                    return BadRequest("Selected Part Number not found");

                string boxName = request.BoxName.Trim();

                bool duplicate = await _context.BoxMasters
                    .AnyAsync(x =>
                        x.BoxId != id &&
                        x.PartId == request.PartId &&
                        x.BoxName.ToUpper() == boxName.ToUpper() &&
                        x.IsActive);

                if (duplicate)
                    return BadRequest(
                        "Box Name already exists for this Part Number");

                existing.PartId = request.PartId;
                existing.BoxName = boxName;
                existing.StuffQuantity = request.StuffQuantity;
                existing.ModifiedOn = DateTime.Now;

                await _context.SaveChangesAsync();

                return Ok(new
                {
                    message = "Box updated successfully",
                    existing.BoxId,
                    existing.PartId,
                    existing.BoxName,
                    existing.StuffQuantity
                });
            }
            catch (DbUpdateException ex)
            {
                return StatusCode(
                    500,
                    ex.GetBaseException().Message);
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        // =========================================
        // DELETE BOX (SOFT DELETE)
        // =========================================

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeleteBox(int id)
        {
            try
            {
                var box = await _context.BoxMasters
                    .FirstOrDefaultAsync(x =>
                        x.BoxId == id && x.IsActive);

                if (box == null)
                    return NotFound("Box not found");

                box.IsActive = false;
                box.ModifiedOn = DateTime.Now;

                await _context.SaveChangesAsync();

                return Ok("Box deleted successfully");
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        // =========================================
        // VALIDATION
        // =========================================

        private static string? ValidateRequest(
            BoxMasterRequest request)
        {
            if (request == null)
                return "Invalid box data";

            if (request.PartId <= 0)
                return "Please select Part Number";

            if (string.IsNullOrWhiteSpace(request.BoxName))
                return "Box Name required";

            if (request.BoxName.Trim().Length > 150)
                return "Box Name cannot exceed 150 characters";

            if (request.StuffQuantity <= 0)
                return "Stuff Quantity must be greater than zero";

            return null;
        }
    }
}
