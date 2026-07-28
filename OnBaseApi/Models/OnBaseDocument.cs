using System;
using System.Text.Json.Serialization;

namespace OnBaseApi.Models
{
    public class OnBaseDocument
    {
        // Matches "DocumentID" from Stored Procedure
        [JsonPropertyName("documentId")]
        public int DocumentID { get; set; }

        // Matches "DocType" from Stored Procedure
        [JsonPropertyName("docType")]
        public string? DocType { get; set; }

        // Matches "CompanyNumber" from Stored Procedure
        [JsonPropertyName("companyNumber")]
        public string? CompanyNumber { get; set; }

        // Matches "CustomerAccount" from Stored Procedure
        [JsonPropertyName("customerAccount")]
        public string? CustomerAccount { get; set; }

        // Matches "CustomerName" from Stored Procedure
        [JsonPropertyName("customerName")]
        public string? CustomerName { get; set; }

        // Matches "DocumentNumber" from Stored Procedure
        [JsonPropertyName("documentNumber")]
        public string? DocumentNumber { get; set; }

        // Matches "DocumentDate" from Stored Procedure
        [JsonPropertyName("documentDate")]
        public string? DocumentDate { get; set; } // Changed to string to handle mixed dates/queue formats gracefully

        // Matches "NetAmount" from Stored Procedure
        [JsonPropertyName("netAmount")]
        public string? NetAmount { get; set; }

        // Matches "GrossAmount" from Stored Procedure
        [JsonPropertyName("grossAmount")]
        public string? GrossAmount { get; set; } // Changed to string to match procedure's dynamic CAST

        // Matches "OurOrderNumber" from Stored Procedure
        [JsonPropertyName("ourOrderNumber")]
        public string? OurOrderNumber { get; set; }

        // Matches "CustomerOrderNumber" from Stored Procedure
        [JsonPropertyName("customerOrderNumber")]
        public string? CustomerOrderNumber { get; set; }

        // Matches "RelativePath" from Stored Procedure
        [JsonPropertyName("relativePath")]
        public string? RelativePath { get; set; }
    }
}