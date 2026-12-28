using AcademicLiteratureAssistant.Data;
using AcademicLiteratureAssistant.Models;
using AcademicLiteratureAssistant.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text;

namespace AcademicLiteratureAssistant.Controllers
{
    public class ChatController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly OllamaService _ollamaService;

        public ChatController(ApplicationDbContext context, OllamaService ollamaService)
        {
            _context = context;
            _ollamaService = ollamaService;
        }

        private int? CurrentUserId => HttpContext.Session.GetInt32("UserId");

        // GET: /Chat 或 /Chat/Index?sessionId=3 或 /Chat/Index?folderId=2
        public async Task<IActionResult> Index(int? sessionId, int? folderId, string? returnUrl = null)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            ViewBag.Username = HttpContext.Session.GetString("Username") ?? "使用者";
            ViewBag.ReturnUrl = string.IsNullOrWhiteSpace(returnUrl)
                ? Url.Action("Index", "Home")
                : returnUrl;

            var myPapers = await _context.Papers
                .Include(p => p.Topic)
                .Where(p => p.Topic!.UserId == CurrentUserId)
                .OrderByDescending(p => p.PublishYear)
                .ThenBy(p => p.Title)
                .ToListAsync();
            ViewBag.MyPapers = myPapers;

            var userTopics = await _context.Topics
                .Where(t => t.UserId == CurrentUserId)
                .OrderBy(t => t.TopicName)
                .ToListAsync();
            ViewBag.Topics = userTopics;

            ViewBag.AvailableYears = myPapers
                .Where(p => p.PublishYear.HasValue)
                .Select(p => p.PublishYear!.Value)
                .Distinct()
                .OrderByDescending(y => y)
                .ToList();

            ChatSession? currentSession = null;
            ChatFolder? currentFolder = null;
            var folderSessions = new List<ChatSession>();
            var missingPapers = false;

            if (sessionId.HasValue)
            {
                currentSession = await _context.ChatSessions
                    .Include(s => s.Messages.OrderBy(m => m.CreatedAt))
                    .FirstOrDefaultAsync(s => s.SessionId == sessionId && s.UserId == CurrentUserId);

                if (currentSession != null)
                {
                    var ids = ParseIds(currentSession.SelectedPaperIds);
                    var myPaperIdSet = myPapers.Select(p => p.PaperId).ToHashSet();
                    missingPapers = ids.Count == 0 || ids.Any(id => !myPaperIdSet.Contains(id));
                }
            }
            else if (folderId.HasValue)
            {
                // 撈取此使用者的所有資料夾與對話，供右側檢視與子資料夾遞迴展開使用
                var allUserFolders = await _context.ChatFolders
                    .Where(f => f.UserId == CurrentUserId)
                    .ToListAsync();
                var allUserSessions = await _context.ChatSessions
                    .Where(s => s.UserId == CurrentUserId)
                    .ToListAsync();

                currentFolder = allUserFolders.FirstOrDefault(f => f.FolderId == folderId);
                if (currentFolder != null)
                {
                    folderSessions = allUserSessions
                        .Where(s => s.FolderId == folderId)
                        .OrderByDescending(s => s.IsPinned)
                        .ThenBy(s => s.IsPinned ? s.Title : null)
                        .ThenByDescending(s => s.UpdatedAt)
                        .ToList();
                }

                ViewBag.AllUserFolders = allUserFolders;
                ViewBag.AllUserSessions = allUserSessions;
            }

