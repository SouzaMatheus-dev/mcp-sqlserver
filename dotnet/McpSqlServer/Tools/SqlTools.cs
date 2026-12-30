using System.ComponentModel;
using System.Text;
using Microsoft.Data.SqlClient;
using ModelContextProtocol.Server;
using McpSqlServer.Services;

namespace McpSqlServer.Tools;

[McpServerToolType]
public sealed class SqlTools(McpConfig config, SqlExecutor executor)
{
    [McpServerTool, Description("Mostra o login Windows, usuário de banco, banco atual e servidor.")]
    public string UsuarioConectado()
    {
        var modo = config.ReadOnly ? "somente_leitura" : "leitura_escrita";
        return executor.Execute(
            "SELECT SUSER_SNAME() AS login_windows, USER_NAME() AS usuario_banco, " +
            "DB_NAME() AS banco_atual, @@SERVERNAME AS servidor, @modo AS modo_mcp",
            parameters: [new SqlParameter("@modo", modo)]);
    }

    [McpServerTool, Description("Lista bancos de dados visíveis para o usuário de rede conectado.")]
    public string ListarBancos()
    {
        var result = executor.Execute(
            "SELECT name, state_desc, recovery_model_desc FROM sys.databases ORDER BY name",
            database: "master");
        return result.Contains("truncado", StringComparison.OrdinalIgnoreCase)
            ? result
            : result;
    }

