namespace BarberFlow.Api.Models;

public class BarberoUser
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string NombreCompleto { get; set; } = string.Empty;
    public DateTime FechaRegistro { get; set; } = DateTime.UtcNow;
    public DateTime? AceptoPrivacidadUtc { get; set; } // Prueba de la autorización (Ley 1581 de 2012)
    public int SesionVersion { get; set; } // sube al cambiar la contraseña: cierra las sesiones anteriores

    // Recuperación de contraseña por WhatsApp (código de 6 dígitos cifrado)
    public string? CodigoRecuperacionHash { get; set; }
    public DateTime? CodigoRecuperacionVence { get; set; }
    public int CodigoRecuperacionIntentos { get; set; }
    public DateTime? CodigoRecuperacionEnviado { get; set; }

    public Barberia? Barberia { get; set; }
}

public class Barberia
{
    public int Id { get; set; }
    public int BarberoUserId { get; set; }
    public BarberoUser? BarberoUser { get; set; }

    public string Nombre { get; set; } = "Mi Barbería Pro";
    public string Slug { get; set; } = "mi-barberia";
    public string Descripcion { get; set; } = "Cortes clásicos, degradados y perfilado de barba.";
    public string Direccion { get; set; } = "";
    public string TelefonoWhatsApp { get; set; } = "";
    public string LogoUrl { get; set; } = "";
    public string ColorPrimario { get; set; } = "#2563EB"; // Color de marca de la página pública
    public string PortadaUrl { get; set; } = "";           // Imagen de fondo/portada de la página pública
    public string PortadaPosicion { get; set; } = "50 50"; // Encuadre de la foto: "x y" en % (qué parte se ve) y, opcional, "x y zoom" (zoom 100–300 %)
    public string HorarioSemanal { get; set; } = "";       // JSON con los rangos de cada día (ver Services/HorarioSemanal.cs)
    public string DiasEspeciales { get; set; } = "";       // JSON {"2026-12-23":{"cerrado":false,"rangos":[...]}}: horario de una fecha puntual
    public int DiasMaximoReserva { get; set; } = 30;       // Hasta cuántos días adelante se puede reservar
    public int HorasLimiteCancelar { get; set; } = 2;      // El cliente cancela/reprograma hasta X horas antes (0 = siempre)
    public string ReaccionesPortada { get; set; } = "";
    public string ReaccionesLogo { get; set; } = "";       // Igual, para la foto de perfil (logo); se reinicia al cambiar el logo    // JSON {"corazon":3,"fuego":1,...}; se reinicia al cambiar la portada
    public string HorarioTexto { get; set; } = "Lunes a Sábado 9:00 AM - 8:00 PM";

    // Horarios laborales base (de qué hora a qué hora trabaja la barbería)
    public string HoraApertura { get; set; } = "09:00"; // Formato 24h ej: 09:00
    public string HoraCierre { get; set; } = "20:00";   // Formato 24h ej: 20:00
    public int IntervaloMinutos { get; set; } = 10;     // Las horas de inicio van cada 5, 10, 15 o 30 min (las barberías antiguas pueden tener 40)
    public int MinutosLimpieza { get; set; } = 0;       // Tiempo para limpiar después de cada cita (0, 5 o 10 min); ocupa la agenda
    public int MinutosAnticipacion { get; set; } = 30;  // Mínimo de minutos entre "ahora" y la hora reservada (mismo día)

    // Mensajes automáticos del bot a los clientes
    public bool RecordatoriosActivos { get; set; } = true; // Recordar la cita por WhatsApp
    public int HorasRecordatorio { get; set; } = 2;        // (anterior: un solo recordatorio) se conserva por compatibilidad
    public string HorasRecordatorios { get; set; } = "24,2"; // Uno o varios: horas antes de la cita (48, 24, 12, 6, 3, 2, 1)
    public bool PedirOpinionActivo { get; set; } = true;   // Pedir calificación 1 hora después de la cita
    public int MinutosPausaBot { get; set; } = 30;       // Si el barbero responde a mano en un chat, el bot se calla ese tiempo
    public string DiasLaborales { get; set; } = "1,2,3,4,5,6"; // 1=Lun, 2=Mar, 3=Mié, 4=Jue, 5=Vie, 6=Sáb, 0=Dom

