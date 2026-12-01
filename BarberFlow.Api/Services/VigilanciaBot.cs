using BarberFlow.Api.Controllers;
using BarberFlow.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace BarberFlow.Api.Services;

public enum EstadoBot { Conectado, Desconectado, PideQr }

/// <summary>
/// Avisa al barbero (notificación push) cuando el bot de WhatsApp de su barbería lleva un rato caído o se
/// desvinculó y pide escanear el QR, y otra vez cuando vuelve a conectarse. Así se entera él y no sus clientes.
/// </summary>
public static class VigilanciaBot
{
    // Un deploy o un corte corto se arreglan solos en 1-2 minutos: solo se avisa si sigue caído después de esto
    public const int MinutosAntesDeAvisar = 10;

    public record Seguimiento(DateTime? CaidoDesde = null, EstadoBot? Avisado = null);

    /// <summary>Decide si hay que avisar algo según el estado actual del bot y lo que ya se había avisado.</summary>
    public static ((string Titulo, string Cuerpo)? Aviso, Seguimiento Nuevo) Evaluar(Seguimiento s, EstadoBot estado, DateTime ahoraUtc)
    {
        if (estado == EstadoBot.Conectado)
            return (s.Avisado != null
                ? ("✅ Tu bot de WhatsApp volvió a conectarse", "Ya está respondiendo a tus clientes otra vez.")
                : null, new Seguimiento());

        var caidoDesde = s.CaidoDesde ?? ahoraUtc;
        var minutos = (int)(ahoraUtc - caidoDesde).TotalMinutes;
        // Se avisa una vez por caída; solo se vuelve a avisar si pasa de "desconectado" a "pide QR" (hay que hacer algo)
        var toca = minutos >= MinutosAntesDeAvisar &&
                   (s.Avisado == null || (estado == EstadoBot.PideQr && s.Avisado == EstadoBot.Desconectado));
        if (!toca) return (null, s with { CaidoDesde = caidoDesde });

        var aviso = estado == EstadoBot.PideQr
            ? ("⚠️ Tu WhatsApp se desvinculó del bot",
               "Abre el panel → Bot → Vincular WhatsApp (QR) y escanéalo desde el WhatsApp de la barbería " +
               "(Dispositivos vinculados). Mientras tanto el bot no responde a tus clientes.")
            : ("⚠️ Tu bot de WhatsApp está desconectado",
               $"Lleva {minutos} minutos sin conexión y sigue intentando volver solo. Mientras tanto no responde " +
               "a tus clientes ni envía recordatorios. Si no vuelve en un rato, revisa la sección Bot del panel.");
        return (aviso, new Seguimiento(caidoDesde, estado));
    }

    /// <summary>Lee el estado que devuelve /api/status del bot.</summary>
    public static EstadoBot LeerEstado(string json)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var r = doc.RootElement;
        bool Verdadero(string p) => r.TryGetProperty(p, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.True;
        if (Verdadero("conectado")) return EstadoBot.Conectado;
        var qr = r.TryGetProperty("qr", out var q) && q.ValueKind == System.Text.Json.JsonValueKind.String ? q.GetString() : "";
        return Verdadero("sinSesion") || !string.IsNullOrEmpty(qr) ? EstadoBot.PideQr : EstadoBot.Desconectado;
    }
}

/// <summary>Cada 2 minutos revisa el bot de cada barbería que tiene su WhatsApp vinculado.</summary>
public class VigilanciaBotService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly Dictionary<int, VigilanciaBot.Seguimiento> _seguimiento = new();
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public VigilanciaBotService(IServiceScopeFactory scopes) => _scopes = scopes;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Al arrancar (p. ej. después de un deploy) los bots tardan en conectarse: se empieza a revisar después
        await Task.Delay(TimeSpan.FromMinutes(3), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RevisarAsync(); }
            catch (Exception ex) { Console.WriteLine($"[Vigilancia bot] Error: {ex.Message}"); }
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
        }
    }

    public async Task RevisarAsync()
    {
        var botKey = Environment.GetEnvironmentVariable("BOT_API_KEY");
        if (string.IsNullOrWhiteSpace(botKey)) return;

        List<(int Id, string Slug)> barberias;
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            barberias = (await db.Barberias.Where(b => b.BotWhatsApp).Select(b => new { b.Id, b.Slug }).ToListAsync())
                .Select(b => (b.Id, b.Slug)).ToList();
        }
        foreach (var id in _seguimiento.Keys.Where(id => barberias.All(b => b.Id != id)).ToList()) _seguimiento.Remove(id);

        foreach (var (id, slug) in barberias)
        {
            var estado = await ConsultarAsync(slug, botKey);
            var (aviso, nuevo) = VigilanciaBot.Evaluar(_seguimiento.GetValueOrDefault(id) ?? new(), estado, DateTime.UtcNow);
            _seguimiento[id] = nuevo;
            if (aviso == null) continue;
            var (enviadas, _, _) = await NotificacionesPush.EnviarAsync(id, NotificacionesPush.Bot, aviso.Value.Titulo, aviso.Value.Cuerpo, "bot-estado");
            Console.WriteLine($"[Vigilancia bot] {slug}: {estado} → aviso \"{aviso.Value.Titulo}\" enviado a {enviadas} celular(es).");
        }
    }

    private static async Task<EstadoBot> ConsultarAsync(string slug, string botKey)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, PublicController.UrlBot("/api/status", slug) + "&vigilancia=1");
            req.Headers.Add(RequiereBotKeyAttribute.Header, botKey);
            using var resp = await Http.SendAsync(req);
            return resp.IsSuccessStatusCode ? VigilanciaBot.LeerEstado(await resp.Content.ReadAsStringAsync()) : EstadoBot.Desconectado;
        }
        catch { return EstadoBot.Desconectado; }
    }
}
