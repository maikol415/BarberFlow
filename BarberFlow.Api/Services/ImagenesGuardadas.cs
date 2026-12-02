using BarberFlow.Api.Data;
using BarberFlow.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace BarberFlow.Api.Services;

/// <summary>
/// Las fotos subidas (logo, portada y foto de cada barbero) llegan como data URL en base64 y pesan cientos de KB.
/// Antes se guardaban dentro de Barberias/Miembros, así que CADA consulta de la barbería (el bot la pide cada minuto)
/// las traía completas desde la base de datos y se gastaba el ancho de banda de Supabase.
/// Ahora la foto se guarda aparte, en la tabla Configuracion (clave "imagen-logo-5"), y en la barbería queda solo
/// un enlace corto (/api/public/imagen/logo/5?v=...) que el navegador descarga una vez y guarda en caché.
/// </summary>
public static class ImagenesGuardadas
{
    public const string Logo = "logo", Portada = "portada", Miembro = "miembro";
    private const string RutaPublica = "/api/public/imagen/";

    private static readonly System.Text.RegularExpressions.Regex Base64 =
        new(@"^data:image/(png|jpeg|jpg|webp|gif);base64,", System.Text.RegularExpressions.RegexOptions.Compiled);

    public static bool EsBase64(string? valor) => !string.IsNullOrEmpty(valor) && Base64.IsMatch(valor);
    public static bool EsEnlacePropio(string? valor) => valor?.StartsWith(RutaPublica) == true;
    public static string Clave(string tipo, int id) => $"imagen-{tipo}-{id}";

    // "v" cambia cuando cambia la foto (el navegador la guarda en caché un año)
    public static string Enlace(string tipo, int id, string datos)
    {
        uint hash = 2166136261;
        foreach (var c in datos) { hash ^= c; hash *= 16777619; }
        return $"{RutaPublica}{tipo}/{id}?v={hash:x8}";
    }

    /// <summary>
    /// Devuelve lo que se guarda en la columna: si es una foto en base64, la guarda aparte y devuelve su enlace;
    /// si es otra cosa (enlace https, avatar SVG, "preset:..."), borra la foto aparte que hubiera y la devuelve igual.
    /// El llamador hace SaveChanges.
    /// </summary>
    public static async Task<string> GuardarAsync(AppDbContext db, string tipo, int id, string valor)
    {
        var clave = Clave(tipo, id);
        var fila = await db.Configuracion.FirstOrDefaultAsync(c => c.Clave == clave);
        if (!EsBase64(valor))
        {
            if (fila != null && !EsEnlacePropio(valor)) db.Configuracion.Remove(fila);
            return valor;
        }
        if (fila == null) db.Configuracion.Add(new ConfiguracionSistema { Clave = clave, Valor = valor });
        else fila.Valor = valor;
        return Enlace(tipo, id, valor);
    }

    public static async Task BorrarAsync(AppDbContext db, string tipo, int id)
    {
        var clave = Clave(tipo, id);
        var fila = await db.Configuracion.FirstOrDefaultAsync(c => c.Clave == clave);
        if (fila != null) db.Configuracion.Remove(fila);
    }

    /// <summary>La foto en base64 (o null). Si todavía está en la columna vieja, se usa esa.</summary>
    public static async Task<string?> LeerAsync(AppDbContext db, string tipo, int id)
    {
        var clave = Clave(tipo, id);
        var guardada = await db.Configuracion.Where(c => c.Clave == clave).Select(c => c.Valor).FirstOrDefaultAsync();
        if (guardada != null) return guardada;
        return tipo switch
        {
            Logo => await db.Barberias.Where(b => b.Id == id).Select(b => b.LogoUrl).FirstOrDefaultAsync(),
            Portada => await db.Barberias.Where(b => b.Id == id).Select(b => b.PortadaUrl).FirstOrDefaultAsync(),
            Miembro => await db.Miembros.Where(m => m.Id == id).Select(m => m.FotoUrl).FirstOrDefaultAsync(),
            _ => null
        };
    }

    /// <summary>
    /// Al arrancar: pasa a la tabla aparte las fotos que todavía están dentro de Barberias/Miembros.
    /// Después de la primera vez no encuentra nada (la consulta solo trae filas con base64).
    /// </summary>
    public static async Task MigrarAsync(AppDbContext db)
    {
        var barberias = await db.Barberias
            .Where(b => b.LogoUrl.StartsWith("data:image/") && !b.LogoUrl.StartsWith("data:image/svg") ||
                        b.PortadaUrl.StartsWith("data:image/") && !b.PortadaUrl.StartsWith("data:image/svg"))
            .ToListAsync();
        foreach (var b in barberias)
        {
            if (EsBase64(b.LogoUrl)) b.LogoUrl = await GuardarAsync(db, Logo, b.Id, b.LogoUrl);
            if (EsBase64(b.PortadaUrl)) b.PortadaUrl = await GuardarAsync(db, Portada, b.Id, b.PortadaUrl);
        }
        var miembros = await db.Miembros
            .Where(m => m.FotoUrl.StartsWith("data:image/") && !m.FotoUrl.StartsWith("data:image/svg"))
            .ToListAsync();
        foreach (var m in miembros)
            if (EsBase64(m.FotoUrl)) m.FotoUrl = await GuardarAsync(db, Miembro, m.Id, m.FotoUrl);

        if (barberias.Count + miembros.Count == 0) return;
        await db.SaveChangesAsync();
        Console.WriteLine($"[Imágenes] Se pasaron a la tabla aparte las fotos de {barberias.Count} barbería(s) y {miembros.Count} barbero(s).");
    }
}