    // Activar o desactivar selector de barbero
    public bool MostrarSelectorBarbero { get; set; } = false;

    // Colecciones
    public List<Servicio> Servicios { get; set; } = new();
    public List<MiembroEquipo> Miembros { get; set; } = new();
    public List<Cita> Citas { get; set; } = new();
    public List<HorarioBloqueo> Bloqueos { get; set; } = new();
    public List<Valoracion> Valoraciones { get; set; } = new();

    // Métodos de pago y transferencias (Nequi, Bancolombia, Efectivo)
    public string DatosPago { get; set; } = "Aceptamos efectivo en el local.";
    public string NumeroNequi { get; set; } = "";
    public string NumeroDaviplata { get; set; } = "";
    public string TitularCuenta { get; set; } = "";

    // Configuración y plantillas del Bot (ya presentes en la base de datos)
    public bool BotActivo { get; set; } = true;
    public bool BotWhatsApp { get; set; } // Tiene su propio WhatsApp vinculado al bot (cada barbería el suyo)
    public string MensajeBienvenidaBot { get; set; } = "¡Hola! 💈 Bienvenido a {barberia}. ¿En qué podemos ayudarte hoy?\n\n1️⃣ Agendar una cita\n2️⃣ Ver precios y servicios\n3️⃣ Horarios y ubicación";
    public string MensajeDerivacionHumana { get; set; } = "He recibido tu mensaje. En este momento el barbero está en servicio con un cliente ✂️💈. Tan pronto termine su turno, te responderá personalmente por este chat. ¡Muchas gracias por tu paciencia!";
    public string PlantillaConfirmacion { get; set; } = "";
    public string PlantillaRecordatorio { get; set; } = "";

    // Anuncio Matutino Inteligente
    public bool AnuncioMatutinoActivo { get; set; } = true;
    public string HoraAnuncioSemana { get; set; } = "08:00"; // Lunes a Viernes (HH:mm)
    public string HoraAnuncioSabado { get; set; } = "08:00"; // Sábados (HH:mm)
    public string HoraAnuncioDomingo { get; set; } = "09:00"; // Domingos (HH:mm)
}

public class BotReglaRespuesta
{
    public int Id { get; set; }
    public int BarberiaId { get; set; }
    public string PalabrasClave { get; set; } = string.Empty;
    public string Respuesta { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
}

public class Valoracion
{
    public int Id { get; set; }
    public int BarberiaId { get; set; }
    public string NombreCliente { get; set; } = string.Empty;
    public int Estrellas { get; set; } = 5; // 1 a 5 estrellas
    public string Comentario { get; set; } = string.Empty;
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
}

public class Servicio
{
    public int Id { get; set; }
    public int BarberiaId { get; set; }
    public string Categoria { get; set; } = "Cortes"; // Cortes, Barba, Limpieza facial, Combos
    public string Nombre { get; set; } = string.Empty;
    public decimal Precio { get; set; }
    public int DuracionMinutos { get; set; } = 30;
    public string Descripcion { get; set; } = string.Empty;
    public string Icono { get; set; } = "scissors";
    public bool Activo { get; set; } = true;
}

public class MiembroEquipo
{
    public int Id { get; set; }
    public int BarberiaId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Rol { get; set; } = "Master Barber";
    public string FotoUrl { get; set; } = "";
    public bool Activo { get; set; } = true;
    public string HorarioSemanal { get; set; } = "";       // Horario propio del barbero (vacío = el de la barbería)
}

public class Cita
{
    public int Id { get; set; }
    public int BarberiaId { get; set; }
    public int? ServicioId { get; set; }
    public Servicio? Servicio { get; set; }
    public int? MiembroEquipoId { get; set; }
    public MiembroEquipo? MiembroEquipo { get; set; }

