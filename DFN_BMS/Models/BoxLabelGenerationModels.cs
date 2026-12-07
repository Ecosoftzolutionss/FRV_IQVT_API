using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DFN_BMS.Models
{
    [Table("BOX_LABEL_GENERATION_SESSION")]
    public class BoxLabelGenerationSession
    {
        [Key]
        [Column("SESSION_ID")]
        public Guid SessionId { get; set; }

        [Column("BOX_ID")]
        public int BoxId { get; set; }

        // Quantity entered by the user for this label-generation session.
        [Column("STUFF_QUANTITY")]
        public int StuffQuantity { get; set; }

        [Column("IS_CLOSED")]
        public bool IsClosed { get; set; }

        [Column("CREATED_ON")]
        public DateTime CreatedOn { get; set; }

        [Column("CLOSED_ON")]
        public DateTime? ClosedOn { get; set; }
    }

    [Table("BOX_LABEL_GENERATION_SCAN")]
    public class BoxLabelGenerationScan
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("SCAN_ID")]
        public long ScanId { get; set; }

        [Column("SESSION_ID")]
        public Guid SessionId { get; set; }

        [Required]
        [MaxLength(1000)]
        [Column("RAW_BARCODE", TypeName = "nvarchar(1000)")]
        public string RawBarcode { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        [Column("EXTRACTED_PART_NUMBER", TypeName = "nvarchar(100)")]
        public string ExtractedPartNumber { get; set; } = string.Empty;

        [Column("SCANNED_ON")]
        public DateTime ScannedOn { get; set; }

        [Column("IS_ACTIVE")]
        public bool IsActive { get; set; } = true;

        [Column("SERIAL_NO")]
        public string? SerialNo { get; set; }
    }

    [Table("BOX_LABEL")]
    public class BoxLabel
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("LABEL_ID")]
        public long LabelId { get; set; }

        [Required]
        [MaxLength(60)]
        [Column("LABEL_CODE", TypeName = "varchar(60)")]
        public string LabelCode { get; set; } = string.Empty;

        [Column("BOX_ID")]
        public int BoxId { get; set; }

        [Column("PART_ID")]
        public int PartId { get; set; }

        [Required]
        [MaxLength(150)]
        [Column("BOX_NAME", TypeName = "nvarchar(150)")]
        public string BoxName { get; set; } = string.Empty;

        [Required]
        [MaxLength(50)]
        [Column("PART_NUMBER", TypeName = "varchar(50)")]
        public string PartNumber { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        [Column("PART_NAME", TypeName = "nvarchar(150)")]
        public string PartName { get; set; } = string.Empty;

        [MaxLength(30)]
        [Column("UOM_NAME", TypeName = "varchar(30)")]
        public string? UomName { get; set; }

        [Column("STUFF_QUANTITY")]
        public int StuffQuantity { get; set; }

        [Required]
        [Column("QR_PAYLOAD", TypeName = "nvarchar(max)")]
        public string QrPayload { get; set; } = string.Empty;

        [Column("GENERATED_ON")]
        public DateTime GeneratedOn { get; set; }
    }

    public class CreateBoxLabelSessionRequest
    {
        [Range(1, int.MaxValue)]
        public int BoxId { get; set; }

        [Range(1, int.MaxValue)]
        public int StuffQuantity { get; set; }
    }

    public class UpdateSessionQuantityRequest
    {
        [Range(1, int.MaxValue)]
        public int StuffQuantity { get; set; }
    }

    public class ScanBoxPartRequest
    {
        public Guid SessionId { get; set; }

        [Required]
        [MaxLength(1000)]
        public string Barcode { get; set; } = string.Empty;
    }
}
