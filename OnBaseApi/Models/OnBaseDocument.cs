using System;

namespace OnBaseApi.Models
{
    public class OnBaseDocument
    {
        public int? Document_ID { get; set; }
        public string? Document_Name { get; set; }
        public string? Doc_Type { get; set; }
        public string? Company_Number { get; set; }

        // FIXED: Matched to keyvaluebig (bigint)
        public long? Customer_Account_Number { get; set; }
        public string? Customer_Name { get; set; }
        public string? Document_Number { get; set; }
        public DateTime? Document_Date { get; set; }
        public string? Net_Amount { get; set; }

        // FIXED: Matched to keyvaluecurr (decimal / currency)
        public decimal? Gross_Amount { get; set; }
        public string? Our_Order_Number { get; set; }

        // FIXED: Matched to keyvaluecurr (decimal / currency)
        public decimal? Customer_Order_Number { get; set; }
        public DateTime? Date_Stored { get; set; }
        public string? Relative_Path { get; set; }
    }
}