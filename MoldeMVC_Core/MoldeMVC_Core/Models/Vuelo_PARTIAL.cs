using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    [ModelMetadataType(typeof(VueloMetadata))]
    public partial class Vuelo
    {
        // Campos de formulario CRUD
        [BsonIgnore]
        public int? frecuenciaIdSql { get; set; }

        [BsonIgnore]
        public string? aeronaveId { get; set; }

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> ListaFrecuencias { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> ListaAeronaves { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> ListaEstados { get; set; } = new();

        // Propiedades de búsqueda, resultados, disponibilidad y administración de vuelos
        [BsonIgnore, ValidateNever]
        public string OrigenBusqueda { get; set; } = "UIO";

        [BsonIgnore, ValidateNever]
        public string DestinoBusqueda { get; set; } = "GYE";

        [BsonIgnore, ValidateNever]
        public string OrigenNombre { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public string DestinoNombre { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        [DataType(DataType.Date)]
        public DateTime FechaBusqueda { get; set; } = DateTime.Today;

        [BsonIgnore, ValidateNever]
        [Range(1, 7, ErrorMessage = "La cantidad de pasajeros debe estar entre 1 y 7.")]
        public int CantidadPasajeros { get; set; } = 1;

        [BsonIgnore, ValidateNever]
        public string FiltroHorario { get; set; } = "Todos";

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> AeropuertosOrigen { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> AeropuertosDestino { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> OpcionesHorario { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<DestinoResumen> DestinosResumen { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<HorarioOperacion> HorariosOperacion { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<OpcionItinerario> OpcionesItinerario { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public bool EsEscala { get; set; }

        [BsonIgnore, ValidateNever]
        public string? ItinerarioId { get; set; }

        [BsonIgnore, ValidateNever]
        public string? Tramo2Id { get; set; }

        [BsonIgnore, ValidateNever]
        public List<Vuelo> TramosRelacionados { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public string FechaConsultaTexto { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public string? MensajeAdvertencia { get; set; }

        [BsonIgnore, ValidateNever]
        public bool PuedeContinuar { get; set; }

        // Propiedades de administración de vuelos e itinerarios
        [BsonIgnore, ValidateNever]
        public string TabActivo { get; set; } = "vuelos";

        [BsonIgnore, ValidateNever]
        public DateTime FiltroFechaDesde { get; set; } = DateTime.Today.AddDays(-7);

        [BsonIgnore, ValidateNever]
        public DateTime FiltroFechaHasta { get; set; } = DateTime.Today.AddDays(30);

        [BsonIgnore, ValidateNever]
        public string FiltroRutaId { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public string FiltroEstado { get; set; } = "Todos";

        [BsonIgnore, ValidateNever]
        public DateTime GenerarDesde { get; set; } = DateTime.Today;

        [BsonIgnore, ValidateNever]
        public DateTime GenerarHasta { get; set; } = DateTime.Today.AddDays(14);

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> ListaRutas { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Vuelo> ListadoVuelos { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Ruta> ListadoRutas { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Itinerario> ListadoItinerarios { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> ListaVuelosParaItinerario { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<string> ConflictosDetectados { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public string? MensajeExito { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeError { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeInformativo { get; set; }

        private static readonly string[] Dias = { "", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo" };

        [BsonIgnore, ValidateNever]
        public int AsientosOcupados { get; set; }

        [BsonIgnore, ValidateNever]
        public int AsientosReservados { get; set; }

        [BsonIgnore, ValidateNever]
        public int AsientosConfirmados { get; set; }

        [BsonIgnore, ValidateNever]
        public List<AsientoVuelo> Asientos { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public string CodigoVuelo => $"VIP{idSql:D5}";

        [BsonIgnore, ValidateNever]
        public decimal Precio => ruta?.tarifaReferencial ?? 0m;

        [BsonIgnore, ValidateNever]
        public string PrecioTexto => "$ " + Precio.ToString("N2", CultureInfo.InvariantCulture) + " USD";

        [BsonIgnore, ValidateNever]
        public string RutaTexto => ruta != null ? ruta.origen.codigoIATA + " → " + ruta.destino.codigoIATA : string.Empty;

        [BsonIgnore, ValidateNever]
        public string RutaLocalidadesTexto => ruta != null ? ruta.origen.localidad + " → " + ruta.destino.localidad : string.Empty;

        [BsonIgnore, ValidateNever]
        public string OrigenTexto => ruta != null ? ruta.origen.localidad + " (" + ruta.origen.codigoIATA + ")" : string.Empty;

        [BsonIgnore, ValidateNever]
        public string DestinoTexto => ruta != null ? ruta.destino.localidad + " (" + ruta.destino.codigoIATA + ")" : string.Empty;

        [BsonIgnore, ValidateNever]
        public string FechaTexto => fechaOperacion.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        [BsonIgnore, ValidateNever]
        public bool EsPasado
        {
            get
            {
                var fechaVuelo = fechaOperacion.Date;
                if (fechaVuelo < DateTime.Today) return true;
                if (fechaVuelo == DateTime.Today &&
                    frecuencia != null &&
                    TimeSpan.TryParse(frecuencia.horaSalida, out var horaSal))
                {
                    return fechaVuelo.Add(horaSal) <= DateTime.Now;
                }
                return false;
            }
        }

        [BsonIgnore, ValidateNever]
        public string DiaTexto => frecuencia != null && frecuencia.diaSemana >= 1 && frecuencia.diaSemana <= 7 ? Dias[frecuencia.diaSemana] : string.Empty;

        [BsonIgnore, ValidateNever]
        public string HoraSalidaCorta => frecuencia != null ? Hora(frecuencia.horaSalida) : string.Empty;

        [BsonIgnore, ValidateNever]
        public string HoraLlegadaCorta => frecuencia != null ? Hora(frecuencia.horaLlegada) : string.Empty;

        [BsonIgnore, ValidateNever]
        public string HorarioTexto => frecuencia != null ? Hora(frecuencia.horaSalida) + " – " + Hora(frecuencia.horaLlegada) : string.Empty;

        [BsonIgnore, ValidateNever]
        public string FranjaHoraria
        {
            get
            {
                if (frecuencia == null || !TimeSpan.TryParse(frecuencia.horaSalida, out var ts)) return "Mañana";
                if (ts.Hours < 12) return "Mañana";
                if (ts.Hours < 18) return "Tarde";
                return "Noche";
            }
        }

        [BsonIgnore, ValidateNever]
        public bool TieneAeronave => aeronave != null;

        [BsonIgnore, ValidateNever]
        public string AeronaveTexto => aeronave == null ? "Sin asignar" : aeronave.matricula + " · " + aeronave.fabricante + " " + aeronave.modelo;

        [BsonIgnore, ValidateNever]
        public int? Capacidad => aeronave?.capacidadAsientos;

        [BsonIgnore, ValidateNever]
        public int? AsientosDisponibles => aeronave == null ? null : Math.Max(0, aeronave.capacidadAsientos - AsientosOcupados);

        [BsonIgnore, ValidateNever]
        public string DisponibilidadTexto => AsientosDisponibles == null ? "Sin aeronave" : AsientosDisponibles + " de " + Capacidad + " disponibles";

        [BsonIgnore, ValidateNever]
        public string ClaseDisponibilidad => AsientosDisponibles == null ? "bg-secondary" : AsientosDisponibles == 0 ? "bg-danger" : AsientosDisponibles <= 2 ? "bg-warning text-dark" : "bg-success";

        [BsonIgnore, ValidateNever]
        public string EstadoBadge => estado switch
        {
            "CONFIRMADO" => "bg-success",
            "PROGRAMADO" => "bg-primary",
            "COMPLETADO" => "bg-secondary",
            "CANCELADO" => "bg-danger",
            _ => "bg-dark"
        };

        private static string Hora(string hora) => hora.Length >= 5 ? hora.Substring(0, 5) : hora;

        public static void CalcularOcupacion(IEnumerable<Vuelo> vuelos, IEnumerable<Asignacion> asignacionesQueOcupan)
        {
            var porVuelo = asignacionesQueOcupan.GroupBy(a => a.vueloId).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var vuelo in vuelos)
            {
                if (porVuelo.TryGetValue(vuelo._id, out var lista))
                {
                    vuelo.AsientosOcupados = lista.Select(x => x.numeroAsiento).Distinct().Count();
                    vuelo.AsientosConfirmados = lista.Where(x => x.estado == "CONFIRMADA").Select(x => x.numeroAsiento).Distinct().Count();
                    vuelo.AsientosReservados = lista.Where(x => x.estado == "PENDIENTE").Select(x => x.numeroAsiento).Distinct().Count();
                }
                else
                {
                    vuelo.AsientosOcupados = 0;
                    vuelo.AsientosConfirmados = 0;
                    vuelo.AsientosReservados = 0;
                }
            }
        }

        public void CalcularAsientos(Aeronave? aeronaveCompleta, IEnumerable<Asignacion> asignacionesQueOcupan)
        {
            var mapaAsignaciones = asignacionesQueOcupan
                .Where(a => a.vueloId == _id)
                .GroupBy(a => a.numeroAsiento)
                .ToDictionary(g => g.Key, g => g.First().estado);

            AsientosOcupados = mapaAsignaciones.Count;
            AsientosConfirmados = mapaAsignaciones.Values.Count(e => e == "CONFIRMADA");
            AsientosReservados = mapaAsignaciones.Values.Count(e => e == "PENDIENTE");

            var asientosBase = aeronaveCompleta?.asientos;
            if ((asientosBase == null || asientosBase.Count == 0) && aeronave != null)
            {
                asientosBase = Aeronave.ObtenerAsientosPhenom300E();
            }

            Asientos = asientosBase == null
                ? new List<AsientoVuelo>()
                : asientosBase.OrderBy(a => a.numeroAsiento).Select(a =>
                {
                    mapaAsignaciones.TryGetValue(a.numeroAsiento, out var estadoAsig);
                    var ocupado = estadoAsig == "CONFIRMADA";
                    var reservado = estadoAsig == "PENDIENTE";
                    var estadoVisual = ocupado ? "OCUPADO" : reservado ? "RESERVADO" : "DISPONIBLE";
                    var colorEstado = ocupado ? "Rojo" : reservado ? "Morado" : "Verde";
                    var claseCss = ocupado ? "asiento-ocupado" : reservado ? "asiento-reservado" : "asiento-disponible";
                    var ladoTexto = a.lado == "D" ? "lado derecho" : "lado izquierdo";

                    return new AsientoVuelo
                    {
                        NumeroAsiento = a.numeroAsiento,
                        Codigo = a.codigo,
                        Fila = a.fila,
                        Lado = a.lado,
                        Ubicacion = a.ubicacion,
                        Ocupado = ocupado,
                        Reservado = reservado,
                        EstadoVisual = estadoVisual,
                        ColorEstado = colorEstado,
                        ClaseCss = claseCss,
                        AriaLabel = $"Asiento {a.codigo}, {ladoTexto}, fila {a.fila}, {estadoVisual.ToLowerInvariant()}"
                    };
                }).ToList();
        }
    }

    public class VueloMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Fecha de operación")]
        [Required(ErrorMessage = "La fecha de operación es obligatoria.")]
        [DataType(DataType.Date)]
        public DateTime fechaOperacion { get; set; }

        [Display(Name = "Estado")]
        [Required(ErrorMessage = "El estado es obligatorio.")]
        [StringLength(20)]
        public string estado { get; set; } = default!;

        [Display(Name = "Ruta")]
        [ValidateNever]
        public RutaVuelo ruta { get; set; } = default!;

        [Display(Name = "Frecuencia")]
        [ValidateNever]
        public FrecuenciaVuelo frecuencia { get; set; } = default!;

        [Display(Name = "Aeronave")]
        [ValidateNever]
        public AeronaveVuelo? aeronave { get; set; }

        [Display(Name = "Frecuencia (ruta, día y horario)")]
        [Required(ErrorMessage = "Seleccione una frecuencia.")]
        public int? frecuenciaIdSql { get; set; }

        [Display(Name = "Aeronave")]
        public string? aeronaveId { get; set; }
    }

    public class AsientoVuelo
    {
        public int NumeroAsiento { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public int Fila { get; set; }
        public string Lado { get; set; } = string.Empty;
        public string Ubicacion { get; set; } = string.Empty;
        public bool Ocupado { get; set; }
        public bool Reservado { get; set; }
        public bool Disponible => !Ocupado && !Reservado;
        public string EstadoVisual { get; set; } = "DISPONIBLE";
        public string ColorEstado { get; set; } = "Verde";
        public string ClaseCss { get; set; } = "asiento-disponible";
        public string AriaLabel { get; set; } = string.Empty;
        public string EstadoTexto => EstadoVisual switch { "OCUPADO" => "Ocupado", "RESERVADO" => "Reservado", _ => "Disponible" };
    }

    public class DestinoResumen
    {
        public string CodigoIATA { get; set; } = string.Empty;
        public string Titulo { get; set; } = string.Empty;
        public string Subtitulo { get; set; } = string.Empty;
        public string DiasOperacion { get; set; } = string.Empty;
        public string TarifaTexto { get; set; } = string.Empty;
    }

    public class HorarioOperacion
    {
        public string Ruta { get; set; } = string.Empty;
        public string Dias { get; set; } = string.Empty;
        public string Horarios { get; set; } = string.Empty;
    }

    public class OpcionItinerario
    {
        public bool EsEscala { get; set; }
        public string? ItinerarioId { get; set; }
        public string VueloPrincipalId { get; set; } = string.Empty;
        public string? VueloSegundoTramoId { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string Subtitulo { get; set; } = string.Empty;
        public string CodigoResumen { get; set; } = string.Empty;
        public string FechaTexto { get; set; } = string.Empty;
        public string HorarioTotal { get; set; } = string.Empty;
        public string FranjaHoraria { get; set; } = "Mañana";
        public int TotalDisponibles { get; set; }
        public decimal TarifaPorPasajero { get; set; }
        public string TarifaTexto { get; set; } = string.Empty;
        public bool Comercializable { get; set; }
        public bool Cancelado { get; set; }
        public string? MensajeEstado { get; set; }
        public List<Vuelo> Tramos { get; set; } = new();
    }
}