            ViewBag.CurrentFolder = currentFolder;
            ViewBag.FolderSessions = folderSessions;
            ViewBag.MissingPapers = missingPapers;
            return View(currentSession);
        }

        // POST: 從 AI 抽屜直接儲存整段對話
        [HttpPost]
        public async Task<IActionResult> SaveFromDrawer([FromBody] SaveDrawerRequest req)
        {
            if (CurrentUserId == null)
                return Unauthorized(new { success = false, error = "請先登入。" });

            if (req.Messages == null || req.Messages.Count == 0)
                return BadRequest(new { success = false, error = "目前沒有可儲存的對話內容。" });

            var firstQuestion = req.Messages.FirstOrDefault(m => m.Role == "user")?.Content ?? "文獻分析對話";
            var title = await _ollamaService.GenerateTitleAsync(firstQuestion);

            var paperIds = (req.SelectedPaperIds ?? new List<int>()).Distinct().ToList();
            var papers = await _context.Papers
                .Include(p => p.Topic)
                .Where(p => paperIds.Contains(p.PaperId) && p.Topic!.UserId == CurrentUserId)
                .ToListAsync();

            var session = new ChatSession
            {
                UserId = CurrentUserId.Value,
                Title = title,
                SelectedPaperIds = string.Join(",", papers.Select(p => p.PaperId)),
                PaperTitlesSnapshot = string.Join("；", papers.Select(p => p.Title)),
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now
            };

            foreach (var msg in req.Messages)
            {
                session.Messages.Add(new ChatMessage
                {
                    Role = msg.Role == "assistant" ? "assistant" : "user",
                    Content = msg.Content,
                    CreatedAt = DateTime.Now
                });
            }

            _context.ChatSessions.Add(session);
            await _context.SaveChangesAsync();

            return Json(new { success = true, sessionId = session.SessionId, title = session.Title });
        }

        // POST: 在 AI 聊天室送出訊息（支援整合資料夾內所有對話繼續討論）
        [HttpPost]
        public async Task<IActionResult> SendMessage([FromBody] SendChatRequest req)
        {
            if (CurrentUserId == null)
                return Unauthorized(new { success = false, error = "請先登入。" });

            if (string.IsNullOrWhiteSpace(req.Message))
                return BadRequest(new { success = false, error = "請輸入問題。" });

            ChatSession? session = null;
            bool isNew = false;

            // 若開啟「整合本資料夾所有對話」，先預撈該資料夾內的所有過往對話
            var folderSessions = new List<ChatSession>();
            if (req.SummarizeFolder && req.FolderId.HasValue)
            {
                folderSessions = await _context.ChatSessions
                    .Include(s => s.Messages.OrderBy(m => m.CreatedAt))
                    .Where(s => s.UserId == CurrentUserId && s.FolderId == req.FolderId)
                    .OrderBy(s => s.CreatedAt)
                    .ToListAsync();
            }

            if (req.SessionId.HasValue)
            {
                session = await _context.ChatSessions
                    .Include(s => s.Messages.OrderBy(m => m.CreatedAt))
                    .FirstOrDefaultAsync(s => s.SessionId == req.SessionId && s.UserId == CurrentUserId);

                if (session == null)
                    return NotFound(new { success = false, error = "找不到此對話紀錄。" });

                if (req.SelectedPaperIds != null && req.SelectedPaperIds.Count > 0)
                {
                    var validPapers = await _context.Papers
                        .Include(p => p.Topic)
                        .Where(p => req.SelectedPaperIds.Contains(p.PaperId) && p.Topic!.UserId == CurrentUserId)
                        .ToListAsync();
                    if (validPapers.Count > 0)
                    {
                        session.SelectedPaperIds = string.Join(",", validPapers.Select(p => p.PaperId));
                        session.PaperTitlesSnapshot = string.Join("；", validPapers.Select(p => p.Title));
                    }
                }
            }
            else
            {
                var ids = (req.SelectedPaperIds ?? new List<int>()).Distinct().ToList();

                // 若勾選整合資料夾對話，自動併入該資料夾內所有對話引用過的論文
                if (req.SummarizeFolder && folderSessions.Count > 0)
                {
                    ids = ids
                        .Concat(folderSessions.SelectMany(s => ParseIds(s.SelectedPaperIds)))
                        .Distinct()
                        .ToList();
                }

                if (ids.Count == 0)
                    return BadRequest(new { success = false, error = "請至少選擇 1 篇要討論的論文。" });

                var validPapers = await _context.Papers
                    .Include(p => p.Topic)
                    .Where(p => ids.Contains(p.PaperId) && p.Topic!.UserId == CurrentUserId)
                    .ToListAsync();

                if (validPapers.Count == 0)
                    return BadRequest(new { success = false, error = "找不到所選的論文，請重新選擇。" });

                var title = await _ollamaService.GenerateTitleAsync(req.Message);
                session = new ChatSession
                {
                    UserId = CurrentUserId.Value,
                    Title = title,
                    FolderId = req.FolderId,
                    SelectedPaperIds = string.Join(",", validPapers.Select(p => p.PaperId)),
                    PaperTitlesSnapshot = string.Join("；", validPapers.Select(p => p.Title)),
                    CreatedAt = DateTime.Now,
                    UpdatedAt = DateTime.Now
                };
                _context.ChatSessions.Add(session);
                await _context.SaveChangesAsync();
                isNew = true;
            }

            // 撈取綁定論文作為 RAG Context
            var boundIds = ParseIds(session.SelectedPaperIds);
            if (req.SummarizeFolder && folderSessions.Count > 0)
            {
                boundIds = boundIds
                    .Concat(folderSessions.SelectMany(s => ParseIds(s.SelectedPaperIds)))
                    .Distinct()
                    .ToList();
            }

            var contextPapers = await _context.Papers
                .Include(p => p.Topic)
                .Where(p => boundIds.Contains(p.PaperId) && p.Topic!.UserId == CurrentUserId)
                .ToListAsync();

            if (contextPapers.Count == 0)
            {
                return BadRequest(new
                {
                    success = false,
                    needSelectPapers = true,
                    error = "你的文獻庫中找不到此對話引用的論文，請先重新勾選至少 1 篇論文再繼續追問。"
                });
            }

            // 組裝 Prompt
            var sb = new StringBuilder();
            sb.AppendLine("你是一位專業的學術文獻助理，請嚴格依據以下論文資料以繁體中文回答，並在論點後標註論文標題或年份：\n");
            foreach (var p in contextPapers)
            {
                sb.AppendLine($"【{p.Title} ({p.PublishYear})】作者：{p.Authors}");
                sb.AppendLine($"研究動機：{p.Motivation}\n研究方法：{p.Methodology}\n統計方法：{p.StatisticalMethods}\n研究貢獻：{p.Contribution}\n未來方向：{p.FutureWork}\n");
            }

            if (req.SummarizeFolder && folderSessions.Count > 0)
            {
                sb.AppendLine("=== 本資料夾內所有過往對話摘要脈絡 ===");
                foreach (var fs in folderSessions.Where(s => s.SessionId != session.SessionId))
                {
                    sb.AppendLine($"【對話：{fs.Title}】");
                    foreach (var m in fs.Messages.TakeLast(4))
                        sb.AppendLine($"{(m.Role == "user" ? "使用者" : "AI助理")}：{m.Content}");
                }
                sb.AppendLine();
            }

            var recentHistory = session.Messages.TakeLast(6).ToList();
            if (recentHistory.Count > 0)
            {
                sb.AppendLine("=== 先前對話脈絡 ===");
                foreach (var h in recentHistory)
                    sb.AppendLine($"{(h.Role == "user" ? "使用者" : "AI助理")}：{h.Content}");
            }
            sb.AppendLine($"\n=== 使用者最新提問 ===\n{req.Message}");

            var systemPrompt = "你是一位專業的學術文獻助理，請嚴格依據提供的論文資料以繁體中文回答，並在論點後標註論文標題或年份。";
            var aiReply = await _ollamaService.ChatAsync(systemPrompt, sb.ToString());

            _context.ChatMessages.Add(new ChatMessage
            {
                SessionId = session.SessionId,
                Role = "user",
                Content = req.Message,
                CreatedAt = DateTime.Now
            });
            _context.ChatMessages.Add(new ChatMessage
            {
                SessionId = session.SessionId,
                Role = "assistant",
                Content = aiReply,
                CreatedAt = DateTime.Now
            });
            session.UpdatedAt = DateTime.Now;
            await _context.SaveChangesAsync();

            return Json(new
            {
                success = true,
                isNew,
                sessionId = session.SessionId,
                title = session.Title,
                reply = aiReply,
                timestamp = DateTime.Now.ToString("yyyy/MM/dd HH:mm")
            });
        }

        // POST: 直接在 Sidebar 新增資料夾（不經由 Modal）
        [HttpPost]
        public async Task<IActionResult> CreateFolderInline([FromBody] CreateFolderInlineRequest req)
        {
            if (CurrentUserId == null) return Unauthorized(new { success = false });
            var name = (req.FolderName ?? "").Trim();
            if (string.IsNullOrEmpty(name)) name = "未命名資料夾";

            var folder = new ChatFolder
            {
                UserId = CurrentUserId.Value,
                ParentFolderId = req.ParentFolderId,
                FolderName = name,
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now
            };
            _context.ChatFolders.Add(folder);
            await _context.SaveChangesAsync();

            return Json(new { success = true, folderId = folder.FolderId, folderName = folder.FolderName });
        }

        // POST: 直接在 Sidebar 編輯資料夾名稱（不經由 Modal）
        [HttpPost]
        public async Task<IActionResult> RenameFolderInline([FromBody] RenameFolderInlineRequest req)
        {
            if (CurrentUserId == null) return Unauthorized(new { success = false });
            var folder = await _context.ChatFolders
                .FirstOrDefaultAsync(f => f.FolderId == req.FolderId && f.UserId == CurrentUserId);
            if (folder == null || string.IsNullOrWhiteSpace(req.NewName))
                return BadRequest(new { success = false, error = "名稱不可為空" });

            folder.FolderName = req.NewName.Trim();
            folder.UpdatedAt = DateTime.Now;
            await _context.SaveChangesAsync();
            return Json(new { success = true, folderName = folder.FolderName });
        }

        // POST: Inline 重新命名對話（不經由 Modal）
        [HttpPost]
        public async Task<IActionResult> RenameSessionInline([FromBody] RenameSessionInlineRequest req)
        {
            if (CurrentUserId == null) return Unauthorized(new { success = false });
            var session = await _context.ChatSessions
                .FirstOrDefaultAsync(s => s.SessionId == req.SessionId && s.UserId == CurrentUserId);
            if (session == null || string.IsNullOrWhiteSpace(req.NewTitle))
                return BadRequest(new { success = false, error = "名稱不可為空" });

            session.Title = req.NewTitle.Trim();
            session.UpdatedAt = DateTime.Now;
            await _context.SaveChangesAsync();
            return Json(new { success = true, title = session.Title });
        }

        // POST: 點選 Sidebar 資料夾來移動對話
        [HttpPost]
        public async Task<IActionResult> MoveSessionInline([FromBody] MoveSessionInlineRequest req)
        {
            if (CurrentUserId == null) return Unauthorized(new { success = false });
            var session = await _context.ChatSessions
                .FirstOrDefaultAsync(s => s.SessionId == req.SessionId && s.UserId == CurrentUserId);
            if (session == null) return NotFound(new { success = false });

            if (req.TargetFolderId.HasValue)
            {
                var valid = await _context.ChatFolders
                    .AnyAsync(f => f.FolderId == req.TargetFolderId && f.UserId == CurrentUserId);
                session.FolderId = valid ? req.TargetFolderId : null;
            }
            else
            {
                session.FolderId = null;
            }
            await _context.SaveChangesAsync();
            return Json(new { success = true });
        }

        // POST: 點選 Sidebar 資料夾來移動資料夾（含防呆：不能移到自己或自己的子資料夾底下）
        [HttpPost]
        public async Task<IActionResult> MoveFolderInline([FromBody] MoveFolderInlineRequest req)
        {
            if (CurrentUserId == null) return Unauthorized(new { success = false });
            var allFolders = await _context.ChatFolders.Where(f => f.UserId == CurrentUserId).ToListAsync();
            var folder = allFolders.FirstOrDefault(f => f.FolderId == req.FolderId);
            if (folder == null) return NotFound(new { success = false });

            if (req.TargetParentFolderId.HasValue)
            {
                if (req.TargetParentFolderId.Value == req.FolderId || IsDescendant(allFolders, req.FolderId, req.TargetParentFolderId.Value))
                    return BadRequest(new { success = false, error = "無法將資料夾移動到自己或自己的子資料夾底下。" });

                var exists = allFolders.Any(f => f.FolderId == req.TargetParentFolderId.Value);
                folder.ParentFolderId = exists ? req.TargetParentFolderId : null;
            }
            else
            {
                folder.ParentFolderId = null;
            }
            await _context.SaveChangesAsync();
            return Json(new { success = true });
        }

        // POST: 釘選 / 取消釘選資料夾
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleFolderPin(int folderId, int? returnSessionId, int? returnFolderId)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");
            var folder = await _context.ChatFolders
                .FirstOrDefaultAsync(f => f.FolderId == folderId && f.UserId == CurrentUserId);
            if (folder != null)
            {
                folder.IsPinned = !folder.IsPinned;
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index), new { sessionId = returnSessionId, folderId = returnFolderId });
        }

        // POST: 移動資料夾到另一個資料夾底下（表單版備援）
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MoveFolder(int folderId, int? targetParentFolderId, int? currentSessionId)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            var allFolders = await _context.ChatFolders
                .Where(f => f.UserId == CurrentUserId)
                .ToListAsync();

            var folder = allFolders.FirstOrDefault(f => f.FolderId == folderId);
            if (folder == null) return RedirectToAction(nameof(Index), new { sessionId = currentSessionId });

            if (targetParentFolderId.HasValue)
            {
                if (targetParentFolderId.Value == folderId || IsDescendant(allFolders, folderId, targetParentFolderId.Value))
                {
                    TempData["Error"] = "無法將資料夾移動到自己或自己的子資料夾底下。";
                    return RedirectToAction(nameof(Index), new { sessionId = currentSessionId });
                }
                var exists = allFolders.Any(f => f.FolderId == targetParentFolderId.Value);
                folder.ParentFolderId = exists ? targetParentFolderId : null;
            }
            else
            {
                folder.ParentFolderId = null;
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index), new { sessionId = currentSessionId });
        }

        // 輔助方法：判斷 candidateId 是否為 folderId 的子孫資料夾
        private static bool IsDescendant(List<ChatFolder> all, int rootId, int candidateId)
        {
            var children = all.Where(f => f.ParentFolderId == rootId).Select(f => f.FolderId).ToList();
            foreach (var childId in children)
            {
                if (childId == candidateId || IsDescendant(all, childId, candidateId))
                    return true;
            }
            return false;
        }

        // POST: 刪除資料夾（子資料夾與對話退回上層/未分類，不誤刪對話）
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteFolder(int folderId)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");
            var folder = await _context.ChatFolders
                .FirstOrDefaultAsync(f => f.FolderId == folderId && f.UserId == CurrentUserId);

            if (folder != null)
            {
                var subFolders = await _context.ChatFolders
                    .Where(f => f.UserId == CurrentUserId && f.ParentFolderId == folderId)
                    .ToListAsync();
                foreach (var sub in subFolders)
                    sub.ParentFolderId = folder.ParentFolderId;

                var sessions = await _context.ChatSessions
                    .Where(s => s.UserId == CurrentUserId && s.FolderId == folderId)
                    .ToListAsync();
                foreach (var s in sessions)
                    s.FolderId = folder.ParentFolderId;

                _context.ChatFolders.Remove(folder);
                await _context.SaveChangesAsync();
                TempData["Success"] = $"已刪除資料夾「{folder.FolderName}」，其中的子資料夾與對話已移回上一層。";
            }
            return RedirectToAction(nameof(Index));
        }

        // POST: 重新命名對話（表單版備援）
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RenameSession(int sessionId, string newTitle)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");
            var session = await _context.ChatSessions
                .FirstOrDefaultAsync(s => s.SessionId == sessionId && s.UserId == CurrentUserId);

            if (session != null && !string.IsNullOrWhiteSpace(newTitle))
            {
                session.Title = newTitle.Trim();
                session.UpdatedAt = DateTime.Now;
                await _context.SaveChangesAsync();
                TempData["Success"] = $"已將對話重新命名為「{session.Title}」。";
            }
            return RedirectToAction(nameof(Index), new { sessionId });
        }

        // POST: 釘選 / 取消釘選對話
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TogglePin(int sessionId, int? returnSessionId)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");
            var session = await _context.ChatSessions
                .FirstOrDefaultAsync(s => s.SessionId == sessionId && s.UserId == CurrentUserId);
            if (session != null)
            {
                session.IsPinned = !session.IsPinned;
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index), new { sessionId = returnSessionId });
        }

        // POST: 移動對話至資料夾（表單版備援）
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MoveToFolder(int sessionId, int? folderId)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");
            var session = await _context.ChatSessions
                .FirstOrDefaultAsync(s => s.SessionId == sessionId && s.UserId == CurrentUserId);
            if (session != null)
            {
                if (folderId.HasValue)
                {
                    var valid = await _context.ChatFolders
                        .AnyAsync(f => f.FolderId == folderId && f.UserId == CurrentUserId);
                    session.FolderId = valid ? folderId : null;
                }
                else
                {
                    session.FolderId = null;
                }
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index), new { sessionId });
        }

        // POST: 刪除對話
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteSession(int sessionId)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");
            var session = await _context.ChatSessions
                .FirstOrDefaultAsync(s => s.SessionId == sessionId && s.UserId == CurrentUserId);
            if (session != null)
            {
                _context.ChatSessions.Remove(session);
                await _context.SaveChangesAsync();
                TempData["Success"] = "已刪除該筆 AI 對話。";
            }
            return RedirectToAction(nameof(Index));
        }

        // POST: 檢查是否已分享（Pending 防呆）
        [HttpPost]
        public async Task<IActionResult> CheckAlreadyShared(int sessionId, string[] targetUsernames)
        {
            if (CurrentUserId == null || targetUsernames == null || targetUsernames.Length == 0)
                return Json(Array.Empty<object>());

            var existing = await _context.ChatShares
                .Include(cs => cs.ReceiverUser)
                .Include(cs => cs.Session)
                .Where(cs => cs.SenderUserId == CurrentUserId
                          && cs.SessionId == sessionId
                          && targetUsernames.Contains(cs.ReceiverUser!.Username)
                          && cs.Status == "Pending")
                .Select(cs => new
                {
                    chatTitle = cs.Session!.Title,
                    receiverName = cs.ReceiverUser!.Username
                })
                .ToListAsync();

            return Json(existing);
        }

        // POST: 分享 AI 對話給其他帳號
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendShare(int sessionId, string[] targetUsernames)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            // 記住分享前的原本頁面（若無則退回 /Chat/Index）
            var referer = Request.Headers["Referer"].ToString();
            var fallbackUrl = Url.Action(nameof(Index), "Chat")!;
            var returnUrl = (!string.IsNullOrWhiteSpace(referer) && Uri.TryCreate(referer, UriKind.Absolute, out var uri)
                             && string.Equals(uri.Host, Request.Host.Host, StringComparison.OrdinalIgnoreCase))
                ? uri.PathAndQuery
                : fallbackUrl;

            targetUsernames = targetUsernames?.Where(u => !string.IsNullOrWhiteSpace(u))
                .Select(u => u.Trim()).Distinct().ToArray() ?? Array.Empty<string>();

            var session = await _context.ChatSessions
                .FirstOrDefaultAsync(s => s.SessionId == sessionId && s.UserId == CurrentUserId);

            if (session == null || targetUsernames.Length == 0)
            {
                TempData["Error"] = "請選擇有效的對話與分享對象。";
                return LocalRedirect(returnUrl); // ★ 留在原本頁面
            }

            var receivers = await _context.Users
                .Where(u => targetUsernames.Contains(u.Username) && u.UserId != CurrentUserId)
                .ToListAsync();

            int createdCount = 0;
            var skipped = new List<string>();

            foreach (var r in receivers)
            {
                var exists = await _context.ChatShares.AnyAsync(cs =>
                    cs.SenderUserId == CurrentUserId &&
                    cs.ReceiverUserId == r.UserId &&
                    cs.SessionId == sessionId &&
                    cs.Status == "Pending");

                if (exists)
                {
                    skipped.Add($"• 《{session.Title}》→ {r.Username}（已在對方收件夾中）");
                    continue;
                }

                _context.ChatShares.Add(new ChatShare
                {
                    SenderUserId = CurrentUserId.Value,
                    ReceiverUserId = r.UserId,
                    SessionId = sessionId,
                    Status = "Pending",
                    CreatedAt = DateTime.Now
                });
                createdCount++;
            }

            if (createdCount > 0) await _context.SaveChangesAsync();

            if (skipped.Count > 0)
                TempData["Error"] = $"已分享 {createdCount} 筆，以下對話無法重複分享：\n{string.Join("\n", skipped)}";
            else
                TempData["Success"] = $"已成功將對話「{session.Title}」分享給 {string.Join("、", receivers.Select(r => r.Username))}！";

            return LocalRedirect(returnUrl); // 留在原本頁面
        }

        // POST: 在收件夾接收 AI 對話（含 SourceSessionId 重複防呆）
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AcceptShare(int chatShareId, int? targetFolderId, bool forceAccept = false)
        {
            if (CurrentUserId == null)
                return Json(new { success = false, redirect = Url.Action("Login", "Account") });

            var share = await _context.ChatShares
                .Include(cs => cs.Session)
                .ThenInclude(s => s!.Messages)
                .FirstOrDefaultAsync(cs => cs.ChatShareId == chatShareId
                                        && cs.ReceiverUserId == CurrentUserId
                                        && cs.Status == "Pending");

            if (share?.Session == null)
                return Json(new { success = false, error = "找不到此分享紀錄。" });

            if (!forceAccept)
            {
                var dup = await _context.ChatSessions
                    .Include(s => s.Folder)
                    .FirstOrDefaultAsync(s => s.UserId == CurrentUserId
                                           && s.SourceSessionId == share.Session.SessionId);
                if (dup != null)
                {
                    return Json(new
                    {
                        success = false,
                        duplicate = true,
                        existingTitle = dup.Title,
                        existingFolder = dup.Folder?.FolderName ?? "近期對話",
                        reason = "先前已接收過相同的原始對話"
                    });
                }
            }

            var copied = new ChatSession
            {
                UserId = CurrentUserId.Value,
                FolderId = targetFolderId,
                Title = share.Session.Title,
                SelectedPaperIds = share.Session.SelectedPaperIds,
                PaperTitlesSnapshot = share.Session.PaperTitlesSnapshot,
                SourceSessionId = share.Session.SessionId,
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now
            };

            foreach (var m in share.Session.Messages.OrderBy(x => x.CreatedAt))
            {
                copied.Messages.Add(new ChatMessage
                {
                    Role = m.Role,
                    Content = m.Content,
                    CreatedAt = m.CreatedAt
                });
            }

            _context.ChatSessions.Add(copied);
            share.Status = "Accepted";
            await _context.SaveChangesAsync();

            return Json(new { success = true, newSessionId = copied.SessionId });
        }

        // POST: 拒收 AI 對話分享
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectShare(int chatShareId)
        {
            if (CurrentUserId == null)
                return Json(new { success = false, redirect = Url.Action("Login", "Account") });

            var share = await _context.ChatShares
                .FirstOrDefaultAsync(cs => cs.ChatShareId == chatShareId
                                        && cs.ReceiverUserId == CurrentUserId
                                        && cs.Status == "Pending");
            if (share != null)
            {
                share.Status = "Rejected";
                await _context.SaveChangesAsync();
            }
            return Json(new { success = true });
        }

        private static List<int> ParseIds(string? csv) =>
            string.IsNullOrWhiteSpace(csv)
                ? new List<int>()
                : csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                     .Select(s => int.TryParse(s, out var id) ? id : 0)
                     .Where(id => id > 0)
                     .Distinct()
                     .ToList();

        // GET: /Chat/Inbox（AI 對話分享收件夾）
        public async Task<IActionResult> Inbox()
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            var pendingShares = await _context.ChatShares
                .Include(cs => cs.SenderUser)
                .Include(cs => cs.Session)
                    .ThenInclude(s => s!.Messages)
                .Where(cs => cs.ReceiverUserId == CurrentUserId && cs.Status == "Pending")
                .OrderByDescending(cs => cs.CreatedAt)
                .ToListAsync();

            var myFolders = await _context.ChatFolders
                .Where(f => f.UserId == CurrentUserId)
                .OrderByDescending(f => f.IsPinned)
                .ThenBy(f => f.IsPinned ? f.FolderName : null)
                .ThenByDescending(f => f.UpdatedAt)
                .ToListAsync();

            ViewBag.MyFolders = myFolders;
            return View(pendingShares);
        }

        // GET: /Chat/GetSharePreview?chatShareId=1（預覽單筆分享對話的完整訊息）
        [HttpGet]
        public async Task<IActionResult> GetSharePreview(int chatShareId)
        {
            if (CurrentUserId == null)
                return Unauthorized(new { success = false, redirect = Url.Action("Login", "Account") });

            var share = await _context.ChatShares
                .Include(cs => cs.SenderUser)
                .Include(cs => cs.Session)
                    .ThenInclude(s => s!.Messages)
                .FirstOrDefaultAsync(cs => cs.ChatShareId == chatShareId
                                        && cs.ReceiverUserId == CurrentUserId
                                        && cs.Status == "Pending");

            if (share?.Session == null)
                return NotFound(new { success = false, error = "找不到此分享紀錄或已處理完成。" });

            return Json(new
            {
                success = true,
                chatShareId = share.ChatShareId,
                title = share.Session.Title,
                senderName = share.SenderUser?.Username ?? "未知使用者",
                papers = share.Session.PaperTitlesSnapshot ?? "",
                createdAt = share.CreatedAt.ToString("yyyy/MM/dd HH:mm"),
                messages = share.Session.Messages
                    .OrderBy(m => m.CreatedAt)
                    .Select(m => new
                    {
                        role = m.Role,
                        content = m.Content,
                        time = m.CreatedAt.ToString("HH:mm")
                    })
                    .ToList()
            });
        }

        // POST: /Chat/CreateFolderQuick（在接收 Modal 內當下快速新增資料夾）
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateFolderQuick(string folderName, int? parentFolderId)
        {
            if (CurrentUserId == null)
                return Json(new { success = false, redirect = Url.Action("Login", "Account") });

            var name = (folderName ?? "").Trim();
            if (string.IsNullOrEmpty(name))
                return Json(new { success = false, error = "請輸入資料夾名稱。" });

            var existing = await _context.ChatFolders
                .FirstOrDefaultAsync(f => f.UserId == CurrentUserId && f.FolderName.ToLower() == name.ToLower());
            if (existing != null)
                return Json(new { success = true, existed = true, folderId = existing.FolderId, folderName = existing.FolderName });

            var folder = new ChatFolder
            {
                UserId = CurrentUserId.Value,
                ParentFolderId = parentFolderId,
                FolderName = name,
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now
            };
            _context.ChatFolders.Add(folder);
            await _context.SaveChangesAsync();

            return Json(new { success = true, existed = false, folderId = folder.FolderId, folderName = folder.FolderName });
        }

        // POST: /Chat/BatchRejectShares（批次拒收 AI 對話分享）
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BatchRejectShares(int[] chatShareIds)
        {
            if (CurrentUserId == null)
                return Json(new { success = false, redirect = Url.Action("Login", "Account") });

            if (chatShareIds == null || chatShareIds.Length == 0)
                return Json(new { success = false, error = "請至少選擇一筆要拒收的對話。" });

            var shares = await _context.ChatShares
                .Where(cs => chatShareIds.Contains(cs.ChatShareId)
                          && cs.ReceiverUserId == CurrentUserId
                          && cs.Status == "Pending")
                .ToListAsync();

            foreach (var s in shares)
                s.Status = "Rejected";

            await _context.SaveChangesAsync();
            return Json(new { success = true, count = shares.Count });
        }
    }

    public class DrawerMessageDto
    {
        public string Role { get; set; } = "user";
        public string Content { get; set; } = string.Empty;
    }

    public class SaveDrawerRequest
    {
        public List<int> SelectedPaperIds { get; set; } = new();
        public List<DrawerMessageDto> Messages { get; set; } = new();
    }

    public class SendChatRequest
    {
        public int? SessionId { get; set; }
        public int? FolderId { get; set; }
        public bool SummarizeFolder { get; set; } = false;
        public List<int> SelectedPaperIds { get; set; } = new();
        public string Message { get; set; } = string.Empty;
    }

    public class CreateFolderInlineRequest
    {
        public string FolderName { get; set; } = string.Empty;
        public int? ParentFolderId { get; set; }
    }

    public class RenameFolderInlineRequest
    {
        public int FolderId { get; set; }
        public string NewName { get; set; } = string.Empty;
    }

    public class RenameSessionInlineRequest
    {
        public int SessionId { get; set; }
        public string NewTitle { get; set; } = string.Empty;
    }

    public class MoveSessionInlineRequest
    {
        public int SessionId { get; set; }
        public int? TargetFolderId { get; set; }
    }

    public class MoveFolderInlineRequest
    {
        public int FolderId { get; set; }
        public int? TargetParentFolderId { get; set; }
    }
}