    [McpServerTool, Description("Lista apenas tabelas base (não inclui views).")]
    public string ListarTabelas(string database = "", string schema = "")
    {
        var sql = """
            SELECT TABLE_SCHEMA, TABLE_NAME
            FROM INFORMATION_SCHEMA.TABLES
            WHERE TABLE_TYPE = 'BASE TABLE'
            """;
        var parameters = new List<SqlParameter>();
        if (!string.IsNullOrWhiteSpace(schema))
        {
            sql += " AND TABLE_SCHEMA = @schema";
            parameters.Add(new SqlParameter("@schema", schema));
        }
        sql += " ORDER BY TABLE_SCHEMA, TABLE_NAME";
        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database, parameters.ToArray());
    }

    [McpServerTool, Description("Lista views disponíveis para leitura no banco.")]
    public string ListarViews(string database = "", string schema = "")
    {
        var sql = """
            SELECT TABLE_SCHEMA, TABLE_NAME
            FROM INFORMATION_SCHEMA.VIEWS
            """;
        var parameters = new List<SqlParameter>();
        if (!string.IsNullOrWhiteSpace(schema))
        {
            sql += " WHERE TABLE_SCHEMA = @schema";
            parameters.Add(new SqlParameter("@schema", schema));
        }
        sql += " ORDER BY TABLE_SCHEMA, TABLE_NAME";
        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database, parameters.ToArray());
    }

    [McpServerTool, Description("Lista stored procedures e functions visíveis (somente metadados).")]
    public string ListarProcedures(string database = "", string schema = "")
    {
        var sql = """
            SELECT
                SCHEMA_NAME(o.schema_id) AS schema_name,
                o.name AS object_name,
                o.type_desc AS tipo,
                o.create_date,
                o.modify_date
            FROM sys.objects o
            WHERE o.type IN ('P', 'PC', 'FN', 'IF', 'TF')
            """;
        var parameters = new List<SqlParameter>();
        if (!string.IsNullOrWhiteSpace(schema))
        {
            sql += " AND SCHEMA_NAME(o.schema_id) = @schema";
            parameters.Add(new SqlParameter("@schema", schema));
        }
        sql += " ORDER BY schema_name, object_name";
        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database, parameters.ToArray());
    }

    [McpServerTool, Description("Mostra colunas, tipos, nulabilidade e chave primária de uma tabela.")]
    public string DescreverTabela(string tabela, string database = "", string schema = "dbo")
    {
        const string sql = """
            SELECT
                c.COLUMN_NAME,
                c.DATA_TYPE,
                c.CHARACTER_MAXIMUM_LENGTH AS tamanho,
                c.IS_NULLABLE,
                c.COLUMN_DEFAULT,
                CASE WHEN pk.COLUMN_NAME IS NOT NULL THEN 'PK' ELSE '' END AS chave
            FROM INFORMATION_SCHEMA.COLUMNS c
            LEFT JOIN (
                SELECT ku.TABLE_SCHEMA, ku.TABLE_NAME, ku.COLUMN_NAME
                FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS tc
                JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE ku
                    ON tc.CONSTRAINT_NAME = ku.CONSTRAINT_NAME
                WHERE tc.CONSTRAINT_TYPE = 'PRIMARY KEY'
            ) pk ON pk.TABLE_SCHEMA = c.TABLE_SCHEMA
                AND pk.TABLE_NAME = c.TABLE_NAME
                AND pk.COLUMN_NAME = c.COLUMN_NAME
            WHERE c.TABLE_NAME = @tabela AND c.TABLE_SCHEMA = @schema
            ORDER BY c.ORDINAL_POSITION
            """;
        return executor.Execute(
            sql,
            string.IsNullOrWhiteSpace(database) ? null : database,
            new SqlParameter("@tabela", tabela),
            new SqlParameter("@schema", schema));
    }

    [McpServerTool, Description("Mostra colunas e tipos de uma view.")]
    public string DescreverView(string view, string database = "", string schema = "dbo")
    {
        const string sql = """
            SELECT
                c.COLUMN_NAME,
                c.DATA_TYPE,
                c.CHARACTER_MAXIMUM_LENGTH AS tamanho,
                c.IS_NULLABLE
            FROM INFORMATION_SCHEMA.COLUMNS c
            JOIN INFORMATION_SCHEMA.VIEWS v
                ON v.TABLE_SCHEMA = c.TABLE_SCHEMA
                AND v.TABLE_NAME = c.TABLE_NAME
            WHERE c.TABLE_NAME = @view AND c.TABLE_SCHEMA = @schema
            ORDER BY c.ORDINAL_POSITION
            """;
        var result = executor.Execute(
            sql,
            string.IsNullOrWhiteSpace(database) ? null : database,
            new SqlParameter("@view", view),
            new SqlParameter("@schema", schema));
        return result.Contains("(0 linha", StringComparison.Ordinal)
            ? $"Objeto não encontrado: view [{schema}].[{view}]."
            : result;
    }

    [McpServerTool, Description("Mostra parâmetros, tipos e direção de uma procedure ou function.")]
    public string DescreverProcedure(string procedure, string database = "", string schema = "dbo")
    {
        const string sql = """
            SELECT
                p.name AS parametro,
                TYPE_NAME(p.user_type_id) AS tipo,
                p.max_length,
                p.is_output,
                p.has_default_value,
                p.default_value
            FROM sys.objects o
            JOIN sys.parameters p ON p.object_id = o.object_id
            WHERE o.name = @procedure
              AND SCHEMA_NAME(o.schema_id) = @schema
              AND o.type IN ('P', 'PC', 'FN', 'IF', 'TF')
            ORDER BY p.parameter_id
            """;
        var result = executor.Execute(
            sql,
            string.IsNullOrWhiteSpace(database) ? null : database,
            new SqlParameter("@procedure", procedure),
            new SqlParameter("@schema", schema));
        return result.Contains("(0 linha", StringComparison.Ordinal)
            ? $"Objeto não encontrado: procedure/function [{schema}].[{procedure}]."
            : result;
    }

    [McpServerTool, Description("Uma chamada: existência, definição, dependências e índices do objeto. Use antes de descrever e listar em separado.")]
    public string DiagnosticarObjeto(string objeto, string database = "", string schema = "dbo")
    {
        if (!IsSafeIdentifier(schema) || !IsSafeIdentifier(objeto))
        {
            return "Bloqueado: schema e objeto devem conter apenas letras, números e underscore.";
        }

        var definicao = ObterDefinicaoSql(objeto, database, schema);
        var tabela = DescreverTabela(objeto, database, schema);
        var deps = ListarDependencias(objeto, database, schema);
        var indices = ListarIndices(database, schema, objeto);
        var existe = !definicao.Contains("não encontrado", StringComparison.OrdinalIgnoreCase) ||
                     !tabela.Contains("(0 linha", StringComparison.Ordinal);
        return
            "tool=diagnosticar_objeto" + Environment.NewLine +
            "verdict=" + (existe ? "FOUND" : "NOT_FOUND") + Environment.NewLine +
            "objeto=[" + schema + "].[" + objeto + "]" + Environment.NewLine +
            "next=" + (existe ? "aprofundar só a seção necessária" : "buscar_objeto pelo nome") + Environment.NewLine +
            Environment.NewLine + "=== definicao ===" + Environment.NewLine + definicao + Environment.NewLine +
            Environment.NewLine + "=== tabela ===" + Environment.NewLine + tabela + Environment.NewLine +
            Environment.NewLine + "=== dependencias ===" + Environment.NewLine + deps + Environment.NewLine +
            Environment.NewLine + "=== indices ===" + Environment.NewLine + indices;
    }

    [McpServerTool, Description("Retorna o script SQL de uma view, procedure ou function.")]
    public string ObterDefinicaoSql(string objeto, string database = "", string schema = "dbo", string tipo = "")
    {
        var sql = """
            SELECT
                SCHEMA_NAME(o.schema_id) AS schema_name,
                o.name AS object_name,
                o.type_desc AS tipo,
                m.definition AS definicao_sql
            FROM sys.sql_modules m
            JOIN sys.objects o ON o.object_id = m.object_id
            WHERE o.name = @objeto
              AND SCHEMA_NAME(o.schema_id) = @schema
              AND o.type IN ('V', 'P', 'PC', 'FN', 'IF', 'TF')
            """;
        var parameters = new List<SqlParameter>
        {
            new("@objeto", objeto),
            new("@schema", schema),
        };
        if (!string.IsNullOrWhiteSpace(tipo))
        {
            sql += " AND o.type_desc = @tipo";
            parameters.Add(new SqlParameter("@tipo", tipo.ToUpperInvariant()));
        }
        sql += " ORDER BY o.type_desc";
        var result = executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database, parameters.ToArray());
        if (result.Contains("(0 linha", StringComparison.Ordinal))
        {
            return $"Objeto não encontrado: [{schema}].[{objeto}].";
        }

        if (result.Contains("NULL", StringComparison.Ordinal) && result.Contains("definicao_sql", StringComparison.OrdinalIgnoreCase))
        {
            return result + Environment.NewLine +
                   "Aviso: definição indisponível (objeto de sistema, criptografado ou sem módulo SQL visível).";
        }

        return result;
    }

    [McpServerTool, Description("Consulta uma view com SELECT TOP (somente leitura).")]
    public string ConsultarView(string view, string database = "", string schema = "dbo", int top = 100)
    {
        if (top < 1 || top > config.MaxRows)
        {
            return $"Bloqueado: TOP deve estar entre 1 e {config.MaxRows}.";
        }

        if (!IsSafeIdentifier(schema) || !IsSafeIdentifier(view))
        {
            return "Bloqueado: schema e view devem conter apenas letras, números e underscore.";
        }

        var sql = $"SELECT TOP ({top}) * FROM [{schema}].[{view}]";
        var error = ReadOnlyValidator.Validate(sql);
        if (error is not null)
        {
            return error;
        }

        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database);
    }

    [McpServerTool, Description("Executa SELECT/WITH validado. Bloqueia DDL, DML e EXEC em modo corporativo.")]
    public string ExecutarConsulta(string sql, string database = "")
    {
        if (config.ReadOnly)
        {
            var error = ReadOnlyValidator.Validate(sql);
            if (error is not null)
            {
                return error;
            }
        }

        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database);
    }

    [McpServerTool, Description("Lista foreign keys do banco. Opcionalmente filtra por schema ou tabela.")]
    public string ListarChavesEstrangeiras(string database = "", string schema = "", string tabela = "")
    {
        var sql = """
            SELECT
                fk.name AS constraint_name,
                SCHEMA_NAME(tp.schema_id) AS tabela_origem_schema,
                tp.name AS tabela_origem,
                cp.name AS coluna_origem,
                SCHEMA_NAME(tr.schema_id) AS tabela_destino_schema,
                tr.name AS tabela_destino,
                cr.name AS coluna_destino
            FROM sys.foreign_keys fk
            INNER JOIN sys.foreign_key_columns fkc ON fk.object_id = fkc.constraint_object_id
            INNER JOIN sys.tables tp ON fkc.parent_object_id = tp.object_id
            INNER JOIN sys.tables tr ON fkc.referenced_object_id = tr.object_id
            INNER JOIN sys.columns cp
                ON fkc.parent_object_id = cp.object_id AND fkc.parent_column_id = cp.column_id
            INNER JOIN sys.columns cr
                ON fkc.referenced_object_id = cr.object_id AND fkc.referenced_column_id = cr.column_id
            WHERE 1 = 1
            """;
        var parameters = new List<SqlParameter>();
        if (!string.IsNullOrWhiteSpace(schema))
        {
            sql += " AND SCHEMA_NAME(tp.schema_id) = @schema";
            parameters.Add(new SqlParameter("@schema", schema));
        }
        if (!string.IsNullOrWhiteSpace(tabela))
        {
            sql += " AND tp.name = @tabela";
            parameters.Add(new SqlParameter("@tabela", tabela));
        }
        sql += " ORDER BY tabela_origem_schema, tabela_origem, constraint_name";
        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database, parameters.ToArray());
    }

    [McpServerTool, Description("Busca colunas pelo nome (LIKE). Ex: 'Cliente' encontra ClienteId, NomeCliente etc.")]
    public string BuscarColuna(string termo, string database = "")
    {
        if (string.IsNullOrWhiteSpace(termo))
        {
            return "Informe um termo de busca para a coluna.";
        }

        const string sql = """
            SELECT TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME, DATA_TYPE, IS_NULLABLE
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE COLUMN_NAME LIKE @termo
            ORDER BY TABLE_SCHEMA, TABLE_NAME, ORDINAL_POSITION
            """;
        return executor.Execute(
            sql,
            string.IsNullOrWhiteSpace(database) ? null : database,
            new SqlParameter("@termo", LikePattern(termo)));
    }

    [McpServerTool, Description("Busca tabelas, views e procedures pelo nome (LIKE).")]
    public string BuscarObjeto(string termo, string database = "")
    {
        if (string.IsNullOrWhiteSpace(termo))
        {
            return "Informe um termo de busca para o objeto.";
        }

        const string sql = """
            SELECT
                SCHEMA_NAME(o.schema_id) AS schema_name,
                o.name AS object_name,
                o.type_desc AS tipo,
                o.create_date,
                o.modify_date
            FROM sys.objects o
            WHERE o.type IN ('U', 'V', 'P', 'PC', 'FN', 'IF', 'TF')
              AND o.name LIKE @termo
            ORDER BY schema_name, object_name
            """;
        return executor.Execute(
            sql,
            string.IsNullOrWhiteSpace(database) ? null : database,
            new SqlParameter("@termo", LikePattern(termo)));
    }

    [McpServerTool, Description("Retorna MS_Description (documentação) de tabela/view/procedure e suas colunas.")]
    public string ObterDocumentacaoObjeto(string objeto, string database = "", string schema = "dbo")
    {
        const string sql = """
            SELECT
                SCHEMA_NAME(o.schema_id) AS schema_name,
                o.name AS object_name,
                o.type_desc AS tipo,
                'objeto' AS nivel,
                CAST(ep.value AS NVARCHAR(MAX)) AS descricao
            FROM sys.extended_properties ep
            INNER JOIN sys.objects o ON ep.major_id = o.object_id AND ep.minor_id = 0
            WHERE ep.name = 'MS_Description'
              AND o.name = @objeto
              AND SCHEMA_NAME(o.schema_id) = @schema
            UNION ALL
            SELECT
                SCHEMA_NAME(o.schema_id) AS schema_name,
                o.name AS object_name,
                o.type_desc AS tipo,
                c.name AS nivel,
                CAST(ep.value AS NVARCHAR(MAX)) AS descricao
            FROM sys.extended_properties ep
            INNER JOIN sys.columns c ON ep.major_id = c.object_id AND ep.minor_id = c.column_id
            INNER JOIN sys.objects o ON c.object_id = o.object_id
            WHERE ep.name = 'MS_Description'
              AND o.name = @objeto
              AND SCHEMA_NAME(o.schema_id) = @schema
            ORDER BY nivel
            """;
        return executor.Execute(
            sql,
            string.IsNullOrWhiteSpace(database) ? null : database,
            new SqlParameter("@objeto", objeto),
            new SqlParameter("@schema", schema));
    }

    [McpServerTool, Description("Lista índices (clustered, nonclustered, unique, PK). Filtra por schema/tabela.")]
    public string ListarIndices(string database = "", string schema = "", string tabela = "")
    {
        var sql = """
            SELECT
                SCHEMA_NAME(t.schema_id) AS schema_name,
                t.name AS tabela,
                i.name AS indice,
                i.type_desc AS tipo_indice,
                i.is_unique,
                i.is_primary_key,
                STRING_AGG(c.name, ', ') WITHIN GROUP (ORDER BY ic.key_ordinal) AS colunas
            FROM sys.indexes i
            INNER JOIN sys.tables t ON i.object_id = t.object_id
            INNER JOIN sys.index_columns ic
                ON i.object_id = ic.object_id AND i.index_id = ic.index_id
            INNER JOIN sys.columns c
                ON ic.object_id = c.object_id AND ic.column_id = c.column_id
            WHERE i.type > 0
            """;
        var parameters = new List<SqlParameter>();
        if (!string.IsNullOrWhiteSpace(schema))
        {
            sql += " AND SCHEMA_NAME(t.schema_id) = @schema";
            parameters.Add(new SqlParameter("@schema", schema));
        }
        if (!string.IsNullOrWhiteSpace(tabela))
        {
            sql += " AND t.name = @tabela\n";
            parameters.Add(new SqlParameter("@tabela", tabela));
        }

        sql += """
            GROUP BY SCHEMA_NAME(t.schema_id), t.name, i.name, i.type_desc, i.is_unique, i.is_primary_key
            ORDER BY schema_name, tabela, indice
            """;
        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database, parameters.ToArray());
    }

    [McpServerTool, Description("Lista dependências SQL de/para um objeto. direcao: ambos, referencia, referenciado_por.")]
    public string ListarDependencias(
        string objeto,
        string database = "",
        string schema = "dbo",
        string direcao = "ambos")
    {
        var direcaoNorm = direcao.Trim().ToLowerInvariant();
        if (direcaoNorm is not ("ambos" or "referencia" or "referenciado_por"))
        {
            return "direcao deve ser: ambos, referencia ou referenciado_por.";
        }

        var sql = """
            SELECT
                SCHEMA_NAME(o_ref.schema_id) AS referenciador_schema,
                o_ref.name AS referenciador,
                o_ref.type_desc AS tipo_referenciador,
                SCHEMA_NAME(o_refd.schema_id) AS referenciado_schema,
                o_refd.name AS referenciado,
                o_refd.type_desc AS tipo_referenciado
            FROM sys.sql_expression_dependencies d
            INNER JOIN sys.objects o_ref ON d.referencing_id = o_ref.object_id
            INNER JOIN sys.objects o_refd ON d.referenced_id = o_refd.object_id
            WHERE 1 = 1
            """;
        var parameters = new List<SqlParameter>();
        if (direcaoNorm is "ambos" or "referencia")
        {
            sql += " AND o_ref.name = @objeto AND SCHEMA_NAME(o_ref.schema_id) = @schema";
            parameters.Add(new SqlParameter("@objeto", objeto));
            parameters.Add(new SqlParameter("@schema", schema));
        }
        else
        {
            sql += " AND o_refd.name = @objeto AND SCHEMA_NAME(o_refd.schema_id) = @schema";
            parameters.Add(new SqlParameter("@objeto", objeto));
            parameters.Add(new SqlParameter("@schema", schema));
        }

        if (direcaoNorm == "ambos")
        {
            sql += " OR (o_refd.name = @objeto2 AND SCHEMA_NAME(o_refd.schema_id) = @schema2)";
            parameters.Add(new SqlParameter("@objeto2", objeto));
            parameters.Add(new SqlParameter("@schema2", schema));
        }

        sql += " ORDER BY referenciador_schema, referenciador, referenciado_schema, referenciado";
        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database, parameters.ToArray());
    }

    [McpServerTool, Description("Visão geral do banco: contagens por tipo de objeto e TOP 20 maiores tabelas.")]
    public string ResumirBanco(string database = "")
    {
        const string sqlContagens = """
            SELECT o.type_desc AS categoria, COUNT(*) AS quantidade
            FROM sys.objects o
            WHERE o.type IN ('U', 'V', 'P', 'PC', 'FN', 'IF', 'TF', 'TR')
            GROUP BY o.type_desc
            ORDER BY quantidade DESC
            """;
        const string sqlMaiores = """
            SELECT TOP 20
                SCHEMA_NAME(t.schema_id) AS schema_name,
                t.name AS tabela,
                SUM(p.rows) AS linhas_aprox,
                CAST(SUM(a.total_pages) * 8.0 / 1024 AS DECIMAL(18, 2)) AS tamanho_mb
            FROM sys.tables t
            INNER JOIN sys.indexes i ON t.object_id = i.object_id
            INNER JOIN sys.partitions p ON i.object_id = p.object_id AND i.index_id = p.index_id
            INNER JOIN sys.allocation_units a ON p.partition_id = a.container_id
            WHERE i.index_id IN (0, 1)
            GROUP BY SCHEMA_NAME(t.schema_id), t.name
            ORDER BY tamanho_mb DESC
            """;
        var db = string.IsNullOrWhiteSpace(database) ? null : database;
        var contagens = executor.Execute(sqlContagens, db);
        var maiores = executor.Execute(sqlMaiores, db);
        return $"""
            === Contagens por tipo de objeto ===
            {contagens}

            === Maiores tabelas (TOP 20 por tamanho) ===
            {maiores}
            """;
    }

    [McpServerTool, Description("Amostra linhas de uma tabela (SELECT TOP N).")]
    public string AmostrarTabela(string tabela, string database = "", string schema = "dbo", int top = 20)
    {
        if (top < 1 || top > config.MaxRows)
        {
            return $"Bloqueado: top deve estar entre 1 e {config.MaxRows}.";
        }

        if (!IsSafeIdentifier(schema) || !IsSafeIdentifier(tabela))
        {
            return "Bloqueado: schema e tabela devem conter apenas letras, números e underscore.";
        }

        var sql = $"SELECT TOP ({top}) * FROM [{schema}].[{tabela}]";
        var error = ReadOnlyValidator.Validate(sql);
        if (error is not null)
        {
            return error;
        }

        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database);
    }

    [McpServerTool, Description("Perfil estatístico de uma coluna: nulos, distintos, min/max e amostras.")]
    public string PerfilColuna(string tabela, string coluna, string database = "", string schema = "dbo")
    {
        if (!IsSafeIdentifier(schema) || !IsSafeIdentifier(tabela) || !IsSafeIdentifier(coluna))
        {
            return "Bloqueado: identificadores devem conter apenas letras, números e underscore.";
        }

        const string metaSql = """
            SELECT DATA_TYPE
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @tabela AND COLUMN_NAME = @coluna
            """;
        var db = string.IsNullOrWhiteSpace(database) ? null : database;
        var meta = executor.Execute(
            metaSql,
            db,
            new SqlParameter("@schema", schema),
            new SqlParameter("@tabela", tabela),
            new SqlParameter("@coluna", coluna));

        if (meta.Contains("(0 linha(s) exibida(s))", StringComparison.Ordinal))
        {
            return $"Coluna [{schema}].[{tabela}].[{coluna}] não encontrada.";
        }

        var dataType = meta.Split('\n')
            .Skip(2)
            .Select(line => line.Split('|').FirstOrDefault()?.Trim().ToLowerInvariant())
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? "desconhecido";

        var statsSql = $"""
            SELECT
                COUNT(*) AS total_linhas,
                SUM(CASE WHEN [{coluna}] IS NULL THEN 1 ELSE 0 END) AS nulos,
                COUNT(DISTINCT [{coluna}]) AS valores_distintos
            FROM [{schema}].[{tabela}]
            """;
        var stats = executor.Execute(statsSql, db);

        var extras = new List<string>();
        if (IsComparableType(dataType))
        {
            var minMaxSql = $"SELECT MIN([{coluna}]) AS minimo, MAX([{coluna}]) AS maximo FROM [{schema}].[{tabela}]";
            extras.Add("=== Min / Max ===");
            extras.Add(executor.Execute(minMaxSql, db));
        }

        var amostraSql = $"""
            SELECT TOP 5 [{coluna}] AS valor, COUNT(*) AS ocorrencias
            FROM [{schema}].[{tabela}]
            WHERE [{coluna}] IS NOT NULL
            GROUP BY [{coluna}]
            ORDER BY ocorrencias DESC
            """;
        extras.Add("=== Valores mais frequentes (TOP 5) ===");
        extras.Add(executor.Execute(amostraSql, db));

        return $"""
            === Perfil de [{schema}].[{tabela}].[{coluna}] (tipo: {dataType}) ===
            {stats}

            {string.Join("\n\n", extras)}
            """;
    }

    [McpServerTool, Description("Busca texto dentro de views, procedures e functions (sys.sql_modules).")]
    public string BuscarTextoSql(string termo, string database = "", string schema = "")
    {
        if (string.IsNullOrWhiteSpace(termo))
        {
            return "Informe um termo de busca.";
        }

        var sql = """
            SELECT
                SCHEMA_NAME(o.schema_id) AS schema_name,
                o.name AS object_name,
                o.type_desc AS tipo,
                LEFT(m.definition, 500) AS trecho
            FROM sys.sql_modules m
            INNER JOIN sys.objects o ON o.object_id = m.object_id
            WHERE m.definition LIKE @termo
              AND o.type IN ('V', 'P', 'PC', 'FN', 'IF', 'TF')
            """;
        var parameters = new List<SqlParameter> { new("@termo", LikePattern(termo)) };
        if (!string.IsNullOrWhiteSpace(schema))
        {
            sql += " AND SCHEMA_NAME(o.schema_id) = @schema";
            parameters.Add(new SqlParameter("@schema", schema));
        }
        sql += " ORDER BY schema_name, object_name";
        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database, parameters.ToArray());
    }

    [McpServerTool, Description("Lista FKs cuja primeira coluna não é leading column de nenhum índice.")]
    public string ListarFksSemIndice(string database = "", string schema = "")
    {
        var sql = """
            SELECT
                SCHEMA_NAME(t.schema_id) AS schema_name,
                t.name AS tabela,
                fk.name AS fk_name,
                c.name AS coluna_fk,
                SCHEMA_NAME(ref.schema_id) AS ref_schema,
                ref.name AS tabela_referenciada,
                cref.name AS coluna_referenciada
            FROM sys.foreign_keys fk
            INNER JOIN sys.tables t ON fk.parent_object_id = t.object_id
            INNER JOIN sys.tables ref ON fk.referenced_object_id = ref.object_id
            INNER JOIN sys.foreign_key_columns fkc ON fk.object_id = fkc.constraint_object_id
            INNER JOIN sys.columns c
                ON fkc.parent_object_id = c.object_id AND fkc.parent_column_id = c.column_id
            INNER JOIN sys.columns cref
                ON fkc.referenced_object_id = cref.object_id
                AND fkc.referenced_column_id = cref.column_id
            WHERE fkc.constraint_column_id = 1
              AND NOT EXISTS (
                  SELECT 1
                  FROM sys.index_columns ic
                  INNER JOIN sys.indexes i
                      ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                  WHERE ic.object_id = fk.parent_object_id
                    AND ic.column_id = fkc.parent_column_id
                    AND ic.key_ordinal = 1
                    AND i.type > 0
              )
            """;
        var parameters = new List<SqlParameter>();
        if (!string.IsNullOrWhiteSpace(schema))
        {
            sql += " AND SCHEMA_NAME(t.schema_id) = @schema";
            parameters.Add(new SqlParameter("@schema", schema));
        }
        sql += " ORDER BY schema_name, tabela, fk_name";
        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database, parameters.ToArray());
    }

    [McpServerTool, Description("Verifica se colunas (separadas por vírgula) são cobertas por índices existentes.")]
    public string AnalisarCoberturaIndice(
        string tabela,
        string colunas,
        string database = "",
        string schema = "dbo")
    {
        var colList = colunas
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        if (colList.Count == 0)
        {
            return "Informe ao menos uma coluna (ex: Status,ClienteId).";
        }

        if (!IsSafeIdentifier(schema) || !IsSafeIdentifier(tabela)
            || colList.Any(column => !IsSafeIdentifier(column)))
        {
            return "Bloqueado: identificadores devem conter apenas letras, números e underscore.";
        }

        const string sql = """
            SELECT
                i.name AS indice,
                ic.key_ordinal,
                ic.is_included_column,
                c.name AS coluna
            FROM sys.indexes i
            INNER JOIN sys.tables t ON i.object_id = t.object_id
            INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
            INNER JOIN sys.index_columns ic
                ON i.object_id = ic.object_id AND i.index_id = ic.index_id
            INNER JOIN sys.columns c
                ON ic.object_id = c.object_id AND ic.column_id = c.column_id
            WHERE s.name = @schema AND t.name = @tabela AND i.type > 0
            ORDER BY i.name, ic.is_included_column, ic.key_ordinal, c.name
            """;

        try
        {
            using var connection = new SqlConnection(config.GetConnectionString(
                string.IsNullOrWhiteSpace(database) ? null : database));
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.Add(new SqlParameter("@schema", schema));
            command.Parameters.Add(new SqlParameter("@tabela", tabela));

            var indices = new Dictionary<string, (List<string> Keys, List<string> Includes)>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var indexName = reader.GetString(0);
                var isIncluded = reader.GetBoolean(2);
                var columnName = reader.GetString(3);
                if (!indices.TryGetValue(indexName, out var parts))
                {
                    parts = (new List<string>(), new List<string>());
                    indices[indexName] = parts;
                }

                if (isIncluded)
                {
                    parts.Includes.Add(columnName);
                }
                else if (!parts.Keys.Contains(columnName))
                {
                    parts.Keys.Add(columnName);
                }
            }

            if (indices.Count == 0)
            {
                return $"Nenhum índice encontrado para [{schema}].[{tabela}].";
            }

            var output = new StringBuilder();
            output.AppendLine($"Colunas analisadas: {string.Join(", ", colList)}");
            output.AppendLine($"Tabela: [{schema}].[{tabela}]");
            output.AppendLine();
            output.AppendLine("indice | cobertura | colunas_chave | colunas_include");
            output.AppendLine(new string('-', 72));

            var best = "NAO";
            foreach (var (indexName, parts) in indices.OrderBy(entry => entry.Key))
            {
                var coverage = EvaluateCoverage(colList, parts.Keys, parts.Includes);
                if (coverage.StartsWith("COMPLETA", StringComparison.Ordinal))
                {
                    best = "COMPLETA";
                }
                else if (coverage.StartsWith("PARCIAL", StringComparison.Ordinal) && best == "NAO")
                {
                    best = "PARCIAL";
                }

                output.AppendLine(
                    $"{indexName} | {coverage} | " +
                    $"{(parts.Keys.Count > 0 ? string.Join(", ", parts.Keys) : "-")} | " +
                    $"{(parts.Includes.Count > 0 ? string.Join(", ", parts.Includes) : "-")}");
            }

            output.AppendLine();
            output.AppendLine($"Melhor cobertura encontrada: {best}");
            return output.ToString().TrimEnd();
        }
        catch (SqlException ex)
        {
            return SqlErrorFormatter.Format(ex);
        }
    }

    [McpServerTool, Description("Lista índices redundantes: prefixo duplicado ou chaves idênticas.")]
    public string CompararIndicesRedundantes(string database = "", string schema = "")
    {
        var sql = """
            WITH index_keys AS (
                SELECT
                    SCHEMA_NAME(t.schema_id) AS schema_name,
                    t.name AS tabela,
                    i.name AS indice,
                    i.index_id,
                    i.object_id,
                    STRING_AGG(c.name, ', ') WITHIN GROUP (ORDER BY ic.key_ordinal) AS colunas_chave
                FROM sys.indexes i
                INNER JOIN sys.tables t ON i.object_id = t.object_id
                INNER JOIN sys.index_columns ic
                    ON i.object_id = ic.object_id AND i.index_id = ic.index_id
                INNER JOIN sys.columns c
                    ON ic.object_id = c.object_id AND ic.column_id = c.column_id
                WHERE i.type > 0
                  AND ic.key_ordinal > 0
                  AND ic.is_included_column = 0
                  AND t.is_ms_shipped = 0
                GROUP BY t.schema_id, t.name, i.name, i.index_id, i.object_id
            )
            SELECT
                a.schema_name,
                a.tabela,
                a.indice AS indice_a,
                b.indice AS indice_b,
                a.colunas_chave AS chaves_a,
                b.colunas_chave AS chaves_b,
                CASE
                    WHEN a.colunas_chave = b.colunas_chave THEN 'duplicado'
                    ELSE 'prefixo'
                END AS tipo_redundancia
            FROM index_keys a
            INNER JOIN index_keys b
                ON a.object_id = b.object_id
                AND a.index_id < b.index_id
            WHERE a.colunas_chave = b.colunas_chave
               OR b.colunas_chave LIKE a.colunas_chave + ',%'
            """;
        var parameters = new List<SqlParameter>();
        if (!string.IsNullOrWhiteSpace(schema))
        {
            sql += " AND a.schema_name = @schema";
            parameters.Add(new SqlParameter("@schema", schema));
        }
        sql += " ORDER BY schema_name, tabela, indice_a, indice_b";
        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database, parameters.ToArray());
    }

    [McpServerTool, Description("Colunas sem índice em tabelas grandes — candidatas a índice.")]
    public string ListarColunasCandidatasIndice(string database = "", string schema = "", int minLinhas = 1000)
    {
        if (minLinhas < 1)
        {
            return "min_linhas deve ser >= 1.";
        }

        var sql = """
            SELECT TOP 50
                SCHEMA_NAME(t.schema_id) AS schema_name,
                t.name AS tabela,
                c.name AS coluna,
                ty.name AS tipo,
                SUM(p.rows) AS linhas_aprox,
                MAX(CASE WHEN fk.parent_column_id IS NOT NULL THEN 1 ELSE 0 END) AS em_fk
            FROM sys.tables t
            INNER JOIN sys.columns c ON t.object_id = c.object_id
            INNER JOIN sys.types ty ON c.user_type_id = ty.user_type_id
            INNER JOIN sys.partitions p
                ON t.object_id = p.object_id AND p.index_id IN (0, 1)
            LEFT JOIN sys.foreign_key_columns fk
                ON fk.parent_object_id = c.object_id AND fk.parent_column_id = c.column_id
            WHERE t.is_ms_shipped = 0
              AND ty.name NOT IN ('text', 'ntext', 'image', 'xml', 'varchar', 'nvarchar', 'varbinary')
              AND NOT EXISTS (
                  SELECT 1
                  FROM sys.index_columns ic
                  INNER JOIN sys.indexes i
                      ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                  WHERE ic.object_id = t.object_id
                    AND ic.column_id = c.column_id
                    AND ic.key_ordinal > 0
                    AND i.type > 0
              )
            """;
        var parameters = new List<SqlParameter>();
        if (!string.IsNullOrWhiteSpace(schema))
        {
            sql += " AND SCHEMA_NAME(t.schema_id) = @schema\n";
            parameters.Add(new SqlParameter("@schema", schema));
        }

        sql += """
            GROUP BY t.schema_id, t.name, c.name, ty.name
            HAVING SUM(p.rows) >= @minLinhas
            ORDER BY em_fk DESC, linhas_aprox DESC, schema_name, tabela, coluna
            """;
        parameters.Add(new SqlParameter("@minLinhas", minLinhas));
        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database, parameters.ToArray());
    }

    [McpServerTool, Description("Executa SELECT validado com SET STATISTICS IO, TIME ON.")]
    public string MedirConsulta(string sql, string database = "")
    {
        var error = ReadOnlyValidator.Validate(sql);
        if (error is not null)
        {
            return error;
        }

        return executor.ExecuteWithStatistics(sql, string.IsNullOrWhiteSpace(database) ? null : database);
    }

    [McpServerTool, Description("Estima plano SHOWPLAN_XML e extrai sugestões MissingIndex.")]
    public string ExtrairSugestoesPlano(string sql, string database = "")
    {
        var error = ReadOnlyValidator.Validate(sql);
        if (error is not null)
        {
            return error;
        }

        try
        {
            var plan = executor.ExecuteShowPlan(sql, string.IsNullOrWhiteSpace(database) ? null : database);
            if (plan.StartsWith("Erro", StringComparison.OrdinalIgnoreCase))
            {
                return plan;
            }

            return ShowPlanParser.ExtractMissingIndexSuggestions(plan);
        }
        catch (Exception ex)
        {
            return "Erro ao extrair sugestões do plano: " + ex.Message;
        }
    }

    [McpServerTool, Description("Lista consultas com maior tempo médio (DMVs). Requer MSSQL_ENABLE_PERFORMANCE_DMVS=true.")]
    public string ConsultasLentas(string database = "", int top = 20)
    {
        var bloqueio = RequirePerformanceDmvs();
        if (bloqueio is not null)
        {
            return bloqueio;
        }

        if (top < 1 || top > config.MaxRows)
        {
            return $"Bloqueado: top deve estar entre 1 e {config.MaxRows}.";
        }

        var sql = $"""
            SELECT TOP ({top})
                qs.execution_count,
                qs.total_elapsed_time / 1000 AS total_elapsed_ms,
                qs.total_elapsed_time / NULLIF(qs.execution_count, 0) / 1000 AS avg_elapsed_ms,
                qs.total_worker_time / NULLIF(qs.execution_count, 0) / 1000 AS avg_cpu_ms,
                qs.total_logical_reads / NULLIF(qs.execution_count, 0) AS avg_logical_reads,
                SUBSTRING(
                    st.text,
                    (qs.statement_start_offset / 2) + 1,
                    (
                        CASE qs.statement_end_offset
                            WHEN -1 THEN DATALENGTH(st.text)
                            ELSE qs.statement_end_offset
                        END - qs.statement_start_offset
                    ) / 2 + 1
                ) AS query_text
            FROM sys.dm_exec_query_stats qs
            CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
            WHERE st.dbid = DB_ID()
            ORDER BY avg_elapsed_ms DESC
            """;
        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database);
    }

    [McpServerTool, Description("Lista índices sem leituras (seeks/scans/lookups). Requer MSSQL_ENABLE_PERFORMANCE_DMVS=true.")]
    public string IndicesNaoUtilizados(string database = "", string schema = "")
    {
        var bloqueio = RequirePerformanceDmvs();
        if (bloqueio is not null)
        {
            return bloqueio;
        }

        var sql = """
            SELECT
                SCHEMA_NAME(o.schema_id) AS schema_name,
                o.name AS tabela,
                i.name AS indice,
                i.type_desc AS tipo_indice,
                ISNULL(us.user_seeks, 0) AS user_seeks,
                ISNULL(us.user_scans, 0) AS user_scans,
                ISNULL(us.user_lookups, 0) AS user_lookups,
                ISNULL(us.user_updates, 0) AS user_updates
            FROM sys.indexes i
            INNER JOIN sys.objects o ON i.object_id = o.object_id
            LEFT JOIN sys.dm_db_index_usage_stats us
                ON i.object_id = us.object_id
                AND i.index_id = us.index_id
                AND us.database_id = DB_ID()
            WHERE o.type = 'U'
              AND i.type > 0
              AND i.is_primary_key = 0
              AND i.is_unique_constraint = 0
              AND (
                  us.index_id IS NULL
                  OR (ISNULL(us.user_seeks, 0) + ISNULL(us.user_scans, 0) + ISNULL(us.user_lookups, 0)) = 0
              )
            """;
        var parameters = new List<SqlParameter>();
        if (!string.IsNullOrWhiteSpace(schema))
        {
            sql += " AND SCHEMA_NAME(o.schema_id) = @schema";
            parameters.Add(new SqlParameter("@schema", schema));
        }
        sql += " ORDER BY schema_name, tabela, indice";
        return executor.Execute(sql, string.IsNullOrWhiteSpace(database) ? null : database, parameters.ToArray());
    }

    [McpServerTool, Description("Estima plano de execução (SHOWPLAN_XML) para SELECT validado. Não exige DMVs de servidor.")]
    public string EstimarPlanoConsulta(string sql, string database = "")
    {
        var error = ReadOnlyValidator.Validate(sql);
        if (error is not null)
        {
            return error;
        }

        return executor.ExecuteShowPlan(sql, string.IsNullOrWhiteSpace(database) ? null : database);
    }

    private string? RequirePerformanceDmvs() =>
        config.PerformanceDmvsEnabled
            ? null
            : "Bloqueado: ferramentas de performance exigem MSSQL_ENABLE_PERFORMANCE_DMVS=true.";

    private static bool IsComparableType(string dataType) =>
        dataType is "int" or "bigint" or "smallint" or "tinyint" or "decimal" or "numeric"
            or "float" or "real" or "money" or "smallmoney" or "date" or "datetime"
            or "datetime2" or "smalldatetime" or "time";

    private static string EvaluateCoverage(IReadOnlyList<string> columns, List<string> keys, List<string> includes)
    {
        if (keys.Count == 0 && includes.Count == 0)
        {
            return "NAO";
        }

        if (keys.Count >= columns.Count && keys.Take(columns.Count).SequenceEqual(columns))
        {
            return "COMPLETA (prefixo leading)";
        }

        if (columns.All(column => keys.Contains(column) || includes.Contains(column)))
        {
            return "PARCIAL";
        }

        return columns.Any(column => keys.Contains(column) || includes.Contains(column)) ? "PARCIAL" : "NAO";
    }

    private static bool IsSafeIdentifier(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.All(ch => char.IsLetterOrDigit(ch) || ch == '_');

    private static string LikePattern(string termo)
    {
        var escaped = termo
            .Replace("[", "[[]")
            .Replace("%", "[%]")
            .Replace("_", "[_]");
        return $"%{escaped}%";
    }
}
