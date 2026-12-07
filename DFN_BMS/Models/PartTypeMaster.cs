using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DFN_BMS.Models
{
    [Table("PART_TYPE_MASTER")]
    public class PartTypeMaster
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("PART_TYPE_ID")]
        public int PartTypeId { get; set; }

        [Required]
        [MaxLength(100)]
        [Column("PART_TYPE_NAME", TypeName = "varchar(100)")]
        public string PartTypeName { get; set; } = string.Empty;

        [Column("IS_ACTIVE")]
        public bool IsActive { get; set; } = true;

        [Column("CREATED_ON")]
        public DateTime CreatedOn { get; set; }
    }
}