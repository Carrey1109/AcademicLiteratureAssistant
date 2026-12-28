using System.Text.Json.Serialization;

namespace AcademicLiteratureAssistant.Models
{
    public class PaperExtractResult
    {
        [JsonPropertyName("matchedTopicId")]
        public int? MatchedTopicId { get; set; }

        [JsonPropertyName("publishYear")]
        public int? PublishYear { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("authors")]
        public string? Authors { get; set; }

        [JsonPropertyName("extractedTopic")]
        public string? ExtractedTopic { get; set; }

        [JsonPropertyName("motivation")]
        public string? Motivation { get; set; }

        [JsonPropertyName("contribution")]
        public string? Contribution { get; set; }

        [JsonPropertyName("futureWork")]
        public string? FutureWork { get; set; }

        [JsonPropertyName("methodology")]
        public string? Methodology { get; set; }

        [JsonPropertyName("scales")]
        public string? Scales { get; set; }

        [JsonPropertyName("statisticalMethods")]
        public string? StatisticalMethods { get; set; }
    }
}