using System.Data;
using BarberFlow.Api.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BarberFlow.Api.Services;

/// <summary>Convierte DATABASE_URL (postgres://usuario:clave@host:puerto/db o cadena ADO.NET) a cadena de Npgsql.</summary>
public static class ConexionPostgres
{
    // Reutilizar conexiones (antes Pooling=false abría una conexión cifrada nueva en CADA consulta).
    // Se mantiene una conexión caliente, se renuevan las inactivas y Keepalive evita cortes silenciosos.
    public const string PoolConexiones = "Pooling=true;Minimum Pool Size=1;Maximum Pool Size=15;Connection Idle Lifetime=120;Connection Pruning Interval=30;Keepalive=30;No Reset On Close=true";

    public static string Cadena(string url, bool conPool = true)
    {
        url = url.Trim();
        if (url.StartsWith("postgres://") || url.StartsWith("postgresql://"))
        {
            var uri = new Uri(url);
            var userInfo = uri.UserInfo.Split(':', 2);
            var port = uri.Port > 0 ? uri.Port : 5432;
            var usuario = Uri.UnescapeDataString(userInfo[0]);
            var clave = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "";
            var cadena = $"Host={uri.Host};Port={port};Database={uri.AbsolutePath.TrimStart('/')};Username={usuario};Password={clave};SSL Mode=Require;Trust Server Certificate=true;Timeout=60;Command Timeout=60";
            return conPool ? $"{cadena};{PoolConexiones}" : cadena;
        }
        // Formato ADO.NET (Host=...;Port=6543...): asegurar parámetros robustos para el pooler
        var conn = url;
        if (conPool && !conn.Contains("Pooling=", StringComparison.OrdinalIgnoreCase)) conn += ";" + PoolConexiones;
        if (!conn.Contains("Timeout=", StringComparison.OrdinalIgnoreCase)) conn += ";Timeout=30;Command Timeout=30";
        if (conPool && !conn.Contains("Keepalive=", StringComparison.OrdinalIgnoreCase)) conn += ";Keepalive=30";
        return conn;
    }
}

/// <summary>
/// Mudanza de la base de datos a otro servidor PostgreSQL sin herramientas externas (p. ej. Supabase → Neon y de vuelta).
/// En Render: DATABASE_URL = base NUEVA y DATABASE_URL_ORIGEN = base actual. Al arrancar, si la base nueva no tiene
/// barberías, copia todas las tablas (incluida la sesión de WhatsApp de los bots, así no hay que escanear el QR).
/// Con COPIA_REEMPLAZAR=1 borra primero lo que tenga la base nueva (para volver a una base que ya tenía datos viejos).
/// Si algo falla, no se guarda nada y la API no arranca: Render sigue con la versión anterior (la base de antes).
/// </summary>
public static class CopiaBaseDatos
{
    private const string TablaSesionBot = "bot_whatsapp_sesion";

