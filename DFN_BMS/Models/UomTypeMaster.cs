using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DFN_BMS.Models
{
    [Table("UOM_TYPE_MASTER")]
    public class UomTypeMaster
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("UOM_ID")]
        public int UomId { get; set; }

        [Required]
        [MaxLength(30)]
        [Column("UOM_NAME", TypeName = "varchar(30)")]
        public string UomName { get; set; } = string.Empty;

        [Column("IS_ACTIVE")]
        public bool IsActive { get; set; } = true;

        [Column("CREATED_ON")]
        public DateTime CreatedOn { get; set; }
    }
}