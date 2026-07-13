namespace OnBaseApi.Models
{
    public class UserAccessMetadata
    {
        public string EmployeeName { get; set; } = "";
        public string EmailIdentifier { get; set; } = "";
        public string AllowedCompaniesString { get; set; } = ""; // Stores "Full Access", "1", "45,49", etc.
        public string AccountStatus { get; set; } = "Active";
    }
}
