using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AcademicLiteratureAssistant.Models
{
    public class ChatSession
    {
        [Key]
        public int SessionId { get; set; }

        [Required]
        public int UserId { get; set; }

        [ForeignKey(nameof(UserId))]
        public User? User { get; set; }

        // null 代表「近期對話（未分類）」
        public int? FolderId { get; set; }

        [ForeignKey(nameof(FolderId))]
        public ChatFolder? Folder { get; set; }

        [Required]
        [MaxLength(100)]
        public string Title { get; set; } = "新對話";

        // 綁定的論文 ID（以逗號分隔，例如 "1,3,5"）
        [MaxLength(500)]
        public string SelectedPaperIds { get; set; } = string.Empty;

        // 論文標題快照（避免分享給他人後，對方沒有該 PaperId 時看不到原標題）
        public string PaperTitlesSnapshot { get; set; } = string.Empty;

        public bool IsPinned { get; set; } = false;

        // 用於分享接收時的重複判斷（取代論文的 Bigram 比對）
        public int? SourceSessionId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        public ICollection<ChatMessage> Messages { get; set; } = new List<ChatMessage>();
    }
}