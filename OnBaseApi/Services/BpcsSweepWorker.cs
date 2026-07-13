namespace OnBaseApi.Services;

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Hosting;

public class BpcsSweepWorker : BackgroundService
{
    private readonly string _connectionString = "Server=emhub-sqldb-01;Database=OnBase;User Id=svc_sukumar;Password=Password@1;TrustServerCertificate=True;";
    private readonly string _fileServerRoot = @"\\emhub-file-03\Onbase$\PD\Kidlington\AP\";
    private readonly string _bpcsSourceFolder = @"\\S44g9132\TESTONBASEOUTBOX";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (Directory.Exists(_bpcsSourceFolder))
                {
                    string[] files = Directory.GetFiles(_bpcsSourceFolder, "*.*");
                    foreach (string filePath in files)
                    {
                        await ProcessAndLogFileAsync(filePath);
                    }
                }
            }
            catch (Exception ex)
            {
                // Log exception to a system event log or database
                Console.WriteLine($"Sweep Error: {ex.Message}");
            }

            // Run every 5 minutes (Replicating your workflow timer)
            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        }
    }

    private async Task ProcessAndLogFileAsync(string sourceFilePath)
    {
        string fileName = Path.GetFileName(sourceFilePath);
        string uniqueName = $"{Guid.NewGuid()}_{fileName}";
        string destinationPath = Path.Combine(_fileServerRoot, uniqueName);

        try
        {
            // SWAP: Move physical file
            File.Copy(sourceFilePath, destinationPath, true);

            // SWEEP: Log metadata into SQL Server with 'Sort Queue' status
            string query = @"
                INSERT INTO CustomDocumentQueue (OriginalFileName, StoredFileName, FilePath, QueueStatus, CreatedAt)
                VALUES (@Original, @Stored, @Path, 'Sort Queue', GETDATE());";

            using (var conn = new SqlConnection(_connectionString))
            using (var cmd = new SqlCommand(query, conn))
            {
                cmd.Parameters.AddWithValue("@Original", fileName);
                cmd.Parameters.AddWithValue("@Stored", uniqueName);
                cmd.Parameters.AddWithValue("@Path", destinationPath);

                await conn.OpenAsync();
                await cmd.ExecuteNonQueryAsync();
            }

            // Delete original from BPCS outbox
            File.Delete(sourceFilePath);
        }
        catch (Exception ex)
        {
            // Handle processing failure (move to a local error folder if necessary)
            if (File.Exists(destinationPath)) File.Delete(destinationPath);
        }
    }
}