using System;
using System.IO;
using FaxTracker.Core.Data;
using Xunit;

namespace FaxTracker.Core.Tests
{
    public sealed class SqlScriptParserTests
    {
        [Fact]
        public void SplitStatements_HandlesCommentsQuotesAndDelimiters()
        {
            const string script = @"
-- leading comment
# hash comment
/* block
   comment */
CREATE TABLE t (id INT, note VARCHAR(50) DEFAULT 'a;b');
DELIMITER $$
CREATE EVENT ev_test ON SCHEDULE EVERY 1 DAY DO
BEGIN
    UPDATE t SET note = 'x$$y';
END$$
DELIMITER ;
INSERT INTO t VALUES (1, 'ok');
";

            var statements = SqlScriptParser.SplitStatements(script);

            Assert.Equal(3, statements.Count);
            Assert.StartsWith("CREATE TABLE t", statements[0]);
            Assert.Contains("'a;b'", statements[0]);
            Assert.StartsWith("CREATE EVENT ev_test", statements[1]);
            Assert.EndsWith("END", statements[1]);
            Assert.Equal("INSERT INTO t VALUES (1, 'ok')", statements[2]);
        }

        [Fact]
        public void SplitStatements_SchemaScript_Produces13CreateTableStatements()
        {
            var path = Path.Combine(AppContext.BaseDirectory, "db", "001_schema.sql");
            Assert.True(File.Exists(path), $"Expected script at {path}");

            var statements = SqlScriptParser.SplitStatements(File.ReadAllText(path));
            Assert.Equal(13, statements.Count);
            Assert.All(statements, s => Assert.StartsWith("CREATE TABLE IF NOT EXISTS ", s));
        }

        [Fact]
        public void SplitStatements_SecurityScript_ProducesRoleAndGrantsWithoutPasswords()
        {
            var path = Path.Combine(AppContext.BaseDirectory, "db", "002_security.sql");
            var content = File.ReadAllText(path);
            var statements = SqlScriptParser.SplitStatements(content);

            Assert.Contains(statements, s => s.StartsWith("CREATE ROLE IF NOT EXISTS fax_branch"));
            Assert.Contains(statements, s => s == "GRANT SELECT, INSERT ON audit_log TO 'admin'@'%'");
            Assert.DoesNotContain(statements, s => s.Contains("IDENTIFIED BY"));
            Assert.DoesNotContain(statements, s => s.Contains("UPDATE, DELETE ON audit_log"));
            Assert.DoesNotContain(statements, s => s.Contains("ALL PRIVILEGES"));
        }

        [Fact]
        public void SplitStatements_EventsScript_ParsesEventBlockAsSingleStatement()
        {
            var path = Path.Combine(AppContext.BaseDirectory, "db", "004_events.sql");
            var statements = SqlScriptParser.SplitStatements(File.ReadAllText(path));

            Assert.Equal(2, statements.Count);
            Assert.Equal("DROP EVENT IF EXISTS ev_discharge", statements[0]);
            Assert.StartsWith("CREATE EVENT ev_discharge", statements[1]);
            Assert.Contains("UPDATE soldiers", statements[1]);
            Assert.Contains("INSERT INTO audit_log", statements[1]);
        }

        [Fact]
        public void SplitStatements_BranchProcsScript_ParsesAll13ProceduresAndGrants()
        {
            var path = Path.Combine(AppContext.BaseDirectory, "db", "003_branch_procs.sql");
            var statements = SqlScriptParser.SplitStatements(File.ReadAllText(path));

            var creates = 0;
            var grants = 0;
            foreach (var sql in statements)
            {
                if (sql.StartsWith("CREATE PROCEDURE sp_branch_", StringComparison.Ordinal))
                {
                    Assert.Contains("SQL SECURITY DEFINER", sql);
                    creates++;
                }
                else if (sql.StartsWith("GRANT EXECUTE ON PROCEDURE sp_branch_", StringComparison.Ordinal))
                {
                    Assert.EndsWith("TO fax_branch", sql);
                    grants++;
                }
            }

            Assert.Equal(13, creates);
            Assert.Equal(13, grants);
        }
    }
}
