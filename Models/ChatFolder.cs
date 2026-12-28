using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AcademicLiteratureAssistant.Models
{
    public class ChatFolder
    {
        [Key]
        public int FolderId { get; set; }

        [Required]
        public int UserId { get; set; }

        [ForeignKey(nameof(UserId))]
        public User? User { get; set; }

        // 父資料夾 ID（null 表示根層資料夾）
        public int? ParentFolderId { get; set; }

        public bool IsPinned { get; set; } = false;

        [ForeignKey(nameof(ParentFolderId))]
        public ChatFolder? ParentFolder { get; set; }

        [Required(ErrorMessage = "請輸入資料夾名稱")]
        [MaxLength(100)]
        public string FolderName { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        public ICollection<ChatFolder> SubFolders { get; set; } = new List<ChatFolder>();
        public ICollection<ChatSession> Sessions { get; set; } = new List<ChatSession>();
    }
}