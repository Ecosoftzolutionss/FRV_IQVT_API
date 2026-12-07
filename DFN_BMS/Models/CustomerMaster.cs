using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DFN_BMS.Models
{
    [Table("CUSTOMER_MASTER")]
    public class CustomerMaster
    {
        [Key]
        [Column("Customer_ID")]
        public int CustomerId { get; set; }

        [Column("Customer_Code")]
        public string CustomerCode { get; set; } = string.Empty;

        [Column("Customer_Name")]
        public string CustomerName { get; set; } = string.Empty;

        [Column("GST_Number")]
        public string GstNumber { get; set; } = string.Empty;

        [Column("Address")]
        public string Address { get; set; } = string.Empty;

        [Column("Is_Invoice")]
        public bool? IsInvoice { get; set; }

        [Column("Is_Box_Tag")]
        public bool? IsBox { get; set; }

        [Column("Is_Part")]
        public bool? IsPart { get; set; }

        [Column("Is_Active")]
        public bool? IsActive { get; set; }

        [Column("Created_By")]
        public int CreatedBy { get; set; }

        [Column("Created_On")]
        public DateTime? CreatedOn { get; set; }

        [Column("Modified_By")]
        public int? ModifiedBy { get; set; }

        [Column("Modified_On")]
        public DateTime? ModifiedOn { get; set; }

        [Column("Barcode_Format")]
        public string? BarcodeFormat { get; set; }

        [Column("Parser_Name")]
        public string? ParserName { get; set; }

        [Column("Barcode_Type")]
        public string? BarcodeType { get; set; }
    }
}