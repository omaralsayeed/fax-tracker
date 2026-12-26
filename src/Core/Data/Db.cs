using System;
using System.Threading;
using System.Threading.Tasks;
using MySqlConnector;

namespace FaxTracker.Core.Data
{
    public sealed class Db
    {
        public Db(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new ArgumentException("Connection string cannot be empty.", nameof(connectionString));

            ConnectionString = connectionString;
        }

        public string ConnectionString { get; }

        public async Task<MySqlConnection> OpenAsync(CancellationToken cancellationToken = default)
        {
            var connection = new MySqlConnection(ConnectionString);
            try
            {
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                return connection;
            }
            catch
            {
                connection.Dispose();
                throw;
            }
        }
    }
}
