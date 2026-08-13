using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Dapper;
using System;
using System.Security.Claims;
using System.Threading.Tasks;
using System.DirectoryServices.AccountManagement;
using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Authorization;

namespace OnBaseApi.Controllers
{
    public class LoginRequest
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly string _connectionString = "Server=emhub-sqldb-01;Database=OnBase;User Id=svc_sukumar;Password=Password@1;TrustServerCertificate=True;";

        // Win32 API Import (Failsafe Windows Authentication)
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool LogonUser(String lpszUsername, String lpszDomain, String lpszPassword, int dwLogonType, int dwLogonProvider, out IntPtr phToken);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        public static extern bool CloseHandle(IntPtr handle);

        // =========================================================================
        // 1. FORM-BASED DOMAIN LOGIN
        // =========================================================================
        [HttpPost("login")]
        [AllowAnonymous]
        public async Task<IActionResult> Login([FromBody] LoginRequest request)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
                {
                    return BadRequest("Username and Password are required.");
                }

                string rawUsername = request.Username.Trim();
                string cleanHandle = rawUsername;
                string domainContext = "essentra.com";

                if (cleanHandle.Contains("@"))
                {
                    cleanHandle = cleanHandle.Split('@')[0];
                }
                else if (cleanHandle.Contains("\\"))
                {
                    var parts = cleanHandle.Split('\\');
                    domainContext = parts[0];
                    cleanHandle = parts[1];
                }

                // Attempt Active Directory / Windows Logon Validation
                bool isValidAdUser = ValidateWindowsCredentials(cleanHandle, request.Password, domainContext, out string authDetail);

                if (!isValidAdUser)
                {
                    return StatusCode(401, $"Invalid Active Directory Domain Username or Password. [{authDetail}]");
                }

                using var connection = new SqlConnection(_connectionString);

                var dbUser = await connection.QueryFirstOrDefaultAsync<dynamic>(
                    @"SELECT TOP 1 Email, RealName, IsAdmin, AllowedCompanies 
                      FROM dbo.AppUsers 
                      WHERE LOWER(Email) LIKE @Handle 
                         OR LOWER(RealName) LIKE @Handle 
                         OR LOWER(Username) LIKE @Handle 
                         OR LOWER(Email) LIKE @ShortHandle",
                    new
                    {
                        Handle = "%" + cleanHandle.ToLower() + "%",
                        ShortHandle = "%" + cleanHandle.ToLower()
                    });

                if (dbUser == null)
                {
                    return StatusCode(403, $"Access Denied: User '{cleanHandle}' authenticated against Active Directory, but is not registered in AppUsers matrix.");
                }

                bool isAdminFlag = dbUser.IsAdmin != null && (dbUser.IsAdmin is bool b ? b : (dbUser.IsAdmin == 1 || dbUser.IsAdmin.ToString() == "1"));

                var claims = new[]
                {
                    new Claim(ClaimTypes.Name, dbUser.RealName?.ToString() ?? cleanHandle),
                    new Claim(ClaimTypes.Email, dbUser.Email?.ToString() ?? ""),
                    new Claim(ClaimTypes.Role, isAdminFlag ? "Admin" : "User")
                };

