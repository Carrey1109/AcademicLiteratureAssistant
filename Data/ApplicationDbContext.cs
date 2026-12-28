using AcademicLiteratureAssistant.Models;
using Microsoft.EntityFrameworkCore;

namespace AcademicLiteratureAssistant.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        public DbSet<User> Users { get; set; }
        public DbSet<Topic> Topics { get; set; }
        public DbSet<Paper> Papers { get; set; }
        public DbSet<AiAnalysisLog> AiAnalysisLogs { get; set; }
        public DbSet<PaperShare> PaperShares { get; set; }
        public DbSet<ChatFolder> ChatFolders => Set<ChatFolder>();
        public DbSet<ChatSession> ChatSessions => Set<ChatSession>();
        public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
        public DbSet<ChatShare> ChatShares => Set<ChatShare>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // 設定關聯與刪除行為
            modelBuilder.Entity<Topic>()
                .HasOne(t => t.User)
                .WithMany(u => u.Topics)
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Paper>()
                .HasOne(p => p.Topic)
                .WithMany(t => t.Papers)
                .HasForeignKey(p => p.TopicId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<AiAnalysisLog>()
                .HasOne(a => a.User)
                .WithMany(u => u.AiAnalysisLogs)
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PaperShare>()
                .HasOne(s => s.SenderUser)
                .WithMany()
                .HasForeignKey(s => s.SenderUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PaperShare>()
                .HasOne(s => s.ReceiverUser)
                .WithMany()
                .HasForeignKey(s => s.ReceiverUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PaperShare>()
                .HasOne(s => s.Paper)
                .WithMany()
                .HasForeignKey(s => s.PaperId)
                .OnDelete(DeleteBehavior.Restrict);

            // 刪除資料夾時，裡面的對話退回「未分類」，不刪除對話
            modelBuilder.Entity<ChatSession>()
                .HasOne(s => s.Folder)
                .WithMany(f => f.Sessions)
                .HasForeignKey(s => s.FolderId)
                .OnDelete(DeleteBehavior.SetNull);

            // 刪除對話時，連動刪除底下的訊息
            modelBuilder.Entity<ChatMessage>()
                .HasOne(m => m.Session)
                .WithMany(s => s.Messages)
                .HasForeignKey(m => m.SessionId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<ChatFolder>()
                .HasOne(f => f.User)
                .WithMany()
                .HasForeignKey(f => f.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ChatSession>()
                .HasOne(s => s.User)
                .WithMany()
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ChatShare>()
                .HasOne(cs => cs.SenderUser)
                .WithMany()
                .HasForeignKey(cs => cs.SenderUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ChatShare>()
                .HasOne(cs => cs.ReceiverUser)
                .WithMany()
                .HasForeignKey(cs => cs.ReceiverUserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ChatShare>()
                .HasOne(cs => cs.Session)
                .WithMany()
                .HasForeignKey(cs => cs.SessionId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<ChatFolder>()
                .HasOne(f => f.ParentFolder)
                .WithMany(f => f.SubFolders)
                .HasForeignKey(f => f.ParentFolderId)
                .OnDelete(DeleteBehavior.Restrict);
            }
    }
}