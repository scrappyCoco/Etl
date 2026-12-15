using System.Data;
using System.Diagnostics;
using Microsoft.Data.SqlClient;

/// <summary>
/// Provides SQL Server database connectivity and execution capabilities for source database operations.
/// </summary>
/// <remarks>
/// This implementation uses ADO.NET with asynchronous operations for efficient data retrieval.
/// </remarks>
public class SqlServerTargetDb(string connectionString) : ITargetDb
{
    /// <summary>
    /// Underlying SQL connection used for all database operations.
    /// </summary>
    private SqlConnection? _connection;

    /// <summary>
    /// Transaction context for maintaining atomic operations across multiple database calls.
    /// </summary>
    private SqlTransaction? _transaction;

    /// <inheritdoc />
    public async Task<int> BulkInsertAsync(string tableName, IDataReader dataReader)
    {
        using SqlBulkCopy bulkCopyToTempTable = new(_connection, SqlBulkCopyOptions.Default, _transaction)
        {
            DestinationTableName = tableName
        };
        await bulkCopyToTempTable.WriteToServerAsync(dataReader);
        return bulkCopyToTempTable.RowsCopied;
    }

    /// <inheritdoc />
    public async Task CloseConnectionAsync()
    {
        await Task.CompletedTask;
        Trace.Assert(_connection != null);
        Trace.Assert(_transaction != null);
        _transaction.Commit();
        _connection.Close();
        _connection.Dispose();
        _connection = null;
        _transaction = null;
    }

    /// <inheritdoc />
    public async Task ExecuteAsync(string sql)
    {
        SqlCommand sqlCommand = new(sql, _connection, _transaction);
        await sqlCommand.ExecuteNonQueryAsync();
    }

    /// <inheritdoc />
    public async Task ExecuteReaderAsync(string sql, Func<IDataReader, Task> asyncConsumer)
    {
        using SqlCommand sourceCommand = new(sql, _connection, _transaction);
        using IDataReader sourceDataReader = await sourceCommand.ExecuteReaderAsync();
        await asyncConsumer.Invoke(sourceDataReader);
    }

    /// <inheritdoc />
    public async Task<DateTime?> GetLastOffsetAsync(string etlName)
    {
        using SqlCommand selectLastOffsetCommand = new(
            @"SELECT TOP (1) TABLE_SYNC_TIME
            FROM dbo.TABLE_SYNC
            WHERE TABLE_SYNC_LABEL = @EtlName;", _connection, _transaction);

        selectLastOffsetCommand.Parameters.AddWithValue("@EtlName", etlName);

        var val = await selectLastOffsetCommand.ExecuteScalarAsync();
        DateTime? offset = val == DBNull.Value ? null : (DateTime?)val;

        return offset;
    }

    /// <inheritdoc />
    public async Task OpenConnectionAsync()
    {
        _connection = new SqlConnection(connectionString);
        _connection.Open();
        _transaction = _connection.BeginTransaction();
        await Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task SaveLastOffsetAsync(string etlName, DateTime lastOffset, string sourceTable, string batchColumn)
    {
        using SqlCommand insertLastOffsetCommand = new(
            @"MERGE dbo.TABLE_SYNC AS Target
              USING (SELECT @EtlName AS TABLE_SYNC_LABEL,
                            @SourceTable AS TABLE_SYNC_SOURCE,
                            @BatchColumn AS TABLE_SYNC_COLUMN,
                            @LastOffset AS TABLE_SYNC_TIME,
                            (SELECT ISNULL(MAX(TABLE_SYNC_ID), 0) + 1 FROM dbo.TABLE_SYNC WITH (TABLOCKX, HOLDLOCK)) AS TABLE_SYNC_ID) AS Source
              ON Source.TABLE_SYNC_LABEL = Target.TABLE_SYNC_LABEL
              WHEN NOT MATCHED THEN INSERT (TABLE_SYNC_ID, TABLE_SYNC_LABEL, TABLE_SYNC_SOURCE, TABLE_SYNC_TARGET, TABLE_SYNC_COLUMN, TABLE_SYNC_TIME)
                                    VALUES (Source.TABLE_SYNC_ID, Source.TABLE_SYNC_LABEL, Source.TABLE_SYNC_SOURCE, @EtlName, Source.TABLE_SYNC_COLUMN, Source.TABLE_SYNC_TIME)
              WHEN MATCHED THEN UPDATE SET TABLE_SYNC_TIME = Source.TABLE_SYNC_TIME;",
            _connection, _transaction);

        insertLastOffsetCommand.Parameters.AddWithValue("@EtlName", etlName);
        insertLastOffsetCommand.Parameters.AddWithValue("@SourceTable", sourceTable);
        insertLastOffsetCommand.Parameters.AddWithValue("@BatchColumn", batchColumn);
        insertLastOffsetCommand.Parameters.Add(new SqlParameter
        {
            ParameterName = "@LastOffset",
            Value = lastOffset, 
            SqlDbType = SqlDbType.DateTime2,
            Precision = 3
        });

        await insertLastOffsetCommand.ExecuteNonQueryAsync();
    }
}