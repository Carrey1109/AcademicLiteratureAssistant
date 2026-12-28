using AcademicLiteratureAssistant.Data;
using AcademicLiteratureAssistant.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AcademicLiteratureAssistant.Controllers
{
    public class TopicController : Controller
    {
        private readonly ApplicationDbContext _context;

        public TopicController(ApplicationDbContext context)
        {
            _context = context;
        }

        private int? CurrentUserId => HttpContext.Session.GetInt32("UserId");

        // 列表頁：只顯示目前登入者的主題（含關聯論文）
        public async Task<IActionResult> Index(string? keyword, string? searchBy = "name", string? sortBy = null)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            // 1. 讀取使用者在 Settings 設定的預設主題排序（與 AccountController.Settings 一致）
            string userDefaultSort = Request.Cookies[$"defaultTopicSort_{CurrentUserId}"] ?? "name_asc";
            string sortCookieKey = $"topicSortBy_{CurrentUserId}";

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

            ViewBag.Keyword = keyword;
            ViewBag.SearchBy = searchBy;
            ViewBag.SortBy = sortBy;
            ViewBag.DefaultTopicSort = userDefaultSort; // 2. 傳給 View 動態標註「預設」徽章

            IQueryable<Topic> query = _context.Topics
                .Include(t => t.Papers)
                .Where(t => t.UserId == CurrentUserId);

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                string trimmedKeyword = keyword.Trim();

                query = searchBy switch
                {
                    "definition" => query.Where(t => t.CustomDefinition != null && t.CustomDefinition.Contains(trimmedKeyword)),
                    _ => query.Where(t => t.TopicName.Contains(trimmedKeyword))
                };
            }

            // 3. 補齊與 Settings.cshtml 一致的排序選項（相容原本的 title_asc）
            query = sortBy switch
            {
                "name_desc" => query.OrderByDescending(t => t.TopicName),
                "count_desc" => query.OrderByDescending(t => t.Papers.Count).ThenBy(t => t.TopicName),
                "count_asc" => query.OrderBy(t => t.Papers.Count).ThenBy(t => t.TopicName),
                "created_desc" => query.OrderByDescending(t => t.TopicId),
                "created_asc" => query.OrderBy(t => t.TopicId),
                "title_asc" or "name_asc" => query.OrderBy(t => t.TopicName),
                _ => query.OrderBy(t => t.TopicName)
            };

            var topics = await query.ToListAsync();
            return View(topics);
        }

        // 新增 (GET)
        public IActionResult Create()
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");
            return View();
        }

        // 新增 (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Topic topic)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            topic.UserId = CurrentUserId.Value;
            ModelState.Remove("UserId"); // 排除表單未傳入的驗證

            if (ModelState.IsValid)
            {
                _context.Topics.Add(topic);
                await _context.SaveChangesAsync();
                TempData["Success"] = "新增主題成功。";
                return RedirectToAction(nameof(Index));
            }
            return View(topic);
        }

        // 編輯 (GET)
        public async Task<IActionResult> Edit(int id)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            var topic = await _context.Topics.FirstOrDefaultAsync(t => t.TopicId == id && t.UserId == CurrentUserId);
            if (topic == null) return NotFound();
            return View(topic);
        }

        // 編輯 (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Topic topic)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");
            if (id != topic.TopicId) return NotFound();

            var existing = await _context.Topics.FirstOrDefaultAsync(t => t.TopicId == id && t.UserId == CurrentUserId);
            if (existing == null) return NotFound();

            ModelState.Remove("UserId"); // 排除表單未傳入的驗證
            if (ModelState.IsValid)
            {
                existing.TopicName = topic.TopicName;
                existing.CustomDefinition = topic.CustomDefinition;

                await _context.SaveChangesAsync();
                TempData["Success"] = "編輯主題成功。";
                return RedirectToAction(nameof(Index));
            }

            return View(topic);
        }

        // 批次刪除勾選的主題及其底下所有論文 (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteMultiple(int[] selectedTopicIds)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            if (selectedTopicIds != null && selectedTopicIds.Length > 0)
            {
                var topics = await _context.Topics
                    .Include(t => t.Papers)
                    .Where(t => selectedTopicIds.Contains(t.TopicId) && t.UserId == CurrentUserId)
                    .ToListAsync();

                if (topics.Count > 0)
                {
                    var papers = topics.SelectMany(t => t.Papers).ToList();
                    var paperIds = papers.Select(p => p.PaperId).ToList();

                    // 1. 先移除 PaperShares 紀錄，避免 FK Restrict 衝突
                    if (paperIds.Count > 0)
                    {
                        var relatedShares = await _context.PaperShares
                            .Where(s => paperIds.Contains(s.PaperId))
                            .ToListAsync();

                        if (relatedShares.Count > 0)
                        {
                            _context.PaperShares.RemoveRange(relatedShares);
                        }

                        // 2. 移除這些主題底下的所有論文
                        _context.Papers.RemoveRange(papers);
                    }

                    // 3. 移除主題本身
                    _context.Topics.RemoveRange(topics);
                    await _context.SaveChangesAsync();

                    TempData["Error"] = $"有 {topics.Count} 個主題已經被刪除（共移除 {papers.Count} 篇文獻）。";
                }
            }

            return RedirectToAction(nameof(Index));
        }
    }
}