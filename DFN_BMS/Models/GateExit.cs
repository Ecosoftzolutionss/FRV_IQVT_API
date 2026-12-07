using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DFN_BMS.Models
{
    [Table("GateExit")]
    public class GateExit
    {
        [Key]
        [Column("gateExit_ID")]
        public int GateExit_ID { get; set; }

        [Column("customer_ID")]
        public int Customer_ID { get; set; }

        [Column("invoice_Number")]
        public string? Invoice_Number { get; set; }

        [Column("part_Number")]
        public string? Part_Number { get; set; }

        [Column("quantity")]
        public int Quantity { get; set; }

        [Column("exit_Status")]
        public string? Exit_Status { get; set; }

        [Column("created_By")]
        public int Created_By { get; set; }

        [Column("created_Date")]
        public DateTime Created_Date { get; set; }


        public string? DespatchID { get; set; }
    }
}