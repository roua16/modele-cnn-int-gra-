using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using ITStockM.Domain.Base;

namespace ITStockM.Domain.Entities
{
    [Table("AnomalyAlert", Schema = "dbo")]
    public class AnomalyAlert : BaseEntity
    {
        [Required]
        public int MaterielId { get; set; }

        [Column(TypeName = "datetime2")]
        public DateTime DetectedAt { get; set; } = DateTime.UtcNow;

        [Required]
        [MaxLength(50)]
        public string AlertType { get; set; }

        [Required]
        [MaxLength(20)]
        public string Severity { get; set; } = Enums.AlertSeverity.Warning;

        [Required]
        [MaxLength(1000)]
        public string Description { get; set; }

        public bool IsResolved { get; set; } = false;

        [Column(TypeName = "datetime2")]
        public DateTime? ResolvedAt { get; set; }

        [ForeignKey(nameof(MaterielId))]
        public Materiel Materiel { get; set; } = null!;
    }
}
