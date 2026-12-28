using System.Text;
using AcademicLiteratureAssistant.Data;
using AcademicLiteratureAssistant.Models;
using AcademicLiteratureAssistant.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AcademicLiteratureAssistant.Controllers
{
    public class AiAssistantRequest
    {
        public List<int> SelectedIds { get; set; } = new();
        public string? ActionType { get; set; } // "未來方向彙整" 或 "勾選問答"
        public string? Question { get; set; }
    }

    public class AiAssistantController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly OllamaService _ollamaService;

        public AiAssistantController(ApplicationDbContext context, OllamaService ollamaService)
        {
            _context = context;
            _ollamaService = ollamaService;
        }

        [HttpPost]
        public async Task<IActionResult> Analyze([FromBody] AiAssistantRequest req)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null)
                return Unauthorized(new { error = "請先登入系統。" });

            if (req.SelectedIds == null || req.SelectedIds.Count == 0)
                return BadRequest(new { error = "請先在上方表格勾選至少一篇論文。" });

            var papers = await _context.Papers
                .Include(p => p.Topic)
                .Where(p => req.SelectedIds.Contains(p.PaperId) && p.Topic!.UserId == userId.Value)
                .ToListAsync();

            if (papers.Count == 0)
                return BadRequest(new { error = "找不到所選論文。" });

            // 將勾選論文的 10 個結構化欄位組裝成 Context
            var contextBuilder = new StringBuilder();
            foreach (var p in papers)
            {
                contextBuilder.AppendLine($"=== 論文標題：{p.Title} ({p.PublishYear}) ===");
                contextBuilder.AppendLine($"作者：{p.Authors}");
                contextBuilder.AppendLine($"歸屬主題：{p.Topic?.TopicName} / 子主題：{p.ExtractedTopic}");
                contextBuilder.AppendLine($"研究動機：{p.Motivation}");
                contextBuilder.AppendLine($"研究方法：{p.Methodology}");
                contextBuilder.AppendLine($"量表：{p.Scales}");
                contextBuilder.AppendLine($"統計方法：{p.StatisticalMethods}");
                contextBuilder.AppendLine($"改進或貢獻：{p.Contribution}");
                contextBuilder.AppendLine($"未來研究方向：{p.FutureWork}");
                contextBuilder.AppendLine();
            }

            var isSynthesis = req.ActionType == "未來方向彙整";
            var actionType = isSynthesis ? "未來方向彙整" : "勾選問答";
            var question = isSynthesis
                ? "請根據這些論文歸納尚未解決的研究缺口（Research Gaps），並提出 2～3 個具體可行的未來新論文題目與研究設計建議。"
                : (req.Question?.Trim() ?? "");

            if (!isSynthesis && string.IsNullOrWhiteSpace(question))
                return BadRequest(new { error = "請輸入想詢問的問題。" });

            var systemPrompt = """
                你是一位嚴謹的學術研究綜述助理。請完全根據以下提供的【所選論文結構化資料】使用繁體中文回答。
                【語言強制規定】
                1. 所有輸出必須嚴格使用「臺灣繁體中文（正體中文）」與臺灣學術慣用語（例如：資料、資訊、模型、變數、品質、預設、軟體）。
                2. 嚴禁出現任何簡體中文字元（例如：数据、信息、变量、质量、默认、软件、研究方向汇总）。
                若資料中未提及相關資訊，請明確說明「所選文獻中未提及此資訊」，切勿自行編造。
                引用論點時，請在後方標註 [論文標題, 年份]。
                """;

            var userPrompt = $"""
                【所選論文結構化資料】
                {contextBuilder}

                【使用者任務／問題】
                {question}

                （請務必全程使用臺灣繁體中文作答，不要夾雜簡體字。）
                """;

            var aiResponse = await _ollamaService.ChatAsync(systemPrompt, userPrompt);

            // 寫入 AiAnalysisLogs 資料表
            var log = new AiAnalysisLog
            {
                UserId = userId.Value,
                ActionType = actionType,
                SelectedPaperIds = string.Join(",", papers.Select(p => p.PaperId)),
                PromptQuestion = question,
                AiResponse = aiResponse,
                CreatedAt = DateTime.Now
            };
            _context.AiAnalysisLogs.Add(log);
            await _context.SaveChangesAsync();

            return Json(new
            {
                success = true,
                actionType,
                paperCount = papers.Count,
                response = aiResponse
            });
        }
    }
}