using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace AcademicLiteratureAssistant.Services
{
    public class PdfService
    {
        public string ExtractText(IFormFile file)
        {
            using var stream = file.OpenReadStream();
            using var pdf = PdfDocument.Open(stream);

            var pages = new List<string>();
            foreach (var page in pdf.GetPages())
            {
                var pageText = ContentOrderTextExtractor
                    .GetText(page)
                    .Replace("\0", string.Empty)
                    .Trim();

                if (!string.IsNullOrWhiteSpace(pageText))
                    pages.Add($"[第 {page.Number} 頁]\n{pageText}");
            }

            return string.Join("\n\n", pages);
        }
    }
}