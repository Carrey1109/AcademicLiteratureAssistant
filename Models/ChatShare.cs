using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AcademicLiteratureAssistant.Models
{
    public class ChatShare
    {
        [Key]
        public int ChatShareId { get; set; }

        [Required]
        public int SenderUserId { get; set; }

        [ForeignKey(nameof(SenderUserId))]
        public User? SenderUser { get; set; }

        [Required]
        public int ReceiverUserId { get; set; }

        [ForeignKey(nameof(ReceiverUserId))]
        public User? ReceiverUser { get; set; }

        [Required]
        public int SessionId { get; set; }

        [ForeignKey(nameof(SessionId))]
        public ChatSession? Session { get; set; }

        // Pending / Accepted / Rejected
        [Required]
        [MaxLength(20)]
        public string Status { get; set; } = "Pending";

        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}