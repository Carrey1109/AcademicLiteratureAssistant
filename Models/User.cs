using System.ComponentModel.DataAnnotations;

namespace AcademicLiteratureAssistant.Models
{
    public class User
    {
        [Key]
        public int UserId { get; set; }

        [Required]
        [MaxLength(50)]
        public string Username { get; set; } = string.Empty;

        [Required]
        public string PasswordHash { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [MaxLength(100)]
        public string Email { get; set; } = string.Empty;

        [MaxLength(20)]
        public string ThemePreference { get; set; } = "light"; // 預設淺色模式 ("light" 或 "dark")

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        // 導覽屬性：一個使用者擁有多個主題與分析紀錄
        public ICollection<Topic> Topics { get; set; } = new List<Topic>();
        public ICollection<AiAnalysisLog> AiAnalysisLogs { get; set; } = new List<AiAnalysisLog>();
    }
}