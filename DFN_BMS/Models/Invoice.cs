using System.ComponentModel.DataAnnotations.Schema;

namespace DFN_BMS.Models
{
    public class Invoice
    {
        public int Id { get; set; }

        [Column("Customer_ID")]
        public int CustomerId { get; set; }

        [Column("Invoice_Number")]
        public string InvoiceNumber { get; set; } = string.Empty;

        [Column("Part_Number")]
        public string PartNumber { get; set; } = string.Empty;

        [Column("DespatchID")]
        public string? DespatchID { get; set; }

        public int Quantity { get; set; }

        [Column("Is_Active")]
        public bool IsActive { get; set; }

        [Column("Created_By")]
        public int CreatedBy { get; set; }

        [Column("Created_On")]
        public DateTime CreatedOn { get; set; }

        [Column("Modified_By")]
        public int? ModifiedBy { get; set; }

        [Column("Modified_On")]
        public DateTime? ModifiedOn { get; set; }

        [Column("Status")]
        public string Status { get; set; } = "ACTIVATE";

        [Column("ApprovalStatus")]
        public string ApprovalStatus { get; set; } = "ACTIVATE";

        [Column("DispatchStatus")]
        public string DispatchStatus { get; set; } = "Pending";


    }
}
