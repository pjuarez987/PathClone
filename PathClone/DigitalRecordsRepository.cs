using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Data.SqlClient;

namespace PathClone
{
    public class DigitalRecordsRepository
    {
        private readonly string _connectionString;

        public DigitalRecordsRepository(string connectionString)
        {
            _connectionString = connectionString;
        }

        public async Task<string?> GetFullRootPathAsync(int documentsCollectionId)
        {
            const string sql = @"
                SELECT rpy.[Path] + '\' + dc.FullRootPath AS FullRootPath
                FROM DigitalRecords.dbo.CustomsDeclarations cd
                INNER JOIN DigitalRecords.dbo.DocumentsCollections dc ON dc.Id = cd.Id
                INNER JOIN DigitalRecords.dbo.RelativePathsByYear rpy ON rpy.[Year] = dc.[Year]
                WHERE cd.Id = @DocumentsCollectionId";

            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            return await connection.QueryFirstOrDefaultAsync<string>(
                sql,
                new { DocumentsCollectionId = documentsCollectionId });
        }

        public async Task<string?> GetRelativePathAsync(int documentsCollectionId)
        {
            const string sql = @"
                SELECT rpy.[Path]
                FROM DigitalRecords.dbo.CustomsDeclarations cd
                INNER JOIN DigitalRecords.dbo.DocumentsCollections dc ON dc.Id = cd.Id
                INNER JOIN DigitalRecords.dbo.RelativePathsByYear rpy ON rpy.[Year] = dc.[Year]
                WHERE cd.Id = @DocumentsCollectionId";

            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            return await connection.QueryFirstOrDefaultAsync<string>(
                sql,
                new { DocumentsCollectionId = documentsCollectionId });
        }

        public async Task<string?> GetCollectionFullRootPathAsync(int documentsCollectionId)
        {
            const string sql = @"
                SELECT dc.FullRootPath
                FROM DigitalRecords.dbo.CustomsDeclarations cd
                INNER JOIN DigitalRecords.dbo.DocumentsCollections dc ON dc.Id = cd.Id
                INNER JOIN DigitalRecords.dbo.RelativePathsByYear rpy ON rpy.[Year] = dc.[Year]
                WHERE cd.Id = @DocumentsCollectionId";

            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            return await connection.QueryFirstOrDefaultAsync<string>(
                sql,
                new { DocumentsCollectionId = documentsCollectionId });
        }

        public async Task<int> UpdateFullRootPathAsync(int documentsCollectionId, string fullRootPath)
        {
            const string sql = @"
                UPDATE DigitalRecords.dbo.DocumentsCollections
                SET FullRootPath = @FullRootPath
                WHERE Id = @DocumentsCollectionId";

            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            return await connection.ExecuteAsync(
                sql,
                new { DocumentsCollectionId = documentsCollectionId, FullRootPath = fullRootPath });
        }

        public async Task<string?> GetRelativePathByYearAsync(int year)
        {
            const string sql = @"
                SELECT rpy.[Path]
                FROM DigitalRecords.dbo.RelativePathsByYear rpy
                WHERE rpy.[Year] = @Year";

            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            return await connection.QueryFirstOrDefaultAsync<string>(
                sql,
                new { Year = year });
        }

        public async Task<IEnumerable<CustomsDeclarationMatch>> FindDocumentsCollectionIdsAsync(string pedimento, string patente, string aduana)
        {
            const string sql = @"
                SELECT cd.Id, cd.Number AS Pedimento, cd.Patente, cd.Aduana, cd.Active, cd.PaymentDate
                FROM DigitalRecords.dbo.CustomsDeclarations cd
                WHERE cd.Number = @Pedimento
                  AND cd.Patente = @Patente
                  AND cd.Aduana = @Aduana
                ORDER BY cd.Active DESC, cd.Id DESC";

            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            return await connection.QueryAsync<CustomsDeclarationMatch>(
                sql,
                new { Pedimento = pedimento, Patente = patente, Aduana = aduana });
        }

        public async Task<DocumentsCollectionInfo?> GetCollectionInfoAsync(int documentsCollectionId)
        {
            const string sql = @"
                SELECT dc.FullRootPath, dc.[Year]
                FROM DigitalRecords.dbo.CustomsDeclarations cd
                INNER JOIN DigitalRecords.dbo.DocumentsCollections dc ON dc.Id = cd.Id
                INNER JOIN DigitalRecords.dbo.RelativePathsByYear rpy ON rpy.[Year] = dc.[Year]
                WHERE cd.Id = @DocumentsCollectionId";

            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            return await connection.QueryFirstOrDefaultAsync<DocumentsCollectionInfo>(
                sql,
                new { DocumentsCollectionId = documentsCollectionId });
        }
    }
}
