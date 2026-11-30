using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    [ModelMetadataType(typeof(AeronaveMetadata))]
    public partial class Aeronave
    {
        [BsonIgnore, ValidateNever]
        public int VuelosProximos { get; set; }

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> ListaEstados { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Aeronave> ListadoAeronaves { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public Aeronave? AeronaveSeleccionada { get; set; }

        [BsonIgnore, ValidateNever]
        public List<Vuelo> VuelosAsignados { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public string? MensajeExito { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeError { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeAdvertencia { get; set; }

        [BsonIgnore, ValidateNever]
        public string ModeloTexto => modelo != null ? $"{modelo.fabricante} {modelo.nombre}" : "Embraer Phenom 300E";

        [BsonIgnore, ValidateNever]
        public string EstadoTexto => estado == "DISPONIBLE" ? "Disponible" : "No disponible";

        [BsonIgnore, ValidateNever]
        public string EstadoBadge => estado == "DISPONIBLE" ? "bg-success" : "bg-danger";

        public static List<AsientoAeronave> ObtenerAsientosPhenom300E() => new()
        {
            new() { numeroAsiento = 1, codigo = "1D", fila = 1, lado = "D", ubicacion = "Fila 1, lado derecho, ventanilla (junto a la cabina de mando)" },
            new() { numeroAsiento = 2, codigo = "2D", fila = 2, lado = "D", ubicacion = "Fila 2, lado derecho, ventanilla" },
            new() { numeroAsiento = 3, codigo = "2I", fila = 2, lado = "I", ubicacion = "Fila 2, lado izquierdo, ventanilla (después de la puerta)" },
            new() { numeroAsiento = 4, codigo = "3D", fila = 3, lado = "D", ubicacion = "Fila 3, lado derecho, ventanilla" },
            new() { numeroAsiento = 5, codigo = "3I", fila = 3, lado = "I", ubicacion = "Fila 3, lado izquierdo, ventanilla" },
            new() { numeroAsiento = 6, codigo = "4D", fila = 4, lado = "D", ubicacion = "Fila 4, lado derecho, ventanilla (junto al baño)" },
            new() { numeroAsiento = 7, codigo = "4I", fila = 4, lado = "I", ubicacion = "Fila 4, lado izquierdo, ventanilla" }
        };
    }

    public class AeronaveMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Matrícula / identificador")]
        [Required(ErrorMessage = "La matrícula es obligatoria.")]
        [StringLength(15, MinimumLength = 2, ErrorMessage = "La matrícula debe tener entre 2 y 15 caracteres.")]
        public string matricula { get; set; } = default!;

        [Display(Name = "Estado operativo")]
        [Required(ErrorMessage = "El estado operativo es obligatorio.")]
        public string estado { get; set; } = default!;

        [ValidateNever]
        public ModeloAeronave modelo { get; set; } = default!;

        [ValidateNever]
        public List<AsientoAeronave> asientos { get; set; } = new();
    }
}
