using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AcademicLiteratureAssistant.Models
{
    public class Topic
    {
        [Key]
        public int TopicId { get; set; }

        [Required]
        public int UserId { get; set; }

        [ForeignKey("UserId")]
        public User? User { get; set; }

        [Required]
        [MaxLength(100)]
        public string TopicName { get; set; } = string.Empty;

        // 自訂主題內容與納入標準
        public string? CustomDefinition { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        // 導覽屬性：一個主題底下包含多篇論文
        public ICollection<Paper> Papers { get; set; } = new List<Paper>();
    }
}