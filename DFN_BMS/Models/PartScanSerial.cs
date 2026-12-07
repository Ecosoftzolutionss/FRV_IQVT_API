namespace DFN_BMS.Models
{
    public class PartScanSerial
    {
        public int Id { get; set; }
        public int Header_Id { get; set; }
        public int Detail_Id { get; set; }
        public string Invoice_Number { get; set; } = string.Empty;
        public string Part_No { get; set; } = string.Empty;
        public string Serial_No { get; set; } = string.Empty;  // unique per label
        public string Raw_Barcode { get; set; } = string.Empty;  // full raw scan
        public int Scanned_By { get; set; }
        public DateTime Scanned_On { get; set; }

    }
}