    public string CodigoReserva { get; set; } = string.Empty;
    public string NombreCliente { get; set; } = string.Empty;
    public string TelefonoCliente { get; set; } = string.Empty;
    public string Fecha { get; set; } = string.Empty; // YYYY-MM-DD
    public string Hora { get; set; } = string.Empty;  // Ej: 09:00am o 10:30am
    public decimal Total { get; set; }
    public string Estado { get; set; } = "Confirmada";
    public DateTime CreadaUtc { get; set; } = DateTime.UtcNow;

    // Token aleatorio para los enlaces públicos (reseña / reagendar): nunca usar el Id en esos enlaces
    public string TokenPublico { get; set; } = string.Empty;
    // Momento en que el cliente dejó su reseña (una sola por cita)
    public DateTime? CalificadaUtc { get; set; }

    public const int LargoTokenPublico = 32;
    public static string NuevoTokenPublico() =>
        System.Security.Cryptography.RandomNumberGenerator.GetHexString(LargoTokenPublico, lowercase: true);
}

public class HorarioBloqueo
{
    public int Id { get; set; }
    public int BarberiaId { get; set; }
    public string Fecha { get; set; } = string.Empty;
    public string? Hora { get; set; }
    public string Motivo { get; set; } = "Descanso / No disponible";
}

public class ClienteUsuario
{
    public int Id { get; set; }
    public int BarberiaId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Telefono { get; set; } = string.Empty; // WhatsApp
    public string Genero { get; set; } = "Hombre"; // Hombre, Mujer, Otro
    public string PasswordHash { get; set; } = string.Empty;
    public DateTime FechaRegistro { get; set; } = DateTime.UtcNow;
    public DateTime? AceptoPrivacidadUtc { get; set; } // Prueba de la autorización (Ley 1581 de 2012)
    public int SesionVersion { get; set; } // sube al cambiar la contraseña: cierra las sesiones anteriores

    // Recuperación de contraseña por WhatsApp (código de 6 dígitos cifrado)
    public string? CodigoRecuperacionHash { get; set; }
    public DateTime? CodigoRecuperacionVence { get; set; }
    public int CodigoRecuperacionIntentos { get; set; }
    public DateTime? CodigoRecuperacionEnviado { get; set; }
}

// Celular (o navegador) del barbero que recibe notificaciones push del panel
public class SuscripcionPush
{
    public int Id { get; set; }
    public int BarberiaId { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public string P256dh { get; set; } = string.Empty;
    public string Auth { get; set; } = string.Empty;
    public string Dispositivo { get; set; } = string.Empty;
    public bool AvisarNuevas { get; set; } = true;
    public bool AvisarCancelaciones { get; set; } = true;
    public bool ResumenMatutino { get; set; } = true;
    public string HoraResumen { get; set; } = "07:00";
    public string UltimoResumen { get; set; } = string.Empty; // fecha (yyyy-MM-dd) del último resumen enviado
    public DateTime CreadoUtc { get; set; } = DateTime.UtcNow;
    // Desde cuándo el servicio de push dice que este celular "no existe" (null = funciona).
    // Un solo error puede ser pasajero: la suscripción solo se borra si sigue fallando varios días.
    public DateTime? FallandoDesdeUtc { get; set; }
}

// Valores internos del sistema (ej. las llaves VAPID de las notificaciones push)
public class ConfiguracionSistema
{
    public string Clave { get; set; } = string.Empty;
    public string Valor { get; set; } = string.Empty;
}

// Lista de espera: clientes que quieren turno un día que está lleno
public class ListaEspera
{
    public int Id { get; set; }
    public int BarberiaId { get; set; }
    public string Fecha { get; set; } = string.Empty;       // yyyy-MM-dd
    public int ServicioId { get; set; }
    public int? MiembroEquipoId { get; set; }                // null = con cualquier barbero
    public string NombreCliente { get; set; } = string.Empty;
    public string TelefonoCliente { get; set; } = string.Empty;
    public string Franja { get; set; } = "todo";             // todo, manana, tarde, noche
    public string Estado { get; set; } = "Esperando";        // Esperando, Avisado, Reservó
    public DateTime CreadoUtc { get; set; } = DateTime.UtcNow;
    public DateTime? AvisadoUtc { get; set; }
}
