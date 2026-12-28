using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AcademicLiteratureAssistant.Models
{
    public class PaperShare
    {
        [Key]
        public int ShareId { get; set; }

        public int SenderUserId { get; set; }
        [ForeignKey("SenderUserId")]
        public User? SenderUser { get; set; }

        public int ReceiverUserId { get; set; }
        [ForeignKey("ReceiverUserId")]
        public User? ReceiverUser { get; set; }

        public int PaperId { get; set; }
        [ForeignKey("PaperId")]
        public Paper? Paper { get; set; }

        [Required]
        [MaxLength(20)]
        public string Status { get; set; } = "Pending"; // Pending, Accepted, Rejected

        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}