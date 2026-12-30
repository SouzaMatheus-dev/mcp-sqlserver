using Microsoft.Data.SqlClient;

namespace McpSqlServer.Services;

internal static class SqlErrorFormatter
{
    public static string Format(SqlException exception)
    {
        return Format(exception.Number, exception.Message);
    }

    internal static string Format(int number, string message)
    {
        message = message.Trim();
        return number switch
        {
            262 =>
                "Erro de permissão (SQL 262): " + message +
                " Dica: falta SHOWPLAN no banco. O MCP não eleva privilégio; peça GRANT SHOWPLAN ao login já autenticado.",
            300 =>
                "Erro de permissão (SQL 300): " + message +
                " Dica: falta VIEW SERVER PERFORMANCE STATE para DMVs. Use ferramentas de catálogo/plano enquanto a permissão não existir.",
            229 when message.Contains("sql_expression_dependencies", StringComparison.OrdinalIgnoreCase) =>
                "Erro de permissão (SQL 229): " + message +
                " Dica: falta SELECT em sys.sql_expression_dependencies. O MCP não contorna a permissão do login.",
            229 or 297 =>
                "Erro de permissão (SQL " + number + "): " + message +
                " Dica: verifique permissões no SQL Server ou use ferramentas de catálogo/plano.",
            137 =>
                "Erro SQL (137): " + message +
                " Dica: possível problema de montagem de consulta; atualize o pacote McpSqlServer.",
            _ => $"Erro SQL ({number}): {message}",
        };
    }
}
