using McpSqlServer.Services;
using Xunit;

namespace McpSqlServer.Tests;

public class OperationalMessageTests
{
    [Fact]
    public void Showplan_permission_is_explicit()
    {
        var text = SqlErrorFormatter.Format(262, "SHOWPLAN permission denied in database 'app'.");
        Assert.Contains("SHOWPLAN", text, StringComparison.Ordinal);
        Assert.Contains("não eleva privilégio", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Dmv_permission_is_explicit()
    {
        var text = SqlErrorFormatter.Format(300, "VIEW SERVER PERFORMANCE STATE permission was denied.");
        Assert.Contains("VIEW SERVER PERFORMANCE STATE", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Expression_dependencies_permission_is_explicit()
    {
        var text = SqlErrorFormatter.Format(229, "SELECT permission was denied on 'sql_expression_dependencies'.");
        Assert.Contains("sql_expression_dependencies", text, StringComparison.Ordinal);
    }
}
