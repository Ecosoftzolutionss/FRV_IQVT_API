using System.ComponentModel.DataAnnotations;

namespace DFN_BMS.Models
{
    public class PartMasterRequest
    {
        public string PartNumber { get; set; } = string.Empty;
        public string PartName { get; set; } = string.Empty;
        public string PartTypeName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string UomName { get; set; } = string.Empty;
        public string BarcodeType { get; set; } = "TYPE1";

    }
}
