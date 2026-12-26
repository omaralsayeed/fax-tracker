using System.Linq;
using System.Threading.Tasks;
using Dapper;
using FaxTracker.Core.Data;
using Xunit;

namespace FaxTracker.Db.Tests
{
    public sealed class SchemaTests
    {
        private static readonly string[] ExpectedTables =
        {
            "attachment_chunks",
            "attachments",
            "audit_log",
            "branches",
            "daily_counters",
            "fax_recipients",
            "fax_views",
            "faxes",
            "presentations",
            "settings",
            "soldiers",
            "sources",
            "templates"
        };

        [Fact]
        public async Task Migrate_CreatesAllTables()
        {
            await using var testDb = await TestDb.CreateAsync(applySchema: false);
            await Migrator.ApplyAsync(testDb.Db, testDb.ScriptFolder);

            using var conn = await testDb.Db.OpenAsync();
            var tables = (await conn.QueryAsync<string>(
                @"SELECT table_name
                  FROM information_schema.tables
                  WHERE table_schema = DATABASE();")).OrderBy(t => t, System.StringComparer.Ordinal).ToList();

            Assert.Equal(ExpectedTables, tables);
        }

        [Fact]
        public async Task Migrate_Twice_IsNoOp()
        {
            await using var testDb = await TestDb.CreateAsync(applySchema: false);
            await Migrator.ApplyAsync(testDb.Db, testDb.ScriptFolder);
            await Migrator.ApplyAsync(testDb.Db, testDb.ScriptFolder);

            var version = await Migrator.GetSchemaVersionAsync(testDb.Db);
            Assert.Equal(Migrator.SchemaVersion, version);
        }

        [Fact]
        public async Task EventsScript_CreatesEvDischargeCleanly()
        {
            await using var testDb = await TestDb.CreateAsync();
            await Migrator.ExecuteScriptFileAsync(
                testDb.Db,
                System.IO.Path.Combine(testDb.ScriptFolder, "004_events.sql"));

            using var conn = await testDb.Db.OpenAsync();
            var count = await conn.ExecuteScalarAsync<int>(
                @"SELECT COUNT(*)
                  FROM information_schema.events
                  WHERE event_schema = DATABASE()
                    AND event_name = 'ev_discharge';");

            Assert.Equal(1, count);
        }
    }
}
