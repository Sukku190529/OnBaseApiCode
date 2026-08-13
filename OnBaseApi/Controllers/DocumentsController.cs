using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Dapper;
using OnBaseApi.Models;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using UglyToad.PdfPig;

namespace OnBaseApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class DocumentsController : ControllerBase
    {
        private readonly string _connectionString = "Server=emhub-sqldb-01;Database=OnBase;User Id=svc_sukumar;Password=Password@1;TrustServerCertificate=True;";

        private readonly string _fileServerRoot = @"\\EMHUB-FILE-03\AP\";
        private readonly string _legacyOutboxPath = @"C:\legacyOutboxPath";

        #region Search Framework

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

                string cleanAllowedCompanies = "ALL";
                if (!string.IsNullOrWhiteSpace(allowedCompanies) && !allowedCompanies.Equals("ALL", StringComparison.OrdinalIgnoreCase))
                {
                    cleanAllowedCompanies = allowedCompanies.Replace(" ", "").Replace("Gang", "");
                }

                var searchArgs = new DynamicParameters();
                searchArgs.Add("@CompanyNumber", string.IsNullOrWhiteSpace(queryParams.CompanyNumber) ? null : queryParams.CompanyNumber.Trim());
                searchArgs.Add("@CustomerName", string.IsNullOrWhiteSpace(queryParams.CustomerName) ? null : queryParams.CustomerName.Trim());
                searchArgs.Add("@DocumentNumber", string.IsNullOrWhiteSpace(queryParams.DocumentNumber) ? null : queryParams.DocumentNumber.Trim());
                searchArgs.Add("@CustomerAccount", string.IsNullOrWhiteSpace(queryParams.CustomerAccount) ? null : queryParams.CustomerAccount.Trim());
                searchArgs.Add("@DocumentDate", string.IsNullOrWhiteSpace(queryParams.DocumentDate) ? null : queryParams.DocumentDate.Trim());
                searchArgs.Add("@NetAmount", string.IsNullOrWhiteSpace(queryParams.NetAmount) ? null : queryParams.NetAmount.Trim());
                searchArgs.Add("@GrossAmount", string.IsNullOrWhiteSpace(queryParams.GrossAmount) ? null : queryParams.GrossAmount.Trim());
                searchArgs.Add("@OurOrderNumber", string.IsNullOrWhiteSpace(queryParams.OurOrderNumber) ? null : queryParams.OurOrderNumber.Trim());
                searchArgs.Add("@CustomerOrderNumber", string.IsNullOrWhiteSpace(queryParams.CustomerOrderNumber) ? null : queryParams.CustomerOrderNumber.Trim());
                searchArgs.Add("@AllowedCompanies", cleanAllowedCompanies);

                var results = await connection.QueryAsync<OnBaseDocument>(
                    "dbo.usp_SearchAllDocuments",
                    searchArgs,
                    commandType: System.Data.CommandType.StoredProcedure
                );

                return Ok(results);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Database verification breakdown: {ex.Message} -> Inner: {ex.InnerException?.Message}");
            }
        }
        #endregion

        #region File Streaming Actions

        [HttpGet("view-pdf")]
        public IActionResult ViewPdf([FromQuery] string relativePath)
        {
            try
            {
                if (string.IsNullOrEmpty(relativePath))
                    return BadRequest("Relative file path parameter is missing.");

                string cleanRelativePath = relativePath.Replace("/", "\\").TrimStart('\\');
                string fullPath = Path.Combine(_fileServerRoot, cleanRelativePath);

                if (!System.IO.File.Exists(fullPath))
                {
                    fullPath = Path.Combine(_legacyOutboxPath, Path.GetFileName(cleanRelativePath));
                }

                var fileStream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                return File(fileStream, "application/pdf");
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server vault access anomaly: {ex.Message}");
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

                if (!System.IO.File.Exists(fullPath))
                {
                    fullPath = Path.Combine(_legacyOutboxPath, Path.GetFileName(cleanRelativePath));
                }

                var fileStream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                return File(fileStream, "application/pdf", Path.GetFileName(fullPath));
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server vault access anomaly: {ex.Message}");
            }
        }
        #endregion

        #region Lifecycle Queues Management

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

                // Clean & normalize status parameter (supports "sort queue", "sortqueue", "sort%20queue")
                string normalizedStatus = queueStatus.Trim().ToLower().Replace("%20", " ");
                if (normalizedStatus == "sortqueue") normalizedStatus = "sort queue";

                if (normalizedStatus == "sort queue")
                {
                    if (Directory.Exists(_legacyOutboxPath))
                    {
                        var pendingFiles = Directory.GetFiles(_legacyOutboxPath, "*.*");

                        foreach (var filePath in pendingFiles)
                        {
                            try
                            {
                                string originalDiskFileName = Path.GetFileName(filePath);
                                string upperName = originalDiskFileName.ToUpper();

                                // Filter for supported document prefixes
                                if (!upperName.StartsWith("CON_") && !upperName.StartsWith("INV_") &&
                                    !upperName.StartsWith("INT_") && !upperName.StartsWith("PUR_") &&
                                    !upperName.StartsWith("CRD_") && !upperName.StartsWith("INR_"))
                                {
                                    continue;
                                }

                                string dbDatabaseFileName = originalDiskFileName;
                                if (!dbDatabaseFileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                                {
                                    dbDatabaseFileName += ".pdf";
                                }

                                // Check if record already exists
                                bool recordExists = await connection.ExecuteScalarAsync<bool>(
                                    "SELECT COUNT(1) FROM CustomDocumentQueue WHERE OriginalFileName = @Name OR OriginalFileName = @RawName",
                                    new { Name = dbDatabaseFileName, RawName = originalDiskFileName });

                                if (!recordExists)
                                {
                                    string uniqueStoredName = $"{Guid.NewGuid()}_{dbDatabaseFileName}";
                                    string targetFileServerPath = Path.Combine(_fileServerRoot, uniqueStoredName);

                                    // FIX 1: Safely extract metadata using non-locking PDF stream
                                    var (netAmt, grossAmt, custOrder) = ExtractPdfMetadata(filePath);

                                    bool copySuccessful = false;
                                    try
                                    {
                                        string? targetDirectory = Path.GetDirectoryName(targetFileServerPath);
                                        if (!string.IsNullOrEmpty(targetDirectory) && !Directory.Exists(targetDirectory))
                                        {
                                            Directory.CreateDirectory(targetDirectory);
                                        }

                                        System.IO.File.Copy(filePath, targetFileServerPath, true);
                                        copySuccessful = true;
                                    }
                                    catch
                                    {
                                        uniqueStoredName = dbDatabaseFileName;
                                    }

                                    // FIX 2: Explicitly pass extracted metadata parameters into DB Insert
                                    string insertSql = @"
                                        INSERT INTO CustomDocumentQueue 
                                        (OriginalFileName, StoredFileName, QueueStatus, CreatedAt, FilePath, NetAmount, GrossAmount, CustomerOrderNumber)
                                        VALUES (@Original, @Stored, 'Sort Queue', @Now, @DestPath, @Net, @Gross, @CustOrder);";

                                    await connection.ExecuteAsync(insertSql, new
                                    {
                                        Original = dbDatabaseFileName,
                                        Stored = uniqueStoredName,
                                        Now = DateTime.Now,
                                        DestPath = uniqueStoredName,
                                        Net = netAmt,
                                        Gross = grossAmt,
                                        CustOrder = custOrder
                                    });

                                    // FIX 3: Force release file handle memory before deleting staging PDF
                                    GC.Collect();
                                    GC.WaitForPendingFinalizers();

                                    if (copySuccessful && System.IO.File.Exists(filePath))
                                    {
                                        try { System.IO.File.Delete(filePath); } catch (IOException) { }
                                    }
                                }
                            }
                            catch
                            {
                                // Skip single bad file
                            }
                        }
                    }
                }

                string sql = "SELECT Id, OriginalFileName AS Name, CreatedAt AS Date FROM CustomDocumentQueue WHERE LOWER(QueueStatus) = LOWER(@Status) ORDER BY CreatedAt DESC";
                var results = await connection.QueryAsync<dynamic>(sql, new { Status = normalizedStatus });
                return Ok(results);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Queue execution anomaly: {ex.Message}");
            }
        }

        [HttpPost("route")]
        public async Task<IActionResult> RouteDocument([FromBody] CustomRouteRequest request)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                string currentFileName = await connection.QueryFirstOrDefaultAsync<string>(
                    "SELECT OriginalFileName FROM CustomDocumentQueue WHERE Id = @Id",
                    new { Id = request.DocumentId }) ?? "";

                string upperName = currentFileName.ToUpper();
                string finalTargetStatus = "Sales Invoice";

                if (upperName.StartsWith("INV_") || upperName.StartsWith("INT_")) finalTargetStatus = "Sales Invoice";
                else if (upperName.StartsWith("PUR_")) finalTargetStatus = "Purchase Order";
                else if (upperName.StartsWith("CRD_")) finalTargetStatus = "Credit Note";
                else if (upperName.StartsWith("INR_")) finalTargetStatus = "Indian Invoice";
                else if (upperName.StartsWith("CON_")) finalTargetStatus = "Consolidated Invoice";

                string sql = "UPDATE CustomDocumentQueue SET QueueStatus = @TargetStatus WHERE Id = @Id";
                await connection.ExecuteAsync(sql, new { TargetStatus = finalTargetStatus, Id = request.DocumentId });

                return Ok(new { message = $"Document successfully routed to {finalTargetStatus}." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Routing transaction anomaly: {ex.Message}");
            }
        }

        [HttpPost("sort-all")]
        public async Task<IActionResult> SortAllDocuments()
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                int newlyIngestedCount = 0;

                if (Directory.Exists(_legacyOutboxPath))
                {
                    var pendingFiles = Directory.GetFiles(_legacyOutboxPath, "*.*");

                    foreach (var filePath in pendingFiles)
                    {
                        try
                        {
                            string originalDiskFileName = Path.GetFileName(filePath);
                            string upperName = originalDiskFileName.ToUpper();

                            // 1. Filter supported prefixes
                            if (!upperName.StartsWith("CON_") && !upperName.StartsWith("INV_") &&
                                !upperName.StartsWith("INT_") && !upperName.StartsWith("PUR_") &&
                                !upperName.StartsWith("CRD_") && !upperName.StartsWith("INR_"))
                            {
                                continue;
                            }

                            string dbDatabaseFileName = originalDiskFileName;
                            if (!dbDatabaseFileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                            {
                                dbDatabaseFileName += ".pdf";
                            }

                            // 2. Determine Lifecycle Status
                            string targetStatus = "Sales Invoice";
                            if (upperName.StartsWith("INV_") || upperName.StartsWith("INT_")) targetStatus = "Sales Invoice";
                            else if (upperName.StartsWith("PUR_")) targetStatus = "Purchase Order";
                            else if (upperName.StartsWith("CRD_")) targetStatus = "Credit Note";
                            else if (upperName.StartsWith("INR_")) targetStatus = "Indian Invoice";
                            else if (upperName.StartsWith("CON_")) targetStatus = "Consolidated Invoice";

                            // 3. Check if record exists in SQL
                            bool recordExists = await connection.ExecuteScalarAsync<bool>(
                                "SELECT COUNT(1) FROM CustomDocumentQueue WHERE OriginalFileName = @Name OR OriginalFileName = @RawName",
                                new { Name = dbDatabaseFileName, RawName = originalDiskFileName });

                            string uniqueStoredName = $"{Guid.NewGuid()}_{dbDatabaseFileName}";
                            string targetFileServerPath = Path.Combine(_fileServerRoot, uniqueStoredName);

                            // 4. Extract PDF metadata before stream closes
                            var (netAmt, grossAmt, custOrder) = ExtractPdfMetadata(filePath);

                            // 5. Copy file to file server if not already present
                            bool copySuccessful = false;
                            try
                            {
                                string? targetDirectory = Path.GetDirectoryName(targetFileServerPath);
                                if (!string.IsNullOrEmpty(targetDirectory) && !Directory.Exists(targetDirectory))
                                {
                                    Directory.CreateDirectory(targetDirectory);
                                }

                                System.IO.File.Copy(filePath, targetFileServerPath, true);
                                copySuccessful = true;
                            }
                            catch (Exception copyEx)
                            {
                                Console.WriteLine($"Copy error for {originalDiskFileName}: {copyEx.Message}");
                            }

                            // 6. Insert into SQL if missing
                            if (!recordExists && copySuccessful)
                            {
                                string insertSql = @"
                            INSERT INTO CustomDocumentQueue 
                            (OriginalFileName, StoredFileName, QueueStatus, CreatedAt, FilePath, NetAmount, GrossAmount, CustomerOrderNumber)
                            VALUES (@Original, @Stored, @TargetStatus, @Now, @DestPath, @Net, @Gross, @CustOrder);";

                                await connection.ExecuteAsync(insertSql, new
                                {
                                    Original = dbDatabaseFileName,
                                    Stored = uniqueStoredName,
                                    TargetStatus = targetStatus,
                                    Now = DateTime.Now,
                                    DestPath = uniqueStoredName,
                                    Net = netAmt,
                                    Gross = grossAmt,
                                    CustOrder = custOrder
                                });

                                newlyIngestedCount++;
                            }

                            // 7. CLEANUP: Delete staging file unconditionally once moved/indexed
                            GC.Collect();
                            GC.WaitForPendingFinalizers();

                            if (System.IO.File.Exists(filePath))
                            {
                                System.IO.File.Delete(filePath);
                            }
                        }
                        catch (Exception fileEx)
                        {
                            Console.WriteLine($"Failed processing file {filePath}: {fileEx.Message}");
                        }
                    }
                }

                // 8. Update any records currently sitting under 'Sort Queue' in SQL
                string updateSql = @"
            UPDATE CustomDocumentQueue
            SET QueueStatus = CASE 
                WHEN UPPER(OriginalFileName) LIKE 'INV_%' OR UPPER(OriginalFileName) LIKE 'INT_%' THEN 'Sales Invoice'
                WHEN UPPER(OriginalFileName) LIKE 'PUR_%' THEN 'Purchase Order'
                WHEN UPPER(OriginalFileName) LIKE 'CRD_%' THEN 'Credit Note'
                WHEN UPPER(OriginalFileName) LIKE 'INR_%' THEN 'Indian Invoice'
                WHEN UPPER(OriginalFileName) LIKE 'CON_%' THEN 'Consolidated Invoice'
                ELSE 'Sales Invoice'
            END
            WHERE LOWER(QueueStatus) IN ('sort queue', 'sortqueue');";

                int existingUpdatedCount = await connection.ExecuteAsync(updateSql);
                int totalProcessed = newlyIngestedCount + existingUpdatedCount;

                return Ok(new { message = $"Successfully processed and sorted {totalProcessed} documents.", count = totalProcessed });
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Batch sorting transaction exception: {ex.Message}");
            }
        }

        #endregion

        #region PDF Metadata Extractor Engine
        private (decimal? netAmount, decimal? grossAmount, string custOrder) ExtractPdfMetadata(string filePath)
        {
            decimal? netAmount = null;
            decimal? grossAmount = null;
            string custOrder = null;

            try
            {
                if (!System.IO.File.Exists(filePath)) return (netAmount, grossAmount, custOrder);

                // Open via FileStream with FileShare.ReadWrite to avoid locking file on disk
                using (var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var pdf = PdfDocument.Open(fileStream))
                {
                    var pageTexts = new List<string>();
                    foreach (var page in pdf.GetPages())
                    {
                        var words = page.GetWords().Select(w => w.Text);
                        pageTexts.Add(string.Join(" ", words));
                    }

                    string fullText = string.Join("\n", pageTexts);

                    // 1. EXTRACT CUSTOMER ORDER NUMBER
                    int orderIndex = fullText.IndexOf("Customer Order Number", StringComparison.OrdinalIgnoreCase);
                    if (orderIndex != -1)
                    {
                        string remainingText = fullText.Substring(orderIndex + "Customer Order Number".Length)
                                                       .Replace(":", "")
                                                       .Trim();

                        string[] knownNextLabels = new[]
                        {
                            "Invoice Date", "Due Date", "Payment Terms",
                            "Customer Registration", "Customer TAX", "Page", "Delivery"
                        };

                        int earliestNextLabel = remainingText.Length;
                        foreach (var label in knownNextLabels)
                        {
                            int labelIdx = remainingText.IndexOf(label, StringComparison.OrdinalIgnoreCase);
                            if (labelIdx != -1 && labelIdx < earliestNextLabel)
                            {
                                earliestNextLabel = labelIdx;
                            }
                        }

                        string extractedOrder = remainingText.Substring(0, earliestNextLabel).Trim();

                        if (!string.IsNullOrWhiteSpace(extractedOrder))
                        {
                            custOrder = extractedOrder.Length > 100 ? extractedOrder.Substring(0, 100) : extractedOrder;
                        }
                    }

                    if (string.IsNullOrEmpty(custOrder))
                    {
                        var onMatch = System.Text.RegularExpressions.Regex.Match(fullText, @"Your\s+O\.N\s*-?\s*([^\r\n\t]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        if (onMatch.Success)
                        {
                            string rawVal = onMatch.Groups[1].Value.Trim();
                            int spaceIdx = rawVal.IndexOf("  ");
                            if (spaceIdx > 0) rawVal = rawVal.Substring(0, spaceIdx).Trim();
                            custOrder = rawVal.Length > 100 ? rawVal.Substring(0, 100) : rawVal;
                        }
                    }

                    // 2. EXTRACT NET AMOUNT
                    var subtotalMatch = System.Text.RegularExpressions.Regex.Match(
                        fullText,
                        @"\bSubtotal\b\s*:?\s*([\d\.\,]+)",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase
                    );

                    if (subtotalMatch.Success && decimal.TryParse(subtotalMatch.Groups[1].Value.Replace(",", ""), out decimal parsedNet))
                    {
                        netAmount = parsedNet;
                    }

                    // 3. EXTRACT GROSS AMOUNT
                    var totalMatches = System.Text.RegularExpressions.Regex.Matches(
                        fullText,
                        @"\bTotal\b\s*:?\s*([\d\.\,]+)",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase
                    );

                    foreach (System.Text.RegularExpressions.Match m in totalMatches)
                    {
                        if (decimal.TryParse(m.Groups[1].Value.Replace(",", ""), out decimal parsedGross))
                        {
                            if (parsedGross < 1000000)
                            {
                                grossAmount = parsedGross;
                            }
                        }
                    }
                }
            }
            catch
            {
                // Gracefully ignore unreadable files
            }

            return (netAmount, grossAmount, custOrder);
        }
        #endregion
    }

    public class CustomRouteRequest
    {
        public int DocumentId { get; set; }
        public string TargetStatus { get; set; } = "";
    }
}