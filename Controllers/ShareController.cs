using AcademicLiteratureAssistant.Data;
using AcademicLiteratureAssistant.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace AcademicLiteratureAssistant.Controllers
{
    public class ShareController : Controller
    {
        private readonly ApplicationDbContext _context;

        public ShareController(ApplicationDbContext context)
        {
            _context = context;
        }

        private int? CurrentUserId => HttpContext.Session.GetInt32("UserId");

        // 0. AJAX API：搜尋資料庫中的其他帳號（供分享 Modal 使用）
        [HttpGet]
        public async Task<IActionResult> SearchUsers(string? keyword)
        {
            if (CurrentUserId == null) return Unauthorized();

            var trimmed = (keyword ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed))
                return Json(Array.Empty<object>());

            var users = await _context.Users
                .Where(u => u.UserId != CurrentUserId
                         && (u.Username.Contains(trimmed) || (u.Email != null && u.Email.Contains(trimmed))))
                .OrderBy(u => u.Username)
                .Select(u => new
                {
                    userId = u.UserId,
                    username = u.Username,
                    email = u.Email
                })
                .Take(20)
                .ToListAsync();

            return Json(users);
        }

        // 1. 送出分享請求 (POST) — 僅阻擋目前仍在對方收件夾中 (Pending) 的重複分享
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendShare(int[] selectedPaperIds, string[] targetUsernames)
        {
            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

            if (CurrentUserId == null)
            {
                return isAjax
                    ? Json(new { success = false, redirect = Url.Action("Login", "Account") })
                    : RedirectToAction("Login", "Account");
            }

            var cleanPaperIds = selectedPaperIds?.Distinct().ToArray() ?? Array.Empty<int>();
            var cleanUsernames = targetUsernames?
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Select(u => u.Trim())
                .Distinct()
                .ToArray() ?? Array.Empty<string>();

            if (cleanPaperIds.Length == 0 || cleanUsernames.Length == 0)
            {
                const string msg = "請至少勾選一篇論文與一位分享對象。";
                if (isAjax) return Json(new { success = false, errorTitle = msg, errorItems = Array.Empty<string>() });

                TempData["Error"] = msg;
                return RedirectToAction("Index", "Paper");
            }

            // 確認論文屬於目前登入者（一併撈取標題方便提示訊息使用，並去除重複）
            var validPapers = await _context.Papers
                .Include(p => p.Topic)
                .Where(p => cleanPaperIds.Contains(p.PaperId) && p.Topic!.UserId == CurrentUserId)
                .Select(p => new { p.PaperId, p.Title })
                .Distinct()
                .ToListAsync();

            // 找出所有存在的目標帳號（排除自己，並去除重複）
            var receivers = await _context.Users
                .Where(u => cleanUsernames.Contains(u.Username) && u.UserId != CurrentUserId)
                .Distinct()
                .ToListAsync();

            if (validPapers.Count == 0 || receivers.Count == 0)
            {
                const string msg = "找不到有效的論文或分享對象。";
                if (isAjax) return Json(new { success = false, errorTitle = msg, errorItems = Array.Empty<string>() });

                TempData["Error"] = msg;
                return RedirectToAction("Index", "Paper");
            }

            int createdCount = 0;
            var skippedMessages = new List<string>();

            foreach (var paper in validPapers)
            {
                foreach (var receiver in receivers)
                {
                    var existingShare = await _context.PaperShares
                        .FirstOrDefaultAsync(s =>
                            s.SenderUserId == CurrentUserId &&
                            s.ReceiverUserId == receiver.UserId &&
                            s.PaperId == paper.PaperId &&
                            s.Status == "Pending");

                    if (existingShare != null)
                    {
                        skippedMessages.Add($"《{paper.Title}》→ {receiver.Username}（已在對方收件夾中）");
                        continue;
                    }

                    _context.PaperShares.Add(new PaperShare
                    {
                        SenderUserId = CurrentUserId.Value,
                        ReceiverUserId = receiver.UserId,
                        PaperId = paper.PaperId,
                        Status = "Pending",
                        CreatedAt = DateTime.Now
                    });
                    createdCount++;
                }
            }

            string? successMessage = null;
            if (createdCount > 0)
            {
                await _context.SaveChangesAsync();
                successMessage = $"已成功發送 {createdCount} 筆分享通知！";
            }

            string? errorTitle = null;
            if (skippedMessages.Count > 0)
            {
                errorTitle = createdCount == 0
                    ? "未發送任何分享，以下項目已在對方收件夾中："
                    : "以下項目已在對方收件夾中，系統已自動略過：";
            }

            // AJAX 請求：回傳 JSON，留在原頁面顯示懸浮提示
            if (isAjax)
            {
                return Json(new
                {
                    success = createdCount > 0,
                    successMessage,
                    errorTitle,
                    errorItems = skippedMessages
                });
            }

            // 一般表單 POST（Paper/Index）：維持原本的 TempData + 導向
            if (successMessage != null) TempData["Success"] = successMessage;
            if (errorTitle != null) TempData["Error"] = $"{errorTitle}\n{string.Join("\n", skippedMessages)}";

            return RedirectToAction("Index", "Paper");
        }

        // 2. AJAX API：送出前檢查勾選的論文是否仍在目標帳號的收件夾中 (Pending)
        [HttpPost]
        public async Task<IActionResult> CheckAlreadyShared(int[] selectedPaperIds, string[] targetUsernames)
        {
            if (CurrentUserId == null) return Unauthorized();

            var cleanPaperIds = selectedPaperIds?.Distinct().ToArray() ?? Array.Empty<int>();
            var cleanUsernames = targetUsernames?
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Select(u => u.Trim())
                .Distinct()
                .ToArray() ?? Array.Empty<string>();

            if (cleanPaperIds.Length == 0 || cleanUsernames.Length == 0)
                return Json(Array.Empty<object>());

            var receiverIds = await _context.Users
                .Where(u => cleanUsernames.Contains(u.Username) && u.UserId != CurrentUserId)
                .Select(u => u.UserId)
                .ToListAsync();

            if (receiverIds.Count == 0)
                return Json(Array.Empty<object>());

            var existing = await _context.PaperShares
                .Include(s => s.Paper)
                .Include(s => s.ReceiverUser)
                .Where(s => s.SenderUserId == CurrentUserId
                         && cleanPaperIds.Contains(s.PaperId)
                         && receiverIds.Contains(s.ReceiverUserId)
                         && s.Status == "Pending")
                .Select(s => new
                {
                    paperTitle = s.Paper != null ? s.Paper.Title : "",
                    receiverName = s.ReceiverUser != null ? s.ReceiverUser.Username : "",
                    status = s.Status
                })
                .ToListAsync();

            return Json(existing);
        }

        // 3. 收件夾頁面 (GET) — 載入 Paper.Topic 以取得分享者的主題名稱
        public async Task<IActionResult> Inbox()
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            var pendingShares = await _context.PaperShares
                .Include(s => s.SenderUser)
                .Include(s => s.Paper!)
                    .ThenInclude(p => p.Topic)
                .Where(s => s.ReceiverUserId == CurrentUserId && s.Status == "Pending")
                .OrderByDescending(s => s.CreatedAt)
                .ToListAsync();

            var myTopics = await _context.Topics
                .Where(t => t.UserId == CurrentUserId)
                .OrderBy(t => t.TopicName)
                .ToListAsync();
            ViewBag.MyTopics = myTopics;

            return View(pendingShares);
        }

        // 新增：在收件夾當下快速新增主題 (AJAX POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateTopicQuick(string topicName, string? customDefinition = null)
        {
            if (CurrentUserId == null)
                return Json(new { success = false, redirect = Url.Action("Login", "Account") });

            var trimmed = (topicName ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed))
                return Json(new { success = false, error = "請輸入主題名稱。" });

            if (trimmed.Length > 100)
                return Json(new { success = false, error = "主題名稱不可超過 100 字。" });

            var existing = await _context.Topics
                .FirstOrDefaultAsync(t => t.UserId == CurrentUserId && t.TopicName.ToLower() == trimmed.ToLower());

            if (existing != null)
            {
                return Json(new { success = true, topicId = existing.TopicId, topicName = existing.TopicName, existed = true });
            }

            var newTopic = new Topic
            {
                UserId = CurrentUserId.Value,
                TopicName = trimmed,
                CustomDefinition = string.IsNullOrWhiteSpace(customDefinition) ? null : customDefinition.Trim(),
                CreatedAt = DateTime.Now
            };
            _context.Topics.Add(newTopic);
            await _context.SaveChangesAsync();

            return Json(new { success = true, topicId = newTopic.TopicId, topicName = newTopic.TopicName, existed = false });
        }

        // 新增：單筆 AJAX 拒收（供逐篇處理視窗使用，避免整頁重整中斷佇列與清除記憶的密碼）
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectAjax(int shareId)
        {
            if (CurrentUserId == null)
                return Json(new { success = false, redirect = Url.Action("Login", "Account") });

            var share = await _context.PaperShares
                .FirstOrDefaultAsync(s => s.ShareId == shareId
                                       && s.ReceiverUserId == CurrentUserId
                                       && s.Status == "Pending");

            if (share != null)
            {
                share.Status = "Rejected";
                await _context.SaveChangesAsync();
            }

            return Json(new { success = true });
        }

        // 4. 接受分享（免密碼，保留重複論文防呆）
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Accept(int shareId, int targetTopicId, bool forceAccept = false)
        {
            if (CurrentUserId == null)
                return Json(new { success = false, redirect = Url.Action("Login", "Account") });

            var share = await _context.PaperShares
                .Include(s => s.Paper)
                .FirstOrDefaultAsync(s => s.ShareId == shareId
                                       && s.ReceiverUserId == CurrentUserId
                                       && s.Status == "Pending");

            var topic = await _context.Topics
                .FirstOrDefaultAsync(t => t.TopicId == targetTopicId && t.UserId == CurrentUserId);

            if (share == null || share.Paper == null || topic == null)
            {
                return Json(new { success = false, error = "找不到分享紀錄或目標主題。" });
            }

            // 若尚未強制接受，比對個人文獻庫是否有重複論文
            if (!forceAccept)
            {
                var myPapers = await _context.Papers
                    .Include(p => p.Topic)
                    .Where(p => p.Topic!.UserId == CurrentUserId)
                    .ToListAsync();

                var (existingPaper, matchReason) = FindDuplicatePaper(share.Paper, myPapers);

                if (existingPaper != null)
                {
                    return Json(new
                    {
                        success = false,
                        duplicate = true,
                        existingTitle = existingPaper.Title,
                        existingTopic = existingPaper.Topic?.TopicName,
                        reason = matchReason
                    });
                }
            }

            // 複製論文並更新分享狀態
            var copiedPaper = new Paper
            {
                TopicId = topic.TopicId,
                PublishYear = share.Paper.PublishYear,
                Title = share.Paper.Title,
                Authors = share.Paper.Authors,
                ExtractedTopic = share.Paper.ExtractedTopic,
                Motivation = share.Paper.Motivation,
                Contribution = share.Paper.Contribution,
                FutureWork = share.Paper.FutureWork,
                Methodology = share.Paper.Methodology,
                Scales = share.Paper.Scales,
                StatisticalMethods = share.Paper.StatisticalMethods,
                RawText = share.Paper.RawText,
                CreatedAt = DateTime.Now
            };

            _context.Papers.Add(copiedPaper);
            share.Status = "Accepted";
            await _context.SaveChangesAsync();

            return Json(new { success = true });
        }

        // 5. 拒收分享
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reject(int shareId)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            var share = await _context.PaperShares
                .FirstOrDefaultAsync(s => s.ShareId == shareId
                                       && s.ReceiverUserId == CurrentUserId
                                       && s.Status == "Pending");

            if (share != null)
            {
                share.Status = "Rejected";
                await _context.SaveChangesAsync();
                TempData["Error"] = "已拒收該篇論文分享。"; // ← 原本是 TempData["Success"]
            }

            return RedirectToAction(nameof(Inbox));
        }

        // 6. 批次接受分享（保留相容，含密碼驗證 + 重複論文防呆）
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BatchAccept(int[] shareIds, int targetTopicId, string password, bool forceAccept = false, bool skipDuplicates = false)
        {
            if (CurrentUserId == null)
                return Json(new { success = false, redirect = Url.Action("Login", "Account") });

            if (shareIds == null || shareIds.Length == 0)
                return Json(new { success = false, error = "請至少勾選一筆要接收的論文。" });

            var currentUser = await _context.Users.FindAsync(CurrentUserId.Value);
            if (currentUser == null)
                return Json(new { success = false, redirect = Url.Action("Login", "Account") });

            if (!VerifyPassword(password, currentUser.PasswordHash))
                return Json(new { success = false, error = "密碼錯誤，無法執行批次接收。" });

            var topic = await _context.Topics
                .FirstOrDefaultAsync(t => t.TopicId == targetTopicId && t.UserId == CurrentUserId);
            if (topic == null)
                return Json(new { success = false, error = "找不到指定的目標研究主題。" });

            var shares = await _context.PaperShares
                .Include(s => s.Paper)
                .Where(s => shareIds.Contains(s.ShareId)
                         && s.ReceiverUserId == CurrentUserId
                         && s.Status == "Pending"
                         && s.Paper != null)
                .ToListAsync();

            if (shares.Count == 0)
                return Json(new { success = false, error = "找不到可處理的待接收分享紀錄。" });

            var duplicates = new List<object>();
            var sharesToAccept = new List<PaperShare>();

            if (!forceAccept)
            {
                var myPapers = await _context.Papers
                    .Include(p => p.Topic)
                    .Where(p => p.Topic!.UserId == CurrentUserId)
                    .ToListAsync();

                foreach (var share in shares)
                {
                    var (existingPaper, reason) = FindDuplicatePaper(share.Paper!, myPapers);
                    if (existingPaper != null)
                    {
                        duplicates.Add(new
                        {
                            shareId = share.ShareId,
                            existingTitle = existingPaper.Title,
                            existingTopic = existingPaper.Topic?.TopicName ?? "未分類",
                            reason
                        });
                    }
                    else
                    {
                        sharesToAccept.Add(share);
                    }
                }

                if (duplicates.Count > 0 && !skipDuplicates)
                {
                    return Json(new
                    {
                        success = false,
                        duplicate = true,
                        duplicates,
                        nonDuplicateCount = sharesToAccept.Count
                    });
                }
            }
            else
            {
                sharesToAccept = shares;
            }

            foreach (var share in sharesToAccept)
            {
                var copiedPaper = new Paper
                {
                    TopicId = topic.TopicId,
                    PublishYear = share.Paper!.PublishYear,
                    Title = share.Paper.Title,
                    Authors = share.Paper.Authors,
                    ExtractedTopic = share.Paper.ExtractedTopic,
                    Motivation = share.Paper.Motivation,
                    Contribution = share.Paper.Contribution,
                    FutureWork = share.Paper.FutureWork,
                    Methodology = share.Paper.Methodology,
                    Scales = share.Paper.Scales,
                    StatisticalMethods = share.Paper.StatisticalMethods,
                    RawText = share.Paper.RawText,
                    CreatedAt = DateTime.Now
                };
                _context.Papers.Add(copiedPaper);
                share.Status = "Accepted";
            }

            await _context.SaveChangesAsync();

            if (skipDuplicates && duplicates.Count > 0)
            {
                TempData["Success"] = $"已接收 {sharesToAccept.Count} 篇未重複的論文至「{topic.TopicName}」（略過 {duplicates.Count} 篇重複論文）。";
            }
            else
            {
                TempData["Success"] = $"已成功接收 {sharesToAccept.Count} 篇論文至主題「{topic.TopicName}」！";
            }

            return Json(new { success = true });
        }

        // 7. 批次拒收分享（免密碼）
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BatchReject(int[] shareIds)
        {
            if (CurrentUserId == null)
                return Json(new { success = false, redirect = Url.Action("Login", "Account") });

            if (shareIds == null || shareIds.Length == 0)
                return Json(new { success = false, error = "請至少勾選一筆要拒收的論文。" });

            var shares = await _context.PaperShares
                .Where(s => shareIds.Contains(s.ShareId)
                         && s.ReceiverUserId == CurrentUserId
                         && s.Status == "Pending")
                .ToListAsync();

            foreach (var share in shares)
            {
                share.Status = "Rejected";
            }

            await _context.SaveChangesAsync();
            return Json(new { success = true });
        }

        // 依勾選的主題分享底下所有論文 (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendShareByTopics(int[] selectedTopicIds, string[] targetUsernames)
        {
            if (CurrentUserId == null) return RedirectToAction("Login", "Account");

            selectedTopicIds = selectedTopicIds?.Distinct().ToArray() ?? Array.Empty<int>();
            targetUsernames = targetUsernames?
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Select(u => u.Trim())
                .Distinct()
                .ToArray() ?? Array.Empty<string>();

            if (selectedTopicIds.Length == 0 || targetUsernames.Length == 0)
            {
                TempData["Error"] = "請至少勾選一個研究主題與一位分享對象。";
                return RedirectToAction("Index", "Topic");
            }

            var topics = await _context.Topics
                .Include(t => t.Papers)
                .Where(t => selectedTopicIds.Contains(t.TopicId) && t.UserId == CurrentUserId)
                .ToListAsync();

            var validPapers = topics.SelectMany(t => t.Papers).DistinctBy(p => p.PaperId).ToList();
            if (validPapers.Count == 0)
            {
                TempData["Error"] = "勾選的主題中目前沒有任何論文可供分享。";
                return RedirectToAction("Index", "Topic");
            }

            var receivers = await _context.Users
                .Where(u => targetUsernames.Contains(u.Username) && u.UserId != CurrentUserId)
                .ToListAsync();

            if (receivers.Count == 0)
            {
                TempData["Error"] = "找不到有效的分享對象。";
                return RedirectToAction("Index", "Topic");
            }

            int createdCount = 0;
            var skippedMessages = new List<string>();

            foreach (var receiver in receivers)
            {
                foreach (var paper in validPapers)
                {
                    var existingShare = await _context.PaperShares
                        .FirstOrDefaultAsync(s =>
                            s.SenderUserId == CurrentUserId &&
                            s.ReceiverUserId == receiver.UserId &&
                            s.PaperId == paper.PaperId &&
                            s.Status == "Pending");

                    if (existingShare != null)
                    {
                        skippedMessages.Add($"• 《{paper.Title}》→ {receiver.Username}（已在對方收件夾中）");
                        continue;
                    }

                    _context.PaperShares.Add(new PaperShare
                    {
                        SenderUserId = CurrentUserId.Value,
                        ReceiverUserId = receiver.UserId,
                        PaperId = paper.PaperId,
                        Status = "Pending",
                        CreatedAt = DateTime.Now
                    });
                    createdCount++;
                }
            }

            if (createdCount > 0)
            {
                await _context.SaveChangesAsync();
            }

            string topicNames = string.Join("、", topics.Select(t => t.TopicName));

            if (skippedMessages.Count > 0)
            {
                var prefix = createdCount == 0
                    ? "未發送任何分享，以下論文已在對方收件夾中，無法重複分享："
                    : $"已成功分享主題「{topicNames}」中 {createdCount} 筆紀錄，但以下論文已在對方收件夾中無法重複分享：";
                TempData["Error"] = $"{prefix}\n{string.Join("\n", skippedMessages)}";
            }
            else
            {
                TempData["Success"] = $"已成功分享勾選主題「{topicNames}」裡的所有論文（共 {validPapers.Count} 篇）給 {string.Join("、", receivers.Select(r => r.Username))}！";
            }

            return RedirectToAction("Index", "Topic");
        }

        // 密碼比對方法（與 AccountController 保持一致）
        private bool VerifyPassword(string inputPassword, string storedHash)
        {
            return inputPassword == storedHash;
        }

        /// <summary>
        /// 檢查待接收論文是否與個人文獻庫重複，並回傳命中的論文與原因
        /// </summary>
        private (Paper? Paper, string Reason) FindDuplicatePaper(Paper incoming, List<Paper> myPapers)
        {
            var inTitle = NormalizeText(incoming.Title);
            var inAuthors = NormalizeText(incoming.Authors);

            foreach (var existing in myPapers)
            {
                var exTitle = NormalizeText(existing.Title);
                var exAuthors = NormalizeText(existing.Authors);

                // 條件 1：正規化後標題完全相同
                if (!string.IsNullOrEmpty(inTitle) && inTitle == exTitle)
                {
                    return (existing, "標題完全相同");
                }

                // 條件 2：年份相同時，進一步比對標題相似度與作者重疊
                bool sameYear = incoming.PublishYear.HasValue && existing.PublishYear.HasValue
                                && incoming.PublishYear == existing.PublishYear;

                if (sameYear && !string.IsNullOrEmpty(inTitle) && !string.IsNullOrEmpty(exTitle))
                {
                    double titleSim = CalcSimilarity(inTitle, exTitle);

                    if (titleSim >= 0.8)
                    {
                        return (existing, $"年份相同且標題高度相似（約 {(int)(titleSim * 100)}%）");
                    }

                    bool titleContains = (inTitle.Length >= 10 && exTitle.Contains(inTitle)) ||
                                         (exTitle.Length >= 10 && inTitle.Contains(exTitle));
                    bool authorOverlap = !string.IsNullOrEmpty(inAuthors) && !string.IsNullOrEmpty(exAuthors)
                                         && (inAuthors.Contains(exAuthors) || exAuthors.Contains(inAuthors) || CalcSimilarity(inAuthors, exAuthors) >= 0.5);

                    if (titleContains && authorOverlap)
                    {
                        return (existing, "年份相同、作者相符且標題部分重疊");
                    }
                }
            }

            return (null, string.Empty);
        }

        /// <summary>
        /// 文字正規化：轉小寫、移除中英文標點符號與所有空白，避免格式差異漏判
        /// </summary>
        private static string NormalizeText(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            var lower = input.Trim().ToLowerInvariant();
            return Regex.Replace(lower, @"[\p{P}\p{S}\s]+", "");
        }

        /// <summary>
        /// 計算兩段文字的 Bigram 相似度（0.0 ~ 1.0），同時適用於中文與英文論文標題
        /// </summary>
        private static double CalcSimilarity(string a, string b)
        {
            if (a == b) return 1.0;
            if (a.Length < 2 || b.Length < 2) return 0.0;

            var bigramsA = new HashSet<string>();
            for (int i = 0; i < a.Length - 1; i++)
                bigramsA.Add(a.Substring(i, 2));

            var bigramsB = new HashSet<string>();
            for (int i = 0; i < b.Length - 1; i++)
                bigramsB.Add(b.Substring(i, 2));

            int intersect = bigramsA.Count(x => bigramsB.Contains(x));
            int union = bigramsA.Count + bigramsB.Count - intersect;
            return union == 0 ? 0.0 : (double)intersect / union;
        }
    }
}