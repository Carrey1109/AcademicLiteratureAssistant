using AcademicLiteratureAssistant.Data;
using AcademicLiteratureAssistant.Models;
using AcademicLiteratureAssistant.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace AcademicLiteratureAssistant.Controllers
{
    public class PaperController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly OllamaService _ollamaService;
        private readonly PdfService _pdfService;

        public PaperController(
            ApplicationDbContext context,
            OllamaService ollamaService,
            PdfService pdfService)
        {
            _context = context;
            _ollamaService = ollamaService;
            _pdfService = pdfService;
        }

        private int? CurrentUserId => HttpContext.Session.GetInt32("UserId");

        // 列表頁 + 多條件複合搜尋
        // 列表頁 + 多條件複合搜尋
        public async Task<IActionResult> Index(int? topicId, int[]? publishYears, string? keyword, string? author, string? sortBy = null)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            // 1. 從 Cookie 讀取使用者在 Settings 設定的預設排序（與 AccountController.Settings 一致）
            string userDefaultSort = Request.Cookies[$"defaultPaperSort_{CurrentUserId}"] ?? "created_desc";
            string sortCookieKey = $"paperSortBy_{CurrentUserId}";

            // 有傳入 sortBy 就更新 Cookie；沒傳入就讀取上次記住的排序，都沒有才套用 Settings 的預設排序
            if (!string.IsNullOrWhiteSpace(sortBy))
            {
                Response.Cookies.Append(sortCookieKey, sortBy, new CookieOptions
                {
                    Expires = DateTimeOffset.UtcNow.AddDays(30),
                    HttpOnly = false,
                    IsEssential = true
                });
            }
            else
            {
                sortBy = Request.Cookies[sortCookieKey] ?? userDefaultSort;
            }

            // 2. 下拉選單資料（僅載入目前使用者的主題）
            var userTopics = await _context.Topics
                .Where(t => t.UserId == CurrentUserId)
                .OrderBy(t => t.TopicName)
                .ToListAsync();
            ViewBag.Topics = new SelectList(userTopics, "TopicId", "TopicName", topicId);

            // 3. 取得目前使用者所有論文中「實際存在的年份」（新→舊排序，去除重複）
            var availableYears = await _context.Papers
                .Where(p => p.Topic!.UserId == CurrentUserId)
                .Select(p => (int?)p.PublishYear)
                .Where(y => y.HasValue)
                .Select(y => y!.Value)
                .Distinct()
                .OrderByDescending(y => y)
                .ToListAsync();

            var selectedYears = publishYears?.ToList() ?? new List<int>();
            ViewBag.AvailableYears = availableYears;
            ViewBag.SelectedYears = selectedYears;

            // 保留其他搜尋與排序條件回填畫面
            ViewBag.TopicId = topicId;
            ViewBag.Keyword = keyword;
            ViewBag.Author = author;
            ViewBag.SortBy = sortBy;
            ViewBag.DefaultPaperSort = userDefaultSort;

            // 4. 建立 IQueryable 延遲查詢（只撈取該使用者的論文）
            IQueryable<Paper> query = _context.Papers
                .Include(p => p.Topic)
                .Where(p => p.Topic!.UserId == CurrentUserId);

            if (topicId.HasValue)
                query = query.Where(p => p.TopicId == topicId.Value);

            // 多選年份篩選
            if (selectedYears.Any())
                query = query.Where(p => p.PublishYear.HasValue && selectedYears.Contains(p.PublishYear.Value));

            if (!string.IsNullOrWhiteSpace(author))
                query = query.Where(p => p.Authors != null && p.Authors.Contains(author));

            if (!string.IsNullOrWhiteSpace(keyword))
                query = query.Where(p => p.Title.Contains(keyword)
                                      || (p.Motivation != null && p.Motivation.Contains(keyword))
                                      || (p.Contribution != null && p.Contribution.Contains(keyword)));

            // 5. 動態套用排序條件（含 title_desc）
            query = sortBy switch
            {
                "created_asc" => query.OrderBy(p => p.PaperId),
                "year_desc" => query.OrderByDescending(p => p.PublishYear).ThenBy(p => p.Title),
                "year_asc" => query.OrderBy(p => p.PublishYear).ThenBy(p => p.Title),
                "title_asc" => query.OrderBy(p => p.Title),
                "title_desc" => query.OrderByDescending(p => p.Title),
                "topic_asc" => query.OrderBy(p => p.Topic!.TopicName).ThenBy(p => p.Title),
                _ => query.OrderByDescending(p => p.PaperId)
            };

            var papers = await query.ToListAsync();
            return View(papers);
        }

        // 手動新增文獻 (GET)
        public async Task<IActionResult> Create()
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            var userTopics = await _context.Topics.Where(t => t.UserId == CurrentUserId).ToListAsync();
            ViewBag.Topics = new SelectList(userTopics, "TopicId", "TopicName");
            return View();
        }

        // 手動新增文獻 (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Paper paper)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            if (paper.PublishYear.HasValue && paper.PublishYear.Value > DateTime.Now.Year)
            {
                ModelState.AddModelError("PublishYear", $"出版年份不可大於目前年份 ({DateTime.Now.Year})");
            }

            if (ModelState.IsValid)
            {
                _context.Papers.Add(paper);
                await _context.SaveChangesAsync();
                TempData["Success"] = "新增文獻成功。";
                return RedirectToAction(nameof(Index));
            }

            var userTopics = await _context.Topics.Where(t => t.UserId == CurrentUserId).ToListAsync();
            ViewBag.Topics = new SelectList(userTopics, "TopicId", "TopicName", paper.TopicId);
            return View(paper);
        }

        // 編輯文獻 (GET)
        public async Task<IActionResult> Edit(int id)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            var paper = await _context.Papers
                .Include(p => p.Topic)
                .FirstOrDefaultAsync(p => p.PaperId == id && p.Topic!.UserId == CurrentUserId);

            if (paper == null) return NotFound();

            var userTopics = await _context.Topics
                .Where(t => t.UserId == CurrentUserId)
                .ToListAsync();
            ViewBag.Topics = new SelectList(userTopics, "TopicId", "TopicName", paper.TopicId);

            return View(paper);
        }

        // 編輯文獻 (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Paper paper)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");
            if (id != paper.PaperId) return NotFound();

            var existing = await _context.Papers
                .Include(p => p.Topic)
                .FirstOrDefaultAsync(p => p.PaperId == id && p.Topic!.UserId == CurrentUserId);

            if (existing == null) return NotFound();

            var topicBelongsToUser = await _context.Topics
                .AnyAsync(t => t.TopicId == paper.TopicId && t.UserId == CurrentUserId);
            if (!topicBelongsToUser)
            {
                ModelState.AddModelError("TopicId", "所選主題無效。");
            }

            if (ModelState.IsValid)
            {
                existing.TopicId = paper.TopicId;
                existing.PublishYear = paper.PublishYear;
                existing.Title = paper.Title;
                existing.Authors = paper.Authors;
                existing.ExtractedTopic = paper.ExtractedTopic;
                existing.Motivation = paper.Motivation;
                existing.Methodology = paper.Methodology;
                existing.Scales = paper.Scales;
                existing.StatisticalMethods = paper.StatisticalMethods;
                existing.Contribution = paper.Contribution;
                existing.FutureWork = paper.FutureWork;

                if (!string.IsNullOrEmpty(paper.RawText))
                {
                    existing.RawText = paper.RawText;
                }

                await _context.SaveChangesAsync();
                TempData["Success"] = "編輯文獻成功。";
                return RedirectToAction(nameof(Index));
            }

            var userTopics = await _context.Topics
                .Where(t => t.UserId == CurrentUserId)
                .ToListAsync();
            ViewBag.Topics = new SelectList(userTopics, "TopicId", "TopicName", paper.TopicId);
            return View(paper);
        }

        // 刪除文獻
        public async Task<IActionResult> Delete(int id)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            var paper = await _context.Papers
                .Include(p => p.Topic)
                .FirstOrDefaultAsync(p => p.PaperId == id && p.Topic!.UserId == CurrentUserId);

            if (paper != null)
            {
                _context.Papers.Remove(paper);
                await _context.SaveChangesAsync();
                TempData["Error"] = "有 1 筆文獻已經被刪除。";
            }
            return RedirectToAction(nameof(Index));
        }

        // 批次刪除勾選的文獻 (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteMultiple(int[] selectedIds)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            if (selectedIds != null && selectedIds.Length > 0)
            {
                var papers = await _context.Papers
                    .Include(p => p.Topic)
                    .Where(p => selectedIds.Contains(p.PaperId) && p.Topic!.UserId == CurrentUserId)
                    .ToListAsync();

                if (papers.Count > 0)
                {
                    var paperIds = papers.Select(p => p.PaperId).ToList();

                    // 先刪除 PaperShares 中引用這些論文的紀錄，避免 FK Restrict 衝突
                    var relatedShares = await _context.PaperShares
                        .Where(s => paperIds.Contains(s.PaperId))
                        .ToListAsync();

                    if (relatedShares.Count > 0)
                    {
                        _context.PaperShares.RemoveRange(relatedShares);
                    }

                    _context.Papers.RemoveRange(papers);
                    await _context.SaveChangesAsync();
                    TempData["Error"] = $"有 {papers.Count} 筆文獻已經被刪除。";
                }
            }

            return RedirectToAction(nameof(Index));
        }

        // POST: /Paper/ExtractByAi
        [HttpPost]
        public async Task<IActionResult> ExtractByAi(IFormFile? pdfFile, string? rawText)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null)
                return Unauthorized(new { error = "請先登入系統。" });

            var parts = new List<string>();

            // 1. 擷取 PDF 文字（若有上傳）
            if (pdfFile != null && pdfFile.Length > 0)
            {
                var pdfText = _pdfService.ExtractText(pdfFile)?.Trim();
                if (!string.IsNullOrWhiteSpace(pdfText))
                {
                    parts.Add($"【PDF 擷取內容】\n{pdfText}");
                }
            }

            // 2. 加入手動貼上的文字（若有填寫）
            if (!string.IsNullOrWhiteSpace(rawText))
            {
                parts.Add($"【補充摘要／重點段落】\n{rawText.Trim()}");
            }

            // 合併兩者作為 AI 分析來源
            var combinedText = string.Join("\n\n", parts);

            if (string.IsNullOrWhiteSpace(combinedText))
                return BadRequest(new { error = "請上傳 PDF 檔案或貼上論文文本（可擇一或同時提供）。" });

            var topics = await _context.Topics
                .Where(t => t.UserId == userId.Value)
                .ToListAsync();

            var extracted = await _ollamaService.ExtractPaperAsync(combinedText, topics);

            return Json(new
            {
                success = true,
                data = extracted,
                rawText = combinedText
            });
        }
    }
}