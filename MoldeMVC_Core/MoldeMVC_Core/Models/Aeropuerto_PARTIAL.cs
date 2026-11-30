using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    [ModelMetadataType(typeof(AeropuertoMetadata))]
    public partial class Aeropuerto
    {
        [BsonIgnore, ValidateNever]
        public string EstadoTexto => activo ? "Activo" : "Inactivo";

        [BsonIgnore, ValidateNever]
        public string Etiqueta => $"{localidad} ({codigoIATA})";

        [BsonIgnore, ValidateNever]
        public List<Aeropuerto> ListadoAeropuertos { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Ruta> ListadoRutasRelacionadas { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public Aeropuerto? AeropuertoEnEdicion { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeExito { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeError { get; set; }
    }

    public class AeropuertoMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Código IATA")]
        [Required(ErrorMessage = "El código IATA es obligatorio.")]
        [StringLength(3, MinimumLength = 3, ErrorMessage = "El código IATA debe tener 3 letras.")]
        [RegularExpression("^[A-Za-z]{3}$", ErrorMessage = "El código IATA debe contener exactamente 3 letras.")]
        public string codigoIATA { get; set; } = default!;

        [Display(Name = "Nombre oficial")]
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(120, ErrorMessage = "El nombre no puede superar 120 caracteres.")]
        public string nombre { get; set; } = default!;

        [Display(Name = "Localidad / Ciudad")]
        [Required(ErrorMessage = "La localidad es obligatoria.")]
        [StringLength(120, ErrorMessage = "La localidad no puede superar 120 caracteres.")]
        public string localidad { get; set; } = default!;

        [Display(Name = "Operativo / activo")]
        public bool activo { get; set; }
    }
}
