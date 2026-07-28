using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Dapper;
using OnBaseApi.Models;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace OnBaseApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class DocumentsController : ControllerBase
    {
        private readonly string _connectionString = "Server=emhub-sqldb-01;Database=OnBase;User Id=svc_sukumar;Password=Password@1;TrustServerCertificate=True;";

        // PART 1 & 2 FIXED MASTER SEACTION STORAGE VAULT COIL
        private readonly string _fileServerRoot = @"\\EMHUB-FILE-03\AP\";

        // INCOMING DATA STAGING ENTRY POINT ZONE (VIA TFS PIPELINES)
        private readonly string _legacyOutboxPath = @"C:\legacyOutboxPath";

        #region Core Combined Global Search Framework (Part 1 & Part 2 Merged)

        [HttpGet("search")]
        public async Task<IActionResult> Search([FromQuery] SearchParameters queryParams, [FromQuery] string userEmail)
        {
            try
            {
                if (string.IsNullOrEmpty(userEmail))
                    return BadRequest("User context authentication parameter email missing.");

                using var connection = new SqlConnection(_connectionString);

                var dbUser = await connection.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT TOP 1 * FROM dbo.AppUsers WHERE LOWER(Email) = LOWER(@Email)",
                    new { Email = userEmail.Trim() });

                if (dbUser == null)
                    return StatusCode(403, $"Access Denied: Account '{userEmail}' is unregistered.");

                string allowedCompanies = dbUser.AllowedCompanies ?? "";
                string mirrorSql = "SELECT TargetMirrorCompanies FROM dbo.AppUserImpersonation WHERE LOWER(AdminEmail) = LOWER(@Email) AND IsActiveMirror = 1";
                string? mirroredCompanies = await connection.QueryFirstOrDefaultAsync<string>(mirrorSql, new { Email = userEmail.Trim() });
                if (!string.IsNullOrEmpty(mirroredCompanies))
                {
                    allowedCompanies = mirroredCompanies;
                }

                // Executes the ultra-fast union procedure that filters up-front
                var results = await connection.QueryAsync<OnBaseDocument>(
                    "dbo.usp_SearchAllDocuments",
                    new
                    {
                        CompanyNumber = string.IsNullOrWhiteSpace(queryParams.CompanyNumber) ? null : queryParams.CompanyNumber.Trim(),
                        CustomerName = string.IsNullOrWhiteSpace(queryParams.CustomerName) ? null : queryParams.CustomerName.Trim(),
                        DocumentNumber = string.IsNullOrWhiteSpace(queryParams.DocumentNumber) ? null : queryParams.DocumentNumber.Trim(),
                        CustomerAccount = string.IsNullOrWhiteSpace(queryParams.CustomerAccount) ? null : queryParams.CustomerAccount.Trim(),
                        DocumentDate = string.IsNullOrWhiteSpace(queryParams.DocumentDate) ? null : queryParams.DocumentDate.Trim(),
                        NetAmount = string.IsNullOrWhiteSpace(queryParams.NetAmount) ? null : queryParams.NetAmount.Trim(),
                        GrossAmount = string.IsNullOrWhiteSpace(queryParams.GrossAmount) ? null : queryParams.GrossAmount.Trim(),
                        OurOrderNumber = string.IsNullOrWhiteSpace(queryParams.OurOrderNumber) ? null : queryParams.OurOrderNumber.Trim(),
                        CustomerOrderNumber = string.IsNullOrWhiteSpace(queryParams.CustomerOrderNumber) ? null : queryParams.CustomerOrderNumber.Trim(),
                        AllowedCompanies = string.IsNullOrWhiteSpace(allowedCompanies) ? null : allowedCompanies.Trim()
                    },
                    commandType: System.Data.CommandType.StoredProcedure
                );

                return Ok(results);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Database verification breakdown: {ex.Message}");
            }
        }
        #endregion

        #region File Streaming Actions Framework (Unified to Production Share Path)

        [HttpGet("view-pdf")]
        public IActionResult ViewPdf([FromQuery] string relativePath)
        {
            try
            {
                if (string.IsNullOrEmpty(relativePath))
                    return BadRequest("Relative file path parameter is missing.");

                // Always points to the master file server root partition structure
                string cleanRelativePath = relativePath.Replace("/", "\\").TrimStart('\\');
                string fullPath = Path.Combine(_fileServerRoot, cleanRelativePath);

                var fileStream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                return File(fileStream, "application/pdf");
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server vault access anomaly: {ex.Message} (Path targeted: '{Path.Combine(_fileServerRoot, relativePath.Replace("/", "\\").TrimStart('\\'))}')");
            }
        }

        [HttpGet("download-pdf")]
        public IActionResult DownloadPdf([FromQuery] string relativePath)
        {
            try
            {
                if (string.IsNullOrEmpty(relativePath))
                    return BadRequest("Relative file path parameter is missing.");

                string cleanRelativePath = relativePath.Replace("/", "\\").TrimStart('\\');
                string fullPath = Path.Combine(_fileServerRoot, cleanRelativePath);

                var fileStream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                return File(fileStream, "application/pdf", Path.GetFileName(fullPath));
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server vault access anomaly: {ex.Message}");
            }
        }
        #endregion

        #region Custom Swap & Sweep Lifecycle Queues Management (Part 2 Processing)

        [HttpGet("queue/{queueStatus}")]
        public async Task<IActionResult> GetQueue(string queueStatus, [FromQuery] string userEmail)
        {
            try
            {
                if (string.IsNullOrEmpty(userEmail))
                    return BadRequest("User context tracking parameters missing.");

                using var connection = new SqlConnection(_connectionString);

                var dbUser = await connection.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT IsAdmin FROM dbo.AppUsers WHERE LOWER(Email) = LOWER(@Email)",
                    new { Email = userEmail.Trim() });

                bool isAdmin = dbUser != null && (dbUser.IsAdmin is bool b ? b : dbUser.IsAdmin == 1);

                if (!isAdmin)
                {
                    return StatusCode(403, "Access Denied: Administrative configuration credentials missing.");
                }

                if (queueStatus.Trim().ToLower() == "sort queue")
                {
                    string legacyOutboxPath = _legacyOutboxPath;

                    if (Directory.Exists(legacyOutboxPath))
                    {
                        var pendingFiles = Directory.GetFiles(legacyOutboxPath, "*.*");

                        foreach (var filePath in pendingFiles)
                        {
                            string fileName = Path.GetFileName(filePath);
                            string upperName = fileName.ToUpper();

                            if (!upperName.StartsWith("CON_") && !upperName.StartsWith("INV_") &&
                                !upperName.StartsWith("INT_") && !upperName.StartsWith("PUR_") &&
                                !upperName.StartsWith("CRD_") && !upperName.StartsWith("INR_"))
                            {
                                continue;
                            }

                            bool recordExists = await connection.ExecuteScalarAsync<bool>(
                                "SELECT COUNT(1) FROM CustomDocumentQueue WHERE OriginalFileName = @Name",
                                new { Name = fileName });

                            if (!recordExists)
                            {
                                string uniqueStoredName = $"{Guid.NewGuid()}_{fileName}";

                                // Securely destinations new files straight into the production share target folder
                                string targetFileServerPath = Path.Combine(_fileServerRoot, uniqueStoredName);

                                string? targetDirectory = Path.GetDirectoryName(targetFileServerPath);
                                if (!string.IsNullOrEmpty(targetDirectory) && !Directory.Exists(targetDirectory))
                                {
                                    Directory.CreateDirectory(targetDirectory);
                                }

                                try
                                {
                                    System.IO.File.Copy(filePath, targetFileServerPath, true);
                                }
                                catch (Exception)
                                {
                                    continue;
                                }

                                string mappedTargetStatus = "Sales Invoice";
                                if (upperName.StartsWith("CRD_") || upperName.StartsWith("CON_"))
                                {
                                    mappedTargetStatus = "Credit Note";
                                }

                                string insertSql = @"
                                    INSERT INTO CustomDocumentQueue (OriginalFileName, StoredFileName, QueueStatus, CreatedAt, FilePath)
                                    VALUES (@Original, @Stored, 'Sort Queue', @Now, @DestPath);";

                                await connection.ExecuteAsync(insertSql, new
                                {
                                    Original = fileName,
                                    Stored = uniqueStoredName,
                                    Now = DateTime.Now,
                                    DestPath = uniqueStoredName // Saves the relative path signature name for the search procedure
                                });
                            }

                            try
                            {
                                if (System.IO.File.Exists(filePath))
                                {
                                    System.IO.File.Delete(filePath);
                                }
                            }
                            catch (IOException) { }
                        }
                    }
                }

                string sql = "SELECT Id, OriginalFileName AS Name, CreatedAt AS Date FROM CustomDocumentQueue WHERE LOWER(QueueStatus) = LOWER(@Status) ORDER BY CreatedAt DESC";
                var results = await connection.QueryAsync<dynamic>(sql, new { Status = queueStatus.Trim() });
                return Ok(results);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Failed to execute queue pipeline sweep transaction: {ex.Message}");
            }
        }

        [HttpPost("route")]
        public async Task<IActionResult> RouteDocument([FromBody] CustomRouteRequest request)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                string sql = "UPDATE CustomDocumentQueue SET QueueStatus = @TargetStatus WHERE Id = @Id";

                await connection.ExecuteAsync(sql, new { TargetStatus = request.TargetStatus, Id = request.DocumentId });
                return Ok(new { message = "Document successfully routed." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Routing transaction anomaly: {ex.Message}");
            }
        }
        #endregion
    }
    //new change

    public class CustomRouteRequest
    {
        public int DocumentId { get; set; }
        public string TargetStatus { get; set; } = "";
    }
}