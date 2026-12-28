using AcademicLiteratureAssistant.Data;
using AcademicLiteratureAssistant.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AcademicLiteratureAssistant.Controllers
{
    public class AccountController : Controller
    {
        private readonly ApplicationDbContext _context;

        public AccountController(ApplicationDbContext context)
        {
            _context = context;
        }

        // GET: /Account/Login
        public IActionResult Login() => View();

        // POST: /Account/Login
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string username, string password)
        {
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.Username == username);

            if (user == null)
            {
                ViewBag.Error = "找不到使用者或未註冊";
                ViewBag.Username = username;
                return View();
            }

            if (user.PasswordHash != password)
            {
                ViewBag.Error = "密碼錯誤";
                ViewBag.Username = username;
                return View();
            }

            string userTheme = (user.ThemePreference == "dark") ? "dark" : "light";
            HttpContext.Session.SetInt32("UserId", user.UserId);
            HttpContext.Session.SetString("Username", user.Username);
            HttpContext.Session.SetString("ThemePreference", userTheme);

            return RedirectToAction("Index", "Home");
        }

        // GET: /Account/Register
        public IActionResult Register() => View();

        // POST: /Account/Register
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(User user, string confirmPassword)
        {
            // 1. 檢查帳號是否已被使用
            if (await _context.Users.AnyAsync(u => u.Username == user.Username))
            {
                ViewBag.Error = "此帳號已經有人使用，請更換其他帳號！";
                ModelState.AddModelError("Username", "此帳號已經有人使用");
                return View(user);
            }

            // 2. 檢查兩次輸入的密碼是否相符
            if (user.PasswordHash != confirmPassword)
            {
                ViewBag.Error = "兩次輸入的密碼不相符，請重新確認！";
                ModelState.AddModelError("ConfirmPassword", "確認密碼與設定的密碼不相符");
                return View(user);
            }

            if (ModelState.IsValid)
            {
                _context.Users.Add(user);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "註冊成功，請使用新帳號登入！";
                return RedirectToAction(nameof(Login));
            }
            return View(user);
        }

        // GET: /Account/Settings（帳號設定頁面）
        public async Task<IActionResult> Settings()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction(nameof(Login));

            var user = await _context.Users.FindAsync(userId);
            if (user == null) return RedirectToAction(nameof(Login));

            // 讀出上次儲存的預設排序（依 UserId 區隔 Cookie）
            ViewBag.DefaultTopicSort = Request.Cookies[$"defaultTopicSort_{user.UserId}"] ?? "name_asc";
            ViewBag.DefaultPaperSort = Request.Cookies[$"defaultPaperSort_{user.UserId}"] ?? "created_desc";
            // ★ 加上這兩行：清掉舊的手動排序記憶，讓新設定的「預設排序」下次進列表頁時立刻生效
            Response.Cookies.Delete($"topicSortBy_{user.UserId}");
            Response.Cookies.Delete($"paperSortBy_{user.UserId}");
            return View(user);
        }

        // POST: /Account/Settings（儲存帳號設定）
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Settings(
            string username,
            string? currentPassword,
            string? newPassword,
            string? confirmNewPassword,
            string? defaultTopicSort,
            string? defaultPaperSort)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            bool isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";

            if (userId == null)
            {
                if (isAjax) return Unauthorized(new { success = false, error = "登入已逾時，請重新登入。" });
                return RedirectToAction(nameof(Login));
            }

            var user = await _context.Users.FindAsync(userId);
            if (user == null)
            {
                if (isAjax) return Unauthorized(new { success = false, error = "找不到使用者，請重新登入。" });
                return RedirectToAction(nameof(Login));
            }

            string validTopicSort = string.IsNullOrWhiteSpace(defaultTopicSort) ? "name_asc" : defaultTopicSort;
            string validPaperSort = string.IsNullOrWhiteSpace(defaultPaperSort) ? "created_desc" : defaultPaperSort;

            string? generalError = null;
            string? currentPwdError = null;
            string? newPwdError = null;

            // 1. 檢查帳號名稱是否空白或與其他使用者重複
            if (string.IsNullOrWhiteSpace(username))
            {
                generalError = "帳號名稱不可為空白！";
            }
            else
            {
                bool isDuplicate = await _context.Users
                    .AnyAsync(u => u.Username == username.Trim() && u.UserId != user.UserId);
                if (isDuplicate)
                {
                    generalError = "此帳號名稱已經有人使用，請更換其他名稱！";
                }
            }

            // 2. 儲存設定時，「目前密碼」不可留空且必須正確
            if (string.IsNullOrWhiteSpace(currentPassword))
            {
                currentPwdError = "目前密碼不可留空";
            }
            else if (currentPassword != user.PasswordHash)
            {
                currentPwdError = "目前密碼輸入錯誤！";
            }

            // 3. 若有輸入新密碼或確認新密碼，檢查兩者是否相符
            bool isChangingPassword = !string.IsNullOrWhiteSpace(newPassword) || !string.IsNullOrWhiteSpace(confirmNewPassword);
            if (isChangingPassword && newPassword != confirmNewPassword)
            {
                newPwdError = "確認新密碼與新密碼不相符！";
            }

            // 若有任何錯誤，一次回傳所有錯誤訊息（不寫入資料庫與 Cookie）
            if (generalError != null || currentPwdError != null || newPwdError != null)
            {
                if (isAjax)
                {
                    return BadRequest(new
                    {
                        success = false,
                        error = generalError,
                        currentPasswordError = currentPwdError,
                        newPasswordError = newPwdError
                    });
                }

                ViewBag.Error = generalError;
                ViewBag.CurrentPasswordError = currentPwdError;
                ViewBag.NewPasswordError = newPwdError;
                ViewBag.InputUsername = username;
                ViewBag.DefaultTopicSort = validTopicSort;
                ViewBag.DefaultPaperSort = validPaperSort;
                return View(user);
            }

            // 4. 全部通過驗證：寫入帳號名稱、密碼（如有修改）
            user.Username = username.Trim();
            if (isChangingPassword)
            {
                user.PasswordHash = newPassword!;
            }

            await _context.SaveChangesAsync();
            HttpContext.Session.SetString("Username", user.Username);

            // 5. 將預設排列順序寫入 Cookie（保留 1 年）
            var cookieOptions = new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                HttpOnly = true,
                SameSite = SameSiteMode.Lax
            };
            Response.Cookies.Append($"defaultTopicSort_{user.UserId}", validTopicSort, cookieOptions);
            Response.Cookies.Append($"defaultPaperSort_{user.UserId}", validPaperSort, cookieOptions);

            // ★ 清除舊的手動排序記憶，讓下次回到列表頁時直接套用新的預設排序
            Response.Cookies.Delete($"paperSortBy_{user.UserId}");
            Response.Cookies.Delete($"topicSortBy_{user.UserId}");
            Response.Cookies.Delete("topicSortBy"); // 若 TopicController 還沒加上 UserId 後綴，這行可一併清掉

            if (isAjax)
            {
                return Ok(new
                {
                    success = true,
                    message = "帳號設定已成功儲存！",
                    username = user.Username,
                    defaultTopicSort = validTopicSort,
                    defaultPaperSort = validPaperSort
                });
            }

            TempData["SuccessMessage"] = "帳號設定已成功儲存！";
            return RedirectToAction(nameof(Settings));
        }

        // GET: /Account/DeleteAccount（註銷帳號確認頁面）
        public async Task<IActionResult> DeleteAccount()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction(nameof(Login));

            var user = await _context.Users.FindAsync(userId);
            if (user == null) return RedirectToAction(nameof(Login));

            return View(user);
        }

        // POST: /Account/DeleteAccount（確認刪除帳號）
        [HttpPost, ActionName("DeleteAccount")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAccountConfirmed()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction(nameof(Login));

            var user = await _context.Users.FindAsync(userId);
            if (user != null)
            {
                _context.Users.Remove(user);
                await _context.SaveChangesAsync();
            }

            // 清除登入狀態並跳轉至登入頁面
            HttpContext.Session.Clear();
            TempData["SuccessMessage"] = "您的帳號已成功註銷。";
            return RedirectToAction(nameof(Login));
        }

        // POST: /Account/UpdateTheme（供導覽列按鈕即時同步資料庫）
        [HttpPost]
        public async Task<IActionResult> UpdateTheme(string theme)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var user = await _context.Users.FindAsync(userId);
            if (user == null) return NotFound();

            string validTheme = (theme == "dark") ? "dark" : "light";
            user.ThemePreference = validTheme;
            await _context.SaveChangesAsync();

            HttpContext.Session.SetString("ThemePreference", validTheme);
            return Ok(new { theme = validTheme });
        }

        // GET: /Account/SwitchAccount（切換帳號頁面）
        public IActionResult SwitchAccount()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction(nameof(Login));

            return View();
        }

        // POST: /Account/SwitchAccount（驗證密碼並切換帳號）
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SwitchAccount(string username, string password)
        {
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.Username == username);

            if (user == null)
            {
                ViewBag.Error = $"找不到帳號「{username}」，該帳號可能已被註銷或變更名稱。";
                ViewBag.SelectedUsername = username;
                return View();
            }

            if (user.PasswordHash != password)
            {
                ViewBag.Error = "密碼錯誤，切換帳號失敗！";
                ViewBag.SelectedUsername = username;
                return View();
            }

            // 切換 Session 並載入新帳號的外觀偏好
            string userTheme = (user.ThemePreference == "dark") ? "dark" : "light";
            HttpContext.Session.SetInt32("UserId", user.UserId);
            HttpContext.Session.SetString("Username", user.Username);
            HttpContext.Session.SetString("ThemePreference", userTheme);

            return RedirectToAction("Index", "Home");
        }

        // 登出
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction(nameof(Login));
        }
    }
}