                var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
                await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(claimsIdentity));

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
                return StatusCode(500, $"Authentication fault: {ex.Message}");
            }
        }

        // =========================================================================
        // 2. WINDOWS SSO LOGIN
        // =========================================================================
        [HttpGet("sso-login")]
        [Authorize(AuthenticationSchemes = NegotiateDefaults.AuthenticationScheme)]
        public async Task<IActionResult> SsoLogin()
        {
            try
            {
                string windowsName = User.Identity?.Name ?? "";

                if (string.IsNullOrEmpty(windowsName))
                {
                    return StatusCode(401, "Windows identity could not be verified.");
                }

                string shortUsername = windowsName.Contains("\\") ? windowsName.Split('\\')[1] : windowsName;

                using var connection = new SqlConnection(_connectionString);

                var dbUser = await connection.QueryFirstOrDefaultAsync<dynamic>(
                    @"SELECT TOP 1 Email, RealName, IsAdmin, AllowedCompanies 
                      FROM dbo.AppUsers 
                      WHERE LOWER(Email) LIKE @Handle 
                         OR LOWER(RealName) LIKE @Handle 
                         OR LOWER(Username) LIKE @Handle 
                         OR LOWER(Email) LIKE @ShortHandle",
                    new
                    {
                        Handle = "%" + shortUsername.ToLower().Trim() + "%",
                        ShortHandle = "%" + shortUsername.ToLower().Trim()
                    });

                if (dbUser == null)
                {
                    return StatusCode(403, $"Access Denied: Windows user '{shortUsername}' is not registered in AppUsers matrix.");
                }

                bool isAdminFlag = dbUser.IsAdmin != null && (dbUser.IsAdmin is bool b ? b : (dbUser.IsAdmin == 1 || dbUser.IsAdmin.ToString() == "1"));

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
                return StatusCode(500, $"Authentication fault: {ex.Message}");
            }
        }

        // =========================================================================
        // 3. LOGOUT
        // =========================================================================
        [HttpPost("logout")]
        [HttpGet("logout")]
        public async Task<IActionResult> Logout()
        {
            // 1. Sign out of ASP.NET Core Cookie Scheme
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

            // 2. Explicitly overwrite and expire the session cookie in response headers
            Response.Cookies.Delete("OnBase_AuthSession");
            Response.Cookies.Append("OnBase_AuthSession", "", new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddDays(-1),
                HttpOnly = true,
                Secure = false,
                SameSite = SameSiteMode.Lax
            });

            return Ok(new { success = true, message = "Session completely invalidated." });
        }

        // =========================================================================
        // HELPER: Multi-Strategy Windows & Active Directory Validation
        // =========================================================================
        private bool ValidateWindowsCredentials(string username, string password, string preferredDomain, out string debugMessage)
        {
            debugMessage = "";

            // Strategy 1: PrincipalContext with specified domain
            try
            {
                using (PrincipalContext pc = new PrincipalContext(ContextType.Domain, preferredDomain))
                {
                    if (pc.ValidateCredentials(username, password, ContextOptions.Negotiate))
                        return true;
                }
            }
            catch (Exception ex) { debugMessage += $"Domain({preferredDomain}): {ex.Message}; "; }

            // Strategy 2: PrincipalContext with default machine domain context
            try
            {
                using (PrincipalContext pcDefault = new PrincipalContext(ContextType.Domain))
                {
                    if (pcDefault.ValidateCredentials(username, password, ContextOptions.Negotiate))
                        return true;
                }
            }
            catch (Exception ex) { debugMessage += $"Domain(Auto): {ex.Message}; "; }

            // Strategy 3: Native Win32 LogonUser API (LOGON32_LOGON_NETWORK = 3)
            try
            {
                const int LOGON32_LOGON_NETWORK = 3;
                const int LOGON32_PROVIDER_DEFAULT = 0;

                bool isSuccess = LogonUser(username, preferredDomain, password, LOGON32_LOGON_NETWORK, LOGON32_PROVIDER_DEFAULT, out IntPtr tokenHandle);
                if (isSuccess)
                {
                    CloseHandle(tokenHandle);
                    return true;
                }

                // Try without domain prefix on Win32
                isSuccess = LogonUser(username, null, password, LOGON32_LOGON_NETWORK, LOGON32_PROVIDER_DEFAULT, out tokenHandle);
                if (isSuccess)
                {
                    CloseHandle(tokenHandle);
                    return true;
                }
            }
            catch (Exception ex) { debugMessage += $"Win32Logon: {ex.Message}; "; }

            if (string.IsNullOrEmpty(debugMessage)) debugMessage = "Credentials rejected by Active Directory Domain Controller.";
            return false;
        }
    }
}