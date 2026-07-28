using Microsoft.AspNetCore.Mvc;

namespace OnBaseApi.Models
{
    public class SearchParameters
    {
        [FromQuery(Name = "companyNumber")]
        public string? CompanyNumber { get; set; }

        [FromQuery(Name = "customerName")]
        public string? CustomerName { get; set; }

        [FromQuery(Name = "documentNumber")]
        public string? DocumentNumber { get; set; }

        [FromQuery(Name = "customerAccount")]
        public string? CustomerAccount { get; set; }

        [FromQuery(Name = "documentDate")]
        public string? DocumentDate { get; set; }

        [FromQuery(Name = "netAmount")]
        public string? NetAmount { get; set; }

        [FromQuery(Name = "grossAmount")]
        public string? GrossAmount { get; set; }

        [FromQuery(Name = "ourOrderNumber")]
        public string? OurOrderNumber { get; set; }

        [FromQuery(Name = "customerOrderNumber")]
        public string? CustomerOrderNumber { get; set; }
    }
}