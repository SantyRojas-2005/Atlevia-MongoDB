using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    [ModelMetadataType(typeof(AsignacionMetadata))]
    public partial class Asignacion
    {
        [BsonIgnore, ValidateNever]
        public Vuelo? VueloAsociado { get; set; }

        [BsonIgnore, ValidateNever]
        public Pasajero? PasajeroAsociado { get; set; }

        [BsonIgnore, ValidateNever]
        public Reserva? ReservaAsociada { get; set; }

        [BsonIgnore, ValidateNever]
        public int OrdenTramo { get; set; }

        [BsonIgnore, ValidateNever]
        public string ImporteTexto => "$ " + importeTramo.ToString("N2", CultureInfo.InvariantCulture) + " USD";

        [BsonIgnore, ValidateNever]
        public string FechaAsignacionTexto => fechaAsignacion.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        [BsonIgnore, ValidateNever]
        public string CodigoAsiento => numeroAsiento switch
        {
            1 => "1D",
            2 => "2D",
            3 => "2I",
            4 => "3D",
            5 => "3I",
            6 => "4D",
            7 => "4I",
            _ => numeroAsiento.ToString()
        };

        // Propiedades auxiliares para Check-in
        [BsonIgnore]
        [Display(Name = "Código de reserva")]
        [RegularExpression(@"^RV\d{8}$", ErrorMessage = "El código debe tener el formato RV00000000.")]
        public string FiltroCodigoReserva { get; set; } = string.Empty;

        [BsonIgnore]
        [Display(Name = "Número de documento del pasajero")]
        [StringLength(20, MinimumLength = 5, ErrorMessage = "Ingrese entre 5 y 20 caracteres.")]
        public string FiltroNumeroDocumento { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public bool BusquedaRealizada { get; set; }

        [BsonIgnore, ValidateNever]
        public bool ElegibleCheckIn { get; set; }

        [BsonIgnore, ValidateNever]
        public string MotivoElegibilidad { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public string EstadoCheckInTexto => checkIn?.estado ?? "—";

        [BsonIgnore, ValidateNever]
        public string FechaCheckInTexto => checkIn != null
            ? checkIn.fechaRegistro.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
            : string.Empty;

        [BsonIgnore, ValidateNever]
        public List<Asignacion> AsignacionesCheckIn { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<string> AsignacionesSeleccionadas { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public string? MensajeExito { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeError { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeInfo { get; set; }
    }

    public class AsignacionMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [ValidateNever]
        public string reservaId { get; set; } = default!;

        [ValidateNever]
        public string pasajeroId { get; set; } = default!;

        [ValidateNever]
        public string vueloId { get; set; } = default!;

        [ValidateNever]
        public string estado { get; set; } = default!;

        [Range(1, 7, ErrorMessage = "El número de asiento debe estar entre 1 y 7.")]
        public int numeroAsiento { get; set; }
    }
}
