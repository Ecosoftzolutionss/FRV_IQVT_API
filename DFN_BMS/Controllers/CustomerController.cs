using DFN_BMS.DB;
using DFN_BMS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DFN_BMS.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CustomerController : ControllerBase
    {
        private readonly AppDbContext _context;

        public CustomerController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GetCustomers()
        {
            var customers = await _context.CustomerMasters
                .Where(x => x.IsActive == true)
                .OrderByDescending(x => x.CustomerId)
                .ToListAsync();

            return Ok(customers);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetCustomerById(int id)
        {
            var customer = await _context.CustomerMasters
                .FirstOrDefaultAsync(x => x.CustomerId == id && x.IsActive == true);

            if (customer == null)
                return NotFound("Customer not found");

            return Ok(customer);
        }

        [HttpPost]
        public async Task<IActionResult> CreateCustomer(CustomerMaster customer)
        {
            try
            {
                if (customer == null)
                    return BadRequest("Invalid customer data");

                if (string.IsNullOrWhiteSpace(customer.CustomerCode))
                    return BadRequest("Customer Code required");

                if (string.IsNullOrWhiteSpace(customer.CustomerName))
                    return BadRequest("Customer Name required");

                if (string.IsNullOrWhiteSpace(customer.GstNumber))
                    return BadRequest("GST Number required");

                if (string.IsNullOrWhiteSpace(customer.Address))
                    return BadRequest("Address required");

                if (string.IsNullOrWhiteSpace(customer.BarcodeType))
                    return BadRequest("Barcode Type required");

                customer.CustomerCode = customer.CustomerCode.Trim().ToUpper();
                customer.CustomerName = customer.CustomerName.Trim().ToUpper();
                customer.GstNumber = customer.GstNumber.Trim().ToUpper();
                customer.Address = customer.Address.Trim();
                customer.BarcodeType = customer.BarcodeType.Trim().ToUpper();

                //var codeExists = await _context.CustomerMasters.AnyAsync(x =>
                //    x.CustomerCode.ToUpper() == customer.CustomerCode &&
                //    x.IsActive == true);

                //if (codeExists)
                //    return BadRequest("Customer Code already exists");

                var nameExists = await _context.CustomerMasters.AnyAsync(x =>
                    x.CustomerName.ToUpper() == customer.CustomerName &&
                    x.IsActive == true);

                if (nameExists)
                    return BadRequest("Customer Name already exists");

                //var gstExists = await _context.CustomerMasters.AnyAsync(x =>
                //    x.GstNumber.ToUpper() == customer.GstNumber &&
                //    x.IsActive == true);

                //if (gstExists)
                //    return BadRequest("GST Number already exists");

                if (customer.IsBox != true && customer.IsPart != true)
                    return BadRequest("Please select at least one option: Box or Part");

                customer.CustomerId = 0;
                customer.IsInvoice = true;
                customer.IsActive = true;
                customer.CreatedOn = DateTime.Now;

                _context.CustomerMasters.Add(customer);
                await _context.SaveChangesAsync();

                return Ok(customer);
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateCustomer(int id, CustomerMaster customer)
        {
            try
            {
                if (customer == null)
                    return BadRequest("Invalid customer data");

                var existing = await _context.CustomerMasters
                    .FirstOrDefaultAsync(x => x.CustomerId == id && x.IsActive == true);

                if (existing == null)
                    return NotFound("Customer not found");

                if (string.IsNullOrWhiteSpace(customer.CustomerCode))
                    return BadRequest("Customer Code required");

                if (string.IsNullOrWhiteSpace(customer.CustomerName))
                    return BadRequest("Customer Name required");

                if (string.IsNullOrWhiteSpace(customer.GstNumber))
                    return BadRequest("GST Number required");

                if (string.IsNullOrWhiteSpace(customer.Address))
                    return BadRequest("Address required");

                // ADDED — was missing, so BarcodeType could be cleared on update with no error
                if (string.IsNullOrWhiteSpace(customer.BarcodeType))
                    return BadRequest("Barcode Type required");

                customer.CustomerCode = customer.CustomerCode.Trim().ToUpper();
                customer.CustomerName = customer.CustomerName.Trim().ToUpper();
                customer.GstNumber = customer.GstNumber.Trim().ToUpper();
                customer.Address = customer.Address.Trim();
                customer.BarcodeType = customer.BarcodeType.Trim().ToUpper();

                //var duplicateCode = await _context.CustomerMasters.AnyAsync(x =>
                //    x.CustomerCode.ToUpper() == customer.CustomerCode &&
                //    x.CustomerId != id &&
                //    x.IsActive == true);

                //if (duplicateCode)
                //    return BadRequest("Customer Code already exists");

                var duplicateName = await _context.CustomerMasters.AnyAsync(x =>
                    x.CustomerName.ToUpper() == customer.CustomerName &&
                    x.CustomerId != id &&
                    x.IsActive == true);

                if (duplicateName)
                    return BadRequest("Customer Name already exists");

                //var duplicateGst = await _context.CustomerMasters.AnyAsync(x =>
                //    x.GstNumber.ToUpper() == customer.GstNumber &&
                //    x.CustomerId != id &&
                //    x.IsActive == true);

                //if (duplicateGst)
                //    return BadRequest("GST Number already exists");

                if (customer.IsBox != true && customer.IsPart != true)
                    return BadRequest("Please select at least one option: Box or Part");

                existing.CustomerCode = customer.CustomerCode;
                existing.CustomerName = customer.CustomerName;
                existing.GstNumber = customer.GstNumber;
                existing.Address = customer.Address;
                existing.IsInvoice = true;
                existing.IsBox = customer.IsBox;
                existing.IsPart = customer.IsPart;
                existing.BarcodeType = customer.BarcodeType;
                existing.ModifiedBy = customer.ModifiedBy;
                existing.ModifiedOn = DateTime.Now;
                await _context.SaveChangesAsync();
                return Ok(existing);
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteCustomer(int id)
        {
            try
            {
                var customer = await _context.CustomerMasters
                    .FirstOrDefaultAsync(x => x.CustomerId == id && x.IsActive == true);

                if (customer == null)
                    return NotFound("Customer not found");

                customer.IsActive = false;
                customer.ModifiedOn = DateTime.Now;

                await _context.SaveChangesAsync();

                return Ok("Customer deleted successfully");
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }
    }
}