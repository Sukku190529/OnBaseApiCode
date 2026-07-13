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

                // Fetch all columns from your corporate AppUsers matrix table
                var users = await connection.QueryAsync<dynamic>(
                    "SELECT UserID, Email, RealName, AllowedCompanies, IsAdmin, Username FROM dbo.AppUsers ORDER BY RealName ASC");

                return Ok(users);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Failed to retrieve security matrix database ledger: {ex.Message}");
            }
        }

        // 2. POST: api/SecurityAdmin/save-user
        // 2. POST: api/SecurityAdmin/save-user
        // 2. POST: api/SecurityAdmin/save-user
        [HttpPost("save-user")]
        public async Task<IActionResult> SaveUser([FromBody] UserFormModel model)
        {
            try
            {
                if (string.IsNullOrEmpty(model.email))
                    return BadRequest("User identification handle context missing.");

                using var connection = new SqlConnection(_connectionString);

                string sql = @"
                    IF EXISTS(SELECT 1 FROM dbo.AppUsers WHERE LOWER(Email) = LOWER(@Email))
                        UPDATE dbo.AppUsers 
                        SET AllowedCompanies = @AllowedCompanies, IsAdmin = @IsAdmin, RealName = @RealName 
                        WHERE LOWER(Email) = LOWER(@Email)
                    ELSE
                        INSERT INTO dbo.AppUsers (Email, RealName, AllowedCompanies, IsAdmin) 
                        VALUES (@Email, @RealName, @AllowedCompanies, @IsAdmin);";

                // Explicit param expansion prevents Dapper reflection binding loops
                await connection.ExecuteAsync(sql, new
                {
                    Email = model.email.Trim(),
                    RealName = string.IsNullOrEmpty(model.realName) ? "Unknown User" : model.realName.Trim(),
                    AllowedCompanies = string.IsNullOrEmpty(model.allowedCompanies) ? "ALL" : model.allowedCompanies.Trim(),
                    IsAdmin = model.isAdmin
                });

                return Ok(new { success = true, message = "Matrix configuration token successfully synchronized." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Identity persistence vault execution anomaly: {ex.Message}");
            }
        }

        // 3. POST: api/SecurityAdmin/delete-user
        [HttpPost("delete-user")]
        public async Task<IActionResult> DeleteUser([FromBody] DeleteUserModel model)
        {
            try
            {
                if (string.IsNullOrEmpty(model.Email))
                    return BadRequest("Target revocation profile handle unspecified.");

                using var connection = new SqlConnection(_connectionString);

                string deleteSql = "DELETE FROM dbo.AppUsers WHERE LOWER(Email) = LOWER(@Email);";
                await connection.ExecuteAsync(deleteSql, new { Email = model.Email.Trim() });

                return Ok(new { message = "Access profile fully revoked from the matrix environment.", success = true });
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

    // Data Transfer Objects reflecting incoming payload schemas from React state
    // Streamlined Data Transfer Object matching the native camelCase keys sent from React
    public class UserFormModel
    {
        public string email { get; set; } = "";
        public string realName { get; set; } = "";
        public string allowedCompanies { get; set; } = "";
        public int isAdmin { get; set; }
    }
    public class DeleteUserModel
    {
        public string Email { get; set; } = "";
    }

    public class MirrorModel
    {
        public string AdminEmail { get; set; } = "";
        public string TargetCompanies { get; set; } = "";
        public bool IsActive { get; set; }
    }
}