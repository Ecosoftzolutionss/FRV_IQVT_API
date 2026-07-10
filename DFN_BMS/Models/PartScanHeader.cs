namespace DFN_BMS.Models
{
    public class PartScanHeader
    {
        public int Id { get; set; }
        public string Invoice_Number { get; set; } = string.Empty;
        public string Customer_Name { get; set; } = string.Empty;
        public int Customer_No { get; set; }
        public string Status { get; set; } = "IN PROGRESS";
        public int Total_Qty { get; set; }
        public int Scanned_Qty { get; set; }
        public bool Is_Active { get; set; }
        public int Created_By { get; set; }
        public DateTime Created_On { get; set; }
        public int? Modified_By { get; set; }
        public DateTime? Modified_On { get; set; }
    }
}
