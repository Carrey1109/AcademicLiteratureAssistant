using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AcademicLiteratureAssistant.Models
{
    public class AiAnalysisLog
    {
        [Key]
        public int LogId { get; set; }

        [Required]
        public int UserId { get; set; }

        [ForeignKey("UserId")]
        public User? User { get; set; }

        [Required]
        [MaxLength(50)]
        public string ActionType { get; set; } = string.Empty; // 例如："未來方向彙整" 或 "勾選問答"

        // 儲存勾選的論文 ID 列表（例如 "1,3,5"）
        public string? SelectedPaperIds { get; set; }

        public string? PromptQuestion { get; set; }

        [Required]
        public string AiResponse { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}