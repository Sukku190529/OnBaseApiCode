using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Dapper;
using System;
using System.Threading.Tasks;

namespace OnBaseApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class SecurityAdminController : ControllerBase
    {
        private readonly string _connectionString = "Server=emhub-sqldb-01;Database=OnBase;User Id=svc_sukumar;Password=Password@1;TrustServerCertificate=True;";

        // 1. GET: api/SecurityAdmin/get-users
        [HttpGet("get-users")]
        public async Task<IActionResult> GetUsers()
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                var users = await connection.QueryAsync<dynamic>(
                    "SELECT UserID, Email, RealName, AllowedCompanies, IsAdmin, Username FROM dbo.AppUsers ORDER BY RealName ASC");

                return Ok(users);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Failed to retrieve security matrix database ledger: {ex.Message}");
            }
        }

        // 2. POST: api/SecurityAdmin/save-user (With Audit Logging)
        [HttpPost("save-user")]
        public async Task<IActionResult> SaveUser([FromBody] UserSaveDto dto)
        {
            try
            {
                if (string.IsNullOrEmpty(dto.Email))
                    return BadRequest(new { success = false, message = "User email context is missing." });

                using var connection = new SqlConnection(_connectionString);

                string email = dto.Email.Trim();
                string realName = string.IsNullOrEmpty(dto.RealName) ? "Unknown User" : dto.RealName.Trim();
                string allowedCompanies = string.IsNullOrEmpty(dto.AllowedCompanies) ? "ALL" : dto.AllowedCompanies.Trim();
                string systemRole = dto.IsAdmin == 1 ? "System Administrator" : "Standard User Account";
                string adminEmail = string.IsNullOrEmpty(dto.AdminPerformingAction) ? "SYSTEM" : dto.AdminPerformingAction.Trim();

                // 1. Save to CorporateIdentityMappings (Fires trigger for SecurityIdentityAuditLog)
                string upsertIdentitySql = @"
            IF EXISTS (SELECT 1 FROM dbo.CorporateIdentityMappings WHERE LOWER(Email) = LOWER(@Email))
                UPDATE dbo.CorporateIdentityMappings 
                SET LegalName = @RealName, 
                    AllowedCompanies = @AllowedCompanies, 
                    SystemRole = @SystemRole
                WHERE LOWER(Email) = LOWER(@Email);
            ELSE
                INSERT INTO dbo.CorporateIdentityMappings (Email, LegalName, AllowedCompanies, SystemRole) 
                VALUES (@Email, @RealName, @AllowedCompanies, @SystemRole);";

                await connection.ExecuteAsync(upsertIdentitySql, new
                {
                    Email = email,
                    RealName = realName,
                    AllowedCompanies = allowedCompanies,
                    SystemRole = systemRole
                });

                // 2. Sync to AppUsers
                string upsertAppUsersSql = @"
            IF EXISTS (SELECT 1 FROM dbo.AppUsers WHERE LOWER(Email) = LOWER(@Email))
                UPDATE dbo.AppUsers 
                SET AllowedCompanies = @AllowedCompanies, 
                    IsAdmin = @IsAdmin, 
                    RealName = @RealName 
                WHERE LOWER(Email) = LOWER(@Email);
            ELSE
                INSERT INTO dbo.AppUsers (Email, RealName, AllowedCompanies, IsAdmin) 
                VALUES (@Email, @RealName, @AllowedCompanies, @IsAdmin);";

                await connection.ExecuteAsync(upsertAppUsersSql, new
                {
                    Email = email,
                    RealName = realName,
                    AllowedCompanies = allowedCompanies,
                    IsAdmin = dto.IsAdmin
                });

                // 3. Explicitly log into AdminActivityLogs
                string adminLogSql = @"
            INSERT INTO dbo.AdminActivityLogs (AdminEmail, ActionType, TargetUser, Details)
            VALUES (@AdminEmail, 'SAVE_USER', @TargetUser, @Details);";

                await connection.ExecuteAsync(adminLogSql, new
                {
                    AdminEmail = adminEmail,
                    TargetUser = email,
                    Details = $"Permissions mapped: Allowed Companies = '{allowedCompanies}', Role = '{systemRole}'"
                });

                return Ok(new { success = true, message = "User details saved and audit logged successfully." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        // 3. POST: api/SecurityAdmin/delete-user (With Audit Logging)
        [HttpPost("delete-user")]
        public async Task<IActionResult> DeleteUser([FromBody] UserDeleteDto dto)
        {
            try
            {
                if (string.IsNullOrEmpty(dto.Email))
                    return BadRequest("Target revocation profile handle unspecified.");

                using var connection = new SqlConnection(_connectionString);

                string email = dto.Email.Trim();
                string adminEmail = string.IsNullOrEmpty(dto.AdminPerformingAction) ? "SYSTEM" : dto.AdminPerformingAction.Trim();

                string deleteSql = "DELETE FROM dbo.AppUsers WHERE LOWER(Email) = LOWER(@Email);";
                await connection.ExecuteAsync(deleteSql, new { Email = email });

                // AUDIT LOG: Record user revocation to AdminActivityLogs
                string auditSql = @"
                    INSERT INTO dbo.AdminActivityLogs (AdminEmail, ActionType, TargetUser, Details)
                    VALUES (@AdminEmail, 'REVOKE_USER', @TargetUser, 'Revoked all user access permissions.')";

                await connection.ExecuteAsync(auditSql, new
                {
                    AdminEmail = adminEmail,
                    TargetUser = email
                });

                return Ok(new { success = true, message = "Access profile fully revoked from the matrix environment and activity logged." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Revocation lifecycle transaction failure: {ex.Message}");
            }
        }

        // 4. POST: api/SecurityAdmin/toggle-mirror
        [HttpPost("toggle-mirror")]
        public async Task<IActionResult> ToggleMirror([FromBody] MirrorModel model)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                await connection.ExecuteAsync(
                    "DELETE FROM dbo.AppUserImpersonation WHERE LOWER(AdminEmail) = LOWER(@AdminEmail)",
                    model
                );

                if (model.IsActive)
                {
                    await connection.ExecuteAsync(
                        "INSERT INTO dbo.AppUserImpersonation (AdminEmail, TargetMirrorCompanies, IsActiveMirror) VALUES (@AdminEmail, @TargetCompanies, 1)",
                        model
                    );
                }

                return Ok(new { success = true });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Impersonation mirroring shift malfunction: {ex.Message}");
            }
        }
    }

    // Data Transfer Objects
    // Data Transfer Objects
    public class UserSaveDto
    {
        [System.Text.Json.Serialization.JsonPropertyName("email")]
        public string Email { get; set; } = "";

        [System.Text.Json.Serialization.JsonPropertyName("realName")]
        public string RealName { get; set; } = "";

        [System.Text.Json.Serialization.JsonPropertyName("allowedCompanies")]
        public string AllowedCompanies { get; set; } = "";

        [System.Text.Json.Serialization.JsonPropertyName("isAdmin")]
        public int IsAdmin { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("adminPerformingAction")]
        public string AdminPerformingAction { get; set; } = "";
    }

    public class UserDeleteDto
    {
        [System.Text.Json.Serialization.JsonPropertyName("email")]
        public string Email { get; set; } = "";

        [System.Text.Json.Serialization.JsonPropertyName("adminPerformingAction")]
        public string AdminPerformingAction { get; set; } = "";
    }

    public class MirrorModel
    {
        [System.Text.Json.Serialization.JsonPropertyName("adminEmail")]
        public string AdminEmail { get; set; } = "";

        [System.Text.Json.Serialization.JsonPropertyName("targetCompanies")]
        public string TargetCompanies { get; set; } = "";

        [System.Text.Json.Serialization.JsonPropertyName("isActive")]
        public bool IsActive { get; set; }
    }
}