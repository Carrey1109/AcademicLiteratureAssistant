using System.Net.Http.Json;
using System.Text.Json;
using AcademicLiteratureAssistant.Models;

namespace AcademicLiteratureAssistant.Services
{
    public class OllamaService
    {
        private readonly HttpClient _httpClient;
        private readonly string _model;
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public OllamaService(HttpClient httpClient, IConfiguration config)
        {
            _httpClient = httpClient;
            _model = config["Ollama:Model"] ?? "qwen2.5:7b";
        }

        // 1. 結構化抽取 10 個欄位 + 自動分類 TopicId
        public async Task<PaperExtractResult> ExtractPaperAsync(string paperText, List<Topic> topics)
        {
            var topicListText = string.Join("\n", topics.Select(t =>
                $"- TopicId: {t.TopicId} | 名稱: {t.TopicName} | 定義: {t.CustomDefinition ?? "無"}"));

            var systemPrompt = """
            你是一位資深的學術文獻精讀與結構化萃取專家。請仔細閱讀使用者提供的「完整論文文本」與「自訂主題清單」，盡可能詳盡、具體地萃取出所有欄位，嚴格以 JSON 物件回傳，不要包含任何多餘文字或 Markdown 程式碼區塊標記（如 ```json）。

            【語言與品質強制規定】
            1. 「論文標題 ("title")」 與「作者姓名 ("authors")」必須全部使用英文。
            2. 其餘欄位請填上繁體中文，所有內容必須嚴格使用「臺灣繁體中文（正體中文）」與臺灣學術慣用語（例如：資料、資訊、變數、品質、預設、軟體、顯著差異、實驗組、對照組），嚴禁出現任何簡體字。
            3. 禁止敷衍式摘要：請保留論文中的具體數據、專有名詞、英文縮寫、樣本數、實驗分組、工具名稱與統計檢定結果；專有名詞可採用「中文（英文原名）」呈現。
            4. 僅在整篇論文完全沒有任何相關線索時，字串欄位才可填「無」（數字填 null）；若有相關描述但未使用該精確名詞，請務必歸納萃取，不要輕易填「無」。
            5. 字串欄位內若有多個重點，可使用換行或「1. ... 2. ...」條列整理，方便閱讀。

            【各欄位詳細萃取標準】
            {
              "matchedTopicId": 從【自訂主題清單】中挑選語意與納入標準最符合的 TopicId 整數；若皆不符合則填 null,
              "publishYear": 發表年份整數（例如 2024），請檢查首頁、頁首、頁尾、DOI 或版權宣告,
              "title": "完整論文標題（英文，長度不超過300字）",
              "authors": "所有作者完整姓名，多位作者請以半形逗號分隔",
              "extractedTopic": "以一句話精準概括論文核心研究子主題（繁體中文，務必控制在 100 字以內）",
              "motivation": "詳細說明研究背景、現有研究的問題或研究缺口（Research Gap）、以及本研究的目的與研究問題（請寫 3～5 句，涵蓋「為什麼要做這個研究」與「想解決什麼問題」）",
              "contribution": "詳盡整理本研究的改進之處、主要發現、實驗結果與學術/實務貢獻（請條列式寫出 2～4 點，盡可能保留關鍵數據、提升幅度或比較結果）",
              "futureWork": "整理論文中明確提到的研究限制（Limitations，如樣本數、時間、場域、技術限制）以及作者建議的未來研究方向（Future Work）；請分別標示「【研究限制】」與「【未來方向】」",
              "methodology": "完整描述研究設計與執行流程，務必盡可能涵蓋以下項目並分段說明：1. 研究對象/受試者（人數、背景、分組方式、抽樣條件）、2. 研究設計（如準實驗設計、問卷調查、個案研究、系統開發等）、3. 使用的系統/工具/介入措施、4. 具體執行步驟與時間長度/實驗流程",
              "scales": "列出所有用於資料蒐集的量表、問卷、測驗或評量工具。必須是單一純文字字串（禁止使用 JSON 陣列 []），多項請用 1. 2. 3. 編號並以換行（\n）分隔。請嚴格模仿以下範例的格式與詳細程度撰寫（包含中英文名稱、改編來源作者與年份、量表尺度或前/後測設計，僅在整篇論文完全無任何測量工具時才填「無」）：\n1. 科技接受度量表（TAM Scale）：改編自 Davis (1989) 與 Lai et al. (2023)，李克特五點量表（5-point Likert Scale）。\n2. 嵌入式系統知識測驗：包含前測、即時後測與延宕後測。\n3. 高階思維能力量表（HOTS Scale）：改編自 Chai et al. (2015)，李克特五點量表（5-point Likert Scale）。",
              "statisticalMethods": "列出論文實際使用的所有統計分析方法、模型評估指標與檢定結果（例如：描述性統計、獨立樣本 t 檢定、成對樣本 t 檢定、單因子變異數分析 ANOVA、ANCOVA、Mann-Whitney U、皮爾森相關、迴歸分析、結構方程模型 SEM、卡方檢定、信度分析，或機器學習指標如 Accuracy、F1-score、RMSE），並簡述各方法是用來檢驗什麼變項，若文中有顯著性（如 p < .05）請一併保留。僅在完全無量化分析時才填「無」"
            }
            """;

            var userPrompt = $"""
            【使用者的自訂主題清單】
            {(string.IsNullOrWhiteSpace(topicListText) ? "（目前無自訂主題）" : topicListText)}

            【完整論文文本內容】
            {paperText}

            （請務必依上述【各欄位詳細萃取標準】詳盡填寫 JSON，保留具體數據與專有名詞，並全程使用臺灣繁體中文輸出。）
            """;

            var rawJson = await SendChatRequestAsync(systemPrompt, userPrompt, forceJson: true);

            PaperExtractResult result;
            try
            {
                result = JsonSerializer.Deserialize<PaperExtractResult>(rawJson, _jsonOptions)
                         ?? new PaperExtractResult();
            }
            catch
            {
                // 模型偶爾若回傳異常格式，回傳空物件讓前端人工補齊，避免整個頁面爆錯
                result = new PaperExtractResult();
            }

            // 研究量表若無法分析，再分析一次
            if (string.IsNullOrWhiteSpace(result.Scales) || result.Scales == "無")
            {
                var scaleSystemPrompt = """
            你是一位學術文獻助理，只負責從論文文本中找出所有「研究量表、問卷、測驗、前測／後測／延宕後測、評量工具」。
            請嚴格使用臺灣繁體中文，並完全依照以下範例的編號格式與詳細程度輸出（不要加開場白或結語，且嚴禁照抄範例內容）：
            1. 科技接受度量表（TAM Scale）：改編自 Davis (1989) 與 Lai et al. (2023)，李克特五點量表（5-point Likert Scale）。
            2. 嵌入式系統知識測驗：包含前測、即時後測與延宕後測。
            3. 高階思維能力量表（HOTS Scale）：改編自 Chai et al. (2015)，李克特五點量表（5-point Likert Scale）。

            請特別留意論文中的 Measures、Instruments、Questionnaires、Scales、Tests、Pre-test / Post-test、研究工具、量表與測驗段落。
            若整份文本確實完全沒有任何測量工具，才回答「無」。
            """;

                var scaleAnswer = await SendChatRequestAsync(scaleSystemPrompt, paperText, forceJson: false);
                if (!string.IsNullOrWhiteSpace(scaleAnswer))
                {
                    result.Scales = scaleAnswer.Trim();
                }
            }

            return result;
        }

