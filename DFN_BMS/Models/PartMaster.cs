
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DFN_BMS.Models
{
    [Table("PART_MASTER")]
    public class PartMaster
    {
        [Key]
        [Column("PART_ID")]
        public int PartId { get; set; }

        [Column("PART_NUMBER")]
        public string PartNumber { get; set; } = string.Empty;

        [Column("PART_NAME")]
        public string PartName { get; set; } = string.Empty;

        [Required]
        [MaxLength(10)]
        [Column("BARCODE_TYPE", TypeName = "varchar(10)")]
        public string BarcodeType { get; set; } = "TYPE1";

        [Column("PART_TYPE_ID")]
        public int PartTypeId { get; set; }

        [Column("DESCRIPTION")]
        public string? Description { get; set; }

        [Column("UOM_ID")]
        public int UomId { get; set; }

        [Column("IS_ACTIVE")]
        public bool IsActive { get; set; }

        [Column("CREATED_ON")]
        public DateTime CreatedOn { get; set; }

        [Column("MODIFIED_ON")]
        public DateTime? ModifiedOn { get; set; }
    }
}