    public static void CopiarSiHaceFalta(AppDbContext db)
    {
        var origenUrl = Environment.GetEnvironmentVariable("DATABASE_URL_ORIGEN");
        if (string.IsNullOrWhiteSpace(origenUrl)) return;
        var reemplazar = Environment.GetEnvironmentVariable("COPIA_REEMPLAZAR") == "1";

        var destino = (NpgsqlConnection)db.Database.GetDbConnection();
        var abrioDestino = destino.State != ConnectionState.Open;
        if (abrioDestino) destino.Open();
        try
        {
            var origenCadena = ConexionPostgres.Cadena(origenUrl, conPool: false);
            var a = new NpgsqlConnectionStringBuilder(origenCadena);
            var b = new NpgsqlConnectionStringBuilder(destino.ConnectionString);
            if (string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase) && a.Database == b.Database)
            {
                Console.WriteLine("[Copia] DATABASE_URL_ORIGEN es la misma base que DATABASE_URL: no se copia nada.");
                return;
            }

            Ejecutar(destino, null, $@"CREATE TABLE IF NOT EXISTS {TablaSesionBot} (
                sesion TEXT NOT NULL, clave TEXT NOT NULL, valor TEXT NOT NULL,
                actualizado TIMESTAMPTZ NOT NULL DEFAULT now(), PRIMARY KEY (sesion, clave))");

            // Primero se mira la base nueva: si ya tiene datos no hace falta conectarse a la vieja
            // (que puede estar restringida); así un reinicio después de la mudanza no hace nada.
            if (!reemplazar && Convert.ToInt64(Escalar(destino, null, @"SELECT count(*) FROM ""Barberias""")) > 0)
            {
                Console.WriteLine("[Copia] La base nueva ya tiene barberías: no se copia nada (ya puedes quitar DATABASE_URL_ORIGEN).");
                return;
            }
            // Con COPIA_REEMPLAZAR=1 se reemplaza UNA sola vez: si se olvida quitar la variable, los reinicios
            // siguientes no vuelven a borrar los datos nuevos
            var marca = $"copia-reemplazo-desde:{a.Host}/{a.Database}";
            if (reemplazar && Convert.ToInt64(Escalar(destino, null,
                    $@"SELECT count(*) FROM ""Configuracion"" WHERE ""Clave"" = '{marca.Replace("'", "''")}'")) > 0)
            {
                Console.WriteLine("[Copia] Esta base ya se reemplazó desde DATABASE_URL_ORIGEN: no se copia otra vez (quita DATABASE_URL_ORIGEN y COPIA_REEMPLAZAR).");
                return;
            }

            using var origen = new NpgsqlConnection(origenCadena);
            origen.Open();
            var tablasOrigen = Tablas(origen);
            var tablasDestino = Tablas(destino);
            var comunes = tablasDestino.Where(tablasOrigen.Contains).ToList();
            var sinDestino = tablasOrigen.Where(t => !tablasDestino.Contains(t)).ToList();
            if (sinDestino.Count > 0) Console.WriteLine($"[Copia] Tablas que solo existen en la base vieja (no se copian): {string.Join(", ", sinDestino)}");

            var orden = OrdenarPorDependencias(destino, comunes);
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            using var tx = destino.BeginTransaction();
            if (reemplazar && orden.Count > 0)
                Ejecutar(destino, tx, "TRUNCATE " + string.Join(", ", orden.Select(Citar)) + " RESTART IDENTITY CASCADE");

            var resumen = new List<string>();
            foreach (var tabla in orden)
            {
                var columnasOrigen = Columnas(origen, null, tabla);
                var textoObligatorio = TextoObligatorio(destino, tx, tabla);
                var columnas = Columnas(destino, tx, tabla).Where(columnasOrigen.Contains).ToList();
                if (columnas.Count == 0) continue;
                var lista = string.Join(", ", columnas.Select(Citar));
                // Columnas de texto que en la base vieja aceptan NULL pero en la nueva no: el NULL pasa como texto vacío
                var seleccion = string.Join(", ", columnas.Select(col =>
                    textoObligatorio.Contains(col) ? $"COALESCE({Citar(col)}, '') AS {Citar(col)}" : Citar(col)));
                using (var lector = origen.BeginTextExport($"COPY (SELECT {seleccion} FROM {Citar(tabla)}) TO STDOUT"))
                using (var escritor = destino.BeginTextImport($"COPY {Citar(tabla)} ({lista}) FROM STDIN"))
                {
                    var buffer = new char[65536];
                    int leidos;
                    while ((leidos = lector.Read(buffer, 0, buffer.Length)) > 0) escritor.Write(buffer, 0, leidos);
                }
                var filas = Convert.ToInt64(Escalar(destino, tx, $"SELECT count(*) FROM {Citar(tabla)}"));
                resumen.Add($"{tabla}={filas}");

                // Los Id autonuméricos siguen después del más alto copiado
                foreach (var col in ColumnasAutonumericas(destino, tx, tabla))
                    Escalar(destino, tx, $@"SELECT setval(pg_get_serial_sequence('{Citar(tabla).Replace("'", "''")}', '{col.Replace("'", "''")}'),
                        COALESCE((SELECT max({Citar(col)}) FROM {Citar(tabla)}), 0) + 1, false)");
            }
            if (reemplazar)
                Ejecutar(destino, tx, $@"INSERT INTO ""Configuracion"" (""Clave"", ""Valor"") VALUES ('{marca.Replace("'", "''")}', '{DateTime.UtcNow:o}')
                    ON CONFLICT (""Clave"") DO UPDATE SET ""Valor"" = EXCLUDED.""Valor""");
            tx.Commit();
            Console.WriteLine($"[Copia] Base copiada en {reloj.Elapsed.TotalSeconds:0.0} s: {string.Join(", ", resumen)}");
        }
        catch (Exception ex)
        {
            // Sin datos, la API arrancaría con una base vacía (y crearía la barbería de ejemplo): mejor no arrancar
            Console.WriteLine($"[Copia] ERROR copiando la base de datos; no se guardó nada: {ex.Message}");
            throw;
        }
        finally
        {
            if (abrioDestino) destino.Close();
        }
    }

    private static string Citar(string nombre) => "\"" + nombre.Replace("\"", "\"\"") + "\"";

    private static void Ejecutar(NpgsqlConnection c, NpgsqlTransaction? tx, string sql)
    {
        using var cmd = new NpgsqlCommand(sql, c, tx) { CommandTimeout = 300 };
        cmd.ExecuteNonQuery();
    }

    private static object? Escalar(NpgsqlConnection c, NpgsqlTransaction? tx, string sql)
    {
        using var cmd = new NpgsqlCommand(sql, c, tx) { CommandTimeout = 300 };
        return cmd.ExecuteScalar();
    }

    private static List<string> Lista(NpgsqlConnection c, NpgsqlTransaction? tx, string sql, params (string, object)[] parametros)
    {
        using var cmd = new NpgsqlCommand(sql, c, tx);
        foreach (var (n, v) in parametros) cmd.Parameters.AddWithValue(n, v);
        using var r = cmd.ExecuteReader();
        var lista = new List<string>();
        while (r.Read()) lista.Add(r.GetString(0));
        return lista;
    }

    private static HashSet<string> Tablas(NpgsqlConnection c) => Lista(c, null,
        "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE'").ToHashSet();

    private static List<string> Columnas(NpgsqlConnection c, NpgsqlTransaction? tx, string tabla) => Lista(c, tx,
        "SELECT column_name FROM information_schema.columns WHERE table_schema = 'public' AND table_name = @t AND is_generated = 'NEVER' ORDER BY ordinal_position",
        ("t", tabla));

    private static HashSet<string> TextoObligatorio(NpgsqlConnection c, NpgsqlTransaction? tx, string tabla) => Lista(c, tx,
        @"SELECT column_name FROM information_schema.columns WHERE table_schema = 'public' AND table_name = @t
          AND is_nullable = 'NO' AND data_type IN ('text', 'character varying')", ("t", tabla)).ToHashSet();

    private static List<string> ColumnasAutonumericas(NpgsqlConnection c, NpgsqlTransaction? tx, string tabla) => Lista(c, tx,
        @"SELECT column_name FROM information_schema.columns WHERE table_schema = 'public' AND table_name = @t
          AND (is_identity = 'YES' OR column_default LIKE 'nextval(%')", ("t", tabla));

    // Primero las tablas de las que dependen otras (Barberos → Barberias → Citas…), para respetar las llaves foráneas
    private static List<string> OrdenarPorDependencias(NpgsqlConnection c, List<string> tablas)
    {
        var dependencias = tablas.ToDictionary(t => t, _ => new HashSet<string>());
        using (var cmd = new NpgsqlCommand(@"SELECT hija.relname, madre.relname FROM pg_constraint k
                JOIN pg_class hija ON hija.oid = k.conrelid JOIN pg_class madre ON madre.oid = k.confrelid
                JOIN pg_namespace n ON n.oid = hija.relnamespace
                WHERE k.contype = 'f' AND n.nspname = 'public'", c))
        using (var r = cmd.ExecuteReader())
            while (r.Read())
            {
                var (hija, madre) = (r.GetString(0), r.GetString(1));
                if (hija != madre && dependencias.ContainsKey(hija) && dependencias.ContainsKey(madre)) dependencias[hija].Add(madre);
            }

        var orden = new List<string>();
        var pendientes = new HashSet<string>(tablas);
        while (pendientes.Count > 0)
        {
            var listas = pendientes.Where(t => dependencias[t].All(d => !pendientes.Contains(d))).OrderBy(t => t).ToList();
            if (listas.Count == 0) listas = pendientes.OrderBy(t => t).ToList(); // ciclo (no debería pasar): se copian igual
            foreach (var t in listas) { orden.Add(t); pendientes.Remove(t); }
        }
        return orden;
    }
}
