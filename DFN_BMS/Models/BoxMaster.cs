
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DFN_BMS.Models
{
    [Table("BOX_MASTER")]
    public class BoxMaster
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        [Column("BOX_ID")]
        public int BoxId { get; set; }

        [Column("PART_ID")]
        public int PartId { get; set; }

        [Required]
        [MaxLength(150)]
        [Column("BOX_NAME", TypeName = "varchar(150)")]
        public string BoxName { get; set; } = string.Empty;

        [Column("STUFF_QUANTITY")]
        public int StuffQuantity { get; set; }

        [Column("IS_ACTIVE")]
        public bool IsActive { get; set; } = true;

        [Column("CREATED_ON")]
        public DateTime CreatedOn { get; set; }

        [Column("MODIFIED_ON")]
        public DateTime? ModifiedOn { get; set; }
    }
}