        // 2. 通用對話（用於未來方向彙整與勾選式 RAG 問答）
        public async Task<string> ChatAsync(string systemPrompt, string userPrompt)
        {
            return await SendChatRequestAsync(systemPrompt, userPrompt, forceJson: false);
        }

        private async Task<string> SendChatRequestAsync(string systemPrompt, string userPrompt, bool forceJson)
        {
            object payload = forceJson
                ? new
                {
                    model = _model,
                    stream = false,
                    format = "json",
                    options = new
                    {
                        temperature = 0.4,
                        num_ctx = 32768,
                        num_predict = 4096
                    },
                    messages = new[]
                    {
                        new { role = "system", content = systemPrompt },
                        new { role = "user", content = userPrompt }
                    }
                }
                : new
                {
                    model = _model,
                    stream = false,
                    messages = new[]
                    {
                        new { role = "system", content = systemPrompt },
                        new { role = "user", content = userPrompt }
                    }
                };

            using var response = await _httpClient.PostAsJsonAsync("/api/chat", payload);
            response.EnsureSuccessStatusCode();

            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            return doc.RootElement
                      .GetProperty("message")
                      .GetProperty("content")
                      .GetString() ?? string.Empty;
        }

        public async Task<string> GenerateTitleAsync(string firstQuestion)
        {
            var fallback = firstQuestion.Length > 15
                ? firstQuestion[..15] + "…"
                : firstQuestion;

            try
            {
                var prompt =
                    $"請用 12 字以內的繁體中文，為以下學術提問取一個簡短對話標題。" +
                    $"只輸出標題文字，不要加引號、句號或任何說明：\n{firstQuestion}";

                var systemPrompt = "你是一個負責為學術對話命名的助手，只輸出 12 字以內的繁體中文標題，不要加引號、句號或任何說明。";
                var rawTitle = await ChatAsync(systemPrompt, firstQuestion);
                if (string.IsNullOrWhiteSpace(rawTitle)) return fallback;

                var cleaned = rawTitle
                    .Trim()
                    .Trim('"', '「', '」', '『', '』', '\'', '。', '.', '\n', '\r');

                return string.IsNullOrWhiteSpace(cleaned)
                    ? fallback
                    : (cleaned.Length > 24 ? cleaned[..24] + "…" : cleaned);
            }
            catch
            {
                return fallback;
            }
        }
    }
}