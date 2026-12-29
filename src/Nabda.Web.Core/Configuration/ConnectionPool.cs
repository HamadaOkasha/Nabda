using Microsoft.Data.SqlClient;

namespace Nabda.Configuration
{
    public static class ConnectionPool
    {
        /// <summary>
        /// A request can need a second connection while it holds one, for what must be saved or read apart. With the 100
        /// connections that are the default, 100 requests at once can each hold one and wait for another, and then the
        /// whole API stands still until they give up. This happened in the load test, just after a start.
        /// </summary>
        public const int DefaultMaxSize = 400;

        /// <summary>The same connection string, with room for this unless it says its own size. A bare name stays as it is.</summary>
        public static string WithRoom(string connectionString)
        {
            return !connectionString.Contains("=") || new SqlConnectionStringBuilder(connectionString).ShouldSerialize("Max Pool Size")
                ? connectionString
                : connectionString.TrimEnd(' ', ';') + ";Max Pool Size=" + DefaultMaxSize;
        }
    }
}
