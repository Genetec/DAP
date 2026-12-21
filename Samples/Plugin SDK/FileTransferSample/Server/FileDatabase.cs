// Copyright 2025 Genetec Inc.
// Licensed under the Apache License, Version 2.0

using Genetec.Dap.CodeSamples.Properties;
using Genetec.Sdk.Plugin;
using Microsoft.Data.SqlClient;
using System;
using System.Data;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Genetec.Dap.CodeSamples.Server;

internal sealed class FileDatabase : DatabaseManager
{
    private DatabaseConfiguration m_configuration;

    public override void SetDatabaseInformation(DatabaseConfiguration configuration) =>
        m_configuration = configuration;

    public override string GetSpecificCreationScript(string databaseName) => Resources.CreationScript;

    private SqlConnection CreateConnection()
    {
        DatabaseConfiguration configuration = m_configuration;

        if (configuration == null)
            throw new InvalidOperationException("The plugin has not received its database configuration.");

        return configuration.CreateSqlDatabaseConnection();
    }

    public async Task<bool> HasMatchingChecksumAsync(string fileName, byte[] checksum, CancellationToken token)
    {
        using SqlConnection connection = CreateConnection();
        using var command = connection.CreateCommand();

        command.CommandText = "SELECT 1 FROM dbo.UploadedFile WHERE FileName = @name AND Checksum = @checksum";

        command.Parameters.Add("@name", SqlDbType.NVarChar, Transfer.MaxFileNameLength).Value = fileName;
        command.Parameters.Add("@checksum", SqlDbType.Binary, Transfer.ChecksumLength).Value = checksum;

        await connection.OpenAsync(token).ConfigureAwait(false);

        return await command.ExecuteScalarAsync(token).ConfigureAwait(false) != null;
    }

    public async Task SaveAsync(string fileName, byte[] checksum, Stream content, CancellationToken token)
    {
        using SqlConnection connection = CreateConnection();
        using var command = connection.CreateCommand();

        command.CommandText = @"UPDATE dbo.UploadedFile WITH (UPDLOCK, SERIALIZABLE)
            SET FileName = @name, Content = @content, Checksum = @checksum WHERE FileName = @name;
            IF @@ROWCOUNT = 0
                INSERT INTO dbo.UploadedFile (FileName, Content, Checksum) VALUES (@name, @content, @checksum);";

        command.Parameters.Add("@name", SqlDbType.NVarChar, Transfer.MaxFileNameLength).Value = fileName;
        command.Parameters.Add("@content", SqlDbType.VarBinary, -1).Value = content;
        command.Parameters.Add("@checksum", SqlDbType.Binary, Transfer.ChecksumLength).Value = checksum;

        await connection.OpenAsync(token).ConfigureAwait(false);

        using var transaction = connection.BeginTransaction();
        command.Transaction = transaction;

        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);

        token.ThrowIfCancellationRequested();
        transaction.Commit();
    }

    public async Task<bool> DeleteAsync(DeleteFileRequest request, CancellationToken token)
    {
        using SqlConnection connection = CreateConnection();
        using var command = connection.CreateCommand();

        command.CommandText = "DELETE FROM dbo.UploadedFile WHERE FileName = @name AND Checksum = @checksum";

        command.Parameters.Add("@name", SqlDbType.NVarChar, Transfer.MaxFileNameLength).Value = request.FileName;
        command.Parameters.Add("@checksum", SqlDbType.Binary, Transfer.ChecksumLength).Value = request.Checksum;

        await connection.OpenAsync(token).ConfigureAwait(false);

        return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false) == 1;
    }

    public async Task<DataTable> ListFilesAsync()
    {
        using SqlConnection connection = CreateConnection();
        using var command = connection.CreateCommand();

        command.CommandText = "SELECT FileName, DATALENGTH(Content) AS FileLength, Checksum FROM dbo.UploadedFile ORDER BY FileName";

        await connection.OpenAsync().ConfigureAwait(false);

        using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);

        var files = new DataTable("Files");
        files.Load(reader);

        return files;
    }

    public async Task<DownloadPart> ReadPartAsync(DownloadPartRequest request, CancellationToken token)
    {
        using SqlConnection connection = CreateConnection();
        using var command = connection.CreateCommand();

        command.CommandText = @"SELECT DATALENGTH(Content) AS FileLength, Checksum,
            SUBSTRING(Content, @offset + 1, @count) AS Bytes
            FROM dbo.UploadedFile WHERE FileName = @name";

        command.Parameters.Add("@name", SqlDbType.NVarChar, Transfer.MaxFileNameLength).Value = request.FileName;
        command.Parameters.Add("@offset", SqlDbType.BigInt).Value = request.Offset;
        command.Parameters.Add("@count", SqlDbType.Int).Value = Transfer.PartSize;

        await connection.OpenAsync(token).ConfigureAwait(false);

        using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);

        if (!await reader.ReadAsync(token).ConfigureAwait(false))
            throw new FileNotFoundException("No uploaded file has that name.");

        return new DownloadPart
        {
            FileLength = reader.GetInt64(0),
            Checksum = reader.GetFieldValue<byte[]>(1),
            Bytes = reader.GetFieldValue<byte[]>(2)
        };
    }
}
