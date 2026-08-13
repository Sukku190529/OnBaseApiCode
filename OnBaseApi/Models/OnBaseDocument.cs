using System.Text.Json.Serialization;

namespace OnBaseApi.Models
{
    public class OnBaseDocument
    {
        [JsonPropertyName("DocumentID")]
        public int DocumentID { get; set; }

        [JsonPropertyName("DocType")]
        public string? DocType { get; set; }

        [JsonPropertyName("CustomerAccount")]
        public string? CustomerAccount { get; set; }

        [JsonPropertyName("CustomerName")]
        public string? CustomerName { get; set; }

        [JsonPropertyName("CompanyNumber")]
        public string? CompanyNumber { get; set; }

        [JsonPropertyName("RelativePath")]
        public string? RelativePath { get; set; }

        [JsonPropertyName("DocumentNumber")]
        public string? DocumentNumber { get; set; }

        [JsonPropertyName("NetAmount")]
        public string? NetAmount { get; set; }

        [JsonPropertyName("OurOrderNumber")]
        public string? OurOrderNumber { get; set; }

        [JsonPropertyName("DocumentDate")]
        public string? DocumentDate { get; set; }

        [JsonPropertyName("GrossAmount")]
        public string? GrossAmount { get; set; }

        [JsonPropertyName("CustomerOrderNumber")]
        public string? CustomerOrderNumber { get; set; }
    }
}