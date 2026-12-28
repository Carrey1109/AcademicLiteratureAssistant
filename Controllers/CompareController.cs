using AcademicLiteratureAssistant.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AcademicLiteratureAssistant.Controllers
{
    public class CompareController : Controller
    {
        private readonly ApplicationDbContext _context;

        public CompareController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpPost]
        public async Task<IActionResult> Index(int[] selectedIds)
        {
            if (selectedIds == null || selectedIds.Length == 0)
            {
                return RedirectToAction("Index", "Paper");
            }

            var papers = await _context.Papers
                .Include(p => p.Topic)
                .Where(p => selectedIds.Contains(p.PaperId))
                .OrderBy(p => p.PublishYear)
                .ToListAsync();

            return View(papers);
        }
    }
}