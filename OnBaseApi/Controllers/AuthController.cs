using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Dapper;
using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Authorization;

namespace OnBaseApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")] // Normalized prefix
    public class AuthController : ControllerBase
    {
        private readonly string _connectionString = "Server=emhub-sqldb-01;Database=OnBase;User Id=svc_sukumar;Password=Password@1;TrustServerCertificate=True;";

        [HttpGet("sso-login")]
        [Authorize(AuthenticationSchemes = NegotiateDefaults.AuthenticationScheme)]
        public async Task<IActionResult> SsoLogin()
        {
            try
            {
                string windowsName = User.Identity?.Name ?? "";

                if (string.IsNullOrEmpty(windowsName))
                {
                    return Challenge(NegotiateDefaults.AuthenticationScheme);
                }

                string shortUsername = windowsName.Contains("\\") ? windowsName.Split('\\')[1] : windowsName;

                using var connection = new SqlConnection(_connectionString);

                var dbUser = await connection.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT TOP 1 Email, RealName, IsAdmin, AllowedCompanies FROM dbo.AppUsers WHERE LOWER(Email) LIKE @Handle OR LOWER(RealName) LIKE @Handle OR LOWER(Email) LIKE @ShortHandle",
                    new
                    {
                        Handle = "%" + shortUsername.ToLower().Trim() + "%",
                        ShortHandle = "%" + shortUsername.ToLower().Trim()
                    });

                if (dbUser == null)
                {
                    return StatusCode(403, $"Access Denied: Dynamic network identity user '{shortUsername}' is not registered inside the corporate AppUsers matrix.");
                }

                bool isAdminFlag = false;
                if (dbUser.IsAdmin != null)
                {
                    isAdminFlag = dbUser.IsAdmin is bool b ? b : (dbUser.IsAdmin == 1 || dbUser.IsAdmin.ToString() == "1");
                }

                return Ok(new
                {
                    Email = dbUser.Email?.ToString() ?? "",
                    RealName = dbUser.RealName?.ToString() ?? "Unknown User",
                    IsAdmin = isAdminFlag ? 1 : 0,
                    AllowedCompanies = dbUser.AllowedCompanies?.ToString() ?? ""
                });
            }
            catch (Exception ex)
            {
                string detailedError = ex.InnerException != null ? $"{ex.Message} -> Inner Exception: {ex.InnerException.Message}" : ex.Message;
                return StatusCode(500, $"SSO Authentication resolution fault: {detailedError}");
            }
        }
    }
}