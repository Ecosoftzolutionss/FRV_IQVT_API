namespace DFN_BMS.Models
{
    public class PartScanDetail
    {
        public int Id { get; set; }
        public int Header_Id { get; set; }
        public string Part_No { get; set; } = string.Empty;
        public int Invoice_Qty { get; set; }
        public int Label_Qty { get; set; }
        public int Box_Qty { get; set; }
        public int Part_Qty { get; set; }
        public DateTime? Last_Scan { get; set; }
        public bool Is_Active { get; set; }
        public int Created_By { get; set; }
        public DateTime Created_On { get; set; }
        public int? Modified_By { get; set; }
        public DateTime? Modified_On { get; set; }
    }
}
