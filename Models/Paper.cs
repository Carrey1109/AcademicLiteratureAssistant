using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AcademicLiteratureAssistant.Models
{
    public class Paper
    {
        [Key]
        public int PaperId { get; set; }

        [Required(ErrorMessage = "請選擇歸屬自訂主題")]
        public int TopicId { get; set; }

        [ForeignKey("TopicId")]
        public Topic? Topic { get; set; }

        [Required(ErrorMessage = "請輸入出版年份")]
        public int? PublishYear { get; set; }

        [Required(ErrorMessage = "請輸入論文標題")]
        [MaxLength(300)]
        public string Title { get; set; } = string.Empty;

        [Required(ErrorMessage = "請輸入作者")]
        [MaxLength(300)]
        public string? Authors { get; set; }

        [MaxLength(150)]
        public string? ExtractedTopic { get; set; }

        public string? Motivation { get; set; }
        public string? Contribution { get; set; }
        public string? FutureWork { get; set; }
        public string? Methodology { get; set; }
        public string? Scales { get; set; }
        public string? StatisticalMethods { get; set; }

        public string? RawText { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}