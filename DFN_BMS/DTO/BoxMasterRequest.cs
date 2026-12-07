
namespace DFN_BMS.Models
{
    public class BoxMasterRequest
    {
        public int PartId { get; set; }

        public string BoxName { get; set; } = string.Empty;

        public int StuffQuantity { get; set; }
    }
}
