using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    [ModelMetadataType(typeof(ReservaMetadata))]
    public partial class Reserva
    {
        [BsonIgnore, ValidateNever]
        public string CodigoTexto => string.IsNullOrEmpty(codigoReserva) ? $"RV{idSql:D8}" : codigoReserva;

        [BsonIgnore, ValidateNever]
        public string FechaTexto => fechaCreacion.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        [BsonIgnore, ValidateNever]
        public string ExpiraTexto => fechaExpiracion == null
            ? "No expira"
            : fechaExpiracion.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        [BsonIgnore, ValidateNever]
        public string EstadoBadge => estado switch
        {
            "CONFIRMADA" => "bg-success",
            "PENDIENTE" => "bg-warning text-dark",
            "CANCELADA" => "bg-danger",
            "EXPIRADA" => "bg-secondary",
            _ => "bg-dark"
        };

        // Resumen y composición de la reserva
        [BsonIgnore, ValidateNever]
        public string TitularNombre { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public string FechaViajeTexto { get; set; } = "—";

        [BsonIgnore, ValidateNever]
        public string RutaResumen { get; set; } = "—";

        [BsonIgnore, ValidateNever]
        public int CantidadPasajeros { get; set; }

        [BsonIgnore, ValidateNever]
        public Compra? CompraAsociada { get; set; }

        [BsonIgnore, ValidateNever]
        public string EstadoCompra => CompraAsociada?.estado ?? "Sin compra";

        [BsonIgnore, ValidateNever]
        public string EstadoCompraBadge => CompraAsociada?.EstadoBadge ?? "bg-light text-dark";

        [BsonIgnore, ValidateNever]
        public List<Asignacion> AsignacionesDetalle { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public decimal TotalEstimado { get; set; }

        [BsonIgnore, ValidateNever]
        public string TotalTexto { get; set; } = "$ 0.00 USD";

        [BsonIgnore, ValidateNever]
        public bool PuedePagar { get; set; }

        [BsonIgnore, ValidateNever]
        public bool PuedeCancelar { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MotivoNoCancelable { get; set; }

        [BsonIgnore, ValidateNever]
        public string? AvisoExpiracion { get; set; }

        [BsonIgnore, ValidateNever]
        public bool EsStaff { get; set; }

        // Flujo de reserva
        [BsonIgnore, ValidateNever]
        public string VueloPrincipalId { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public string? ItinerarioId { get; set; }

        [BsonIgnore, ValidateNever]
        public string? VueloSegundoTramoId { get; set; }

        [BsonIgnore, ValidateNever]
        public bool EsEscala { get; set; }

        [BsonIgnore, ValidateNever]
        public List<Vuelo> Tramos { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Pasajero> PasajerosFormulario { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> TiposDocumento { get; set; } = new();

        [BsonIgnore]
        [Display(Name = "Acepto las condiciones de la reserva")]
        public bool AceptaCondiciones { get; set; }

        [BsonIgnore, ValidateNever]
        public string AccionConfirmacion { get; set; } = "reservar";

        [BsonIgnore, ValidateNever]
        public string PoliticaRetencionTexto { get; set; } =
            "Las reservas registradas sin pago permanecen en estado PENDIENTE durante exactamente 2 horas antes de expirar y liberar los asientos automáticamente.";

        // Cancelación
        [BsonIgnore, ValidateNever]
        [Display(Name = "Motivo de cancelación")]
        [StringLength(300, MinimumLength = 10, ErrorMessage = "El motivo debe tener entre 10 y 300 caracteres.")]
        public string MotivoCancelacion { get; set; } = string.Empty;

        // Filtros y listados
        [BsonIgnore, ValidateNever]
        [DataType(DataType.Date)]
        public DateTime? FiltroFechaDesde { get; set; }

        [BsonIgnore, ValidateNever]
        [DataType(DataType.Date)]
        public DateTime? FiltroFechaHasta { get; set; }

        [BsonIgnore, ValidateNever]
        public string FiltroEstado { get; set; } = "Todos";

        [BsonIgnore, ValidateNever]
        public string? FiltroCodigoReserva { get; set; }

        [BsonIgnore, ValidateNever]
        public string? FiltroNumeroDocumento { get; set; }

        [BsonIgnore, ValidateNever]
        public bool BusquedaRealizada { get; set; }

        [BsonIgnore, ValidateNever]
        public int PaginaActual { get; set; } = 1;

        [BsonIgnore, ValidateNever]
        public int TotalPaginas { get; set; } = 1;

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> EstadosLista { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Reserva> ListadoReservas { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Vuelo> VuelosProximos { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public string? MensajeExito { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeError { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeInfo { get; set; }
    }

    public class ReservaMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Código de reserva")]
        [ValidateNever]
        public string? codigoReserva { get; set; }

        [Display(Name = "Usuario titular")]
        [ValidateNever]
        public string usuarioId { get; set; } = default!;

        [Display(Name = "Estado")]
        [ValidateNever]
        public string estado { get; set; } = default!;
    }

    // Estructura auxiliar almacenada en HttpContext.Session por claves simples durante los pasos 1-3
    public class ReservaEnCursoSession
    {
        public string VueloPrincipalId { get; set; } = string.Empty;
        public string? ItinerarioId { get; set; }
        public bool EsEscala { get; set; }
        public List<string> TramoVueloIds { get; set; } = new();
        public int PasajerosCount { get; set; }
        public Dictionary<string, int> AsientosPorPasajeroTramo { get; set; } = new();
        public List<Pasajero> Pasajeros { get; set; } = new();
    }
}
