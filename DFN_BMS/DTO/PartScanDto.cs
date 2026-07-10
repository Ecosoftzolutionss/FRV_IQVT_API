namespace DFN_BMS.DTO
{
    public class PartScanDto
    {
        public string PartNo { get; set; } = string.Empty;
        public int InvoiceQty { get; set; }
        public int LabelCount { get; set; }  
        public int BoxCount { get; set; }  
        public int PartCount { get; set; }  
        public bool IsBoxTag { get; set; }
        public bool IsPart { get; set; }
        public string Status { get; set; } = "Pending";
    }
}
