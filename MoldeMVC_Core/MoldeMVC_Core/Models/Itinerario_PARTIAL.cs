using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    [ModelMetadataType(typeof(ItinerarioMetadata))]
    public partial class Itinerario
    {
        [BsonIgnore, ValidateNever]
        public int NumeroTramos => tramos.Count;

        [BsonIgnore, ValidateNever]
        public string EstadoBadge => estado == "ACTIVO" ? "bg-success" : "bg-secondary";

        [BsonIgnore, ValidateNever]
        public List<Vuelo> TramosResueltos { get; set; } = new();

        [BsonIgnore]
        [Display(Name = "Vuelos del itinerario (2 a 4 tramos)")]
        public List<string> VuelosSeleccionadosIds { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Itinerario> ListadoItinerarios { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> ListaEstados { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> ListaVuelosDisponibles { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public string? MensajeExito { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeError { get; set; }
    }

    public class ItinerarioMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Referencia")]
        [Required(ErrorMessage = "La referencia del itinerario es obligatoria.")]
        [StringLength(30, MinimumLength = 3, ErrorMessage = "La referencia debe tener entre 3 y 30 caracteres.")]
        public string referencia { get; set; } = default!;

        [Display(Name = "Nombre del itinerario")]
        [Required(ErrorMessage = "El nombre del itinerario es obligatorio.")]
        [StringLength(160, MinimumLength = 3, ErrorMessage = "El nombre debe tener entre 3 y 160 caracteres.")]
        public string nombre { get; set; } = default!;

        [Display(Name = "Estado")]
        [Required(ErrorMessage = "Seleccione el estado del itinerario.")]
        public string estado { get; set; } = default!;

        [ValidateNever]
        public List<TramoItinerario> tramos { get; set; } = new();
    }
}
