using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ITStockM.Domain.Base;

namespace ITStockM.Domain.Entities
{
    [Table("EquipmentRecommendation", Schema = "dbo")]
    public class EquipmentRecommendation : BaseEntity
    {
        [Required]
        public int MaterielId { get; set; }

        [Column(TypeName = "datetime2")]
        public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;

        [Required]
        [MaxLength(50)]
        public string RecommendationType { get; set; }

        [Required]
        [MaxLength(20)]
        public string Priority { get; set; } = Enums.RecommendationPriority.Medium;

        [Required]
        [MaxLength(200)]
        public string Title { get; set; }

        [Required]
        [MaxLength(2000)]
        public string Description { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal? ExpectedCost { get; set; }

        [MaxLength(1000)]
        public string? ExpectedBenefit { get; set; }

        public bool IsApplied { get; set; } = false;

        [ForeignKey(nameof(MaterielId))]
        public Materiel Materiel { get; set; } = null!;
    }
}
