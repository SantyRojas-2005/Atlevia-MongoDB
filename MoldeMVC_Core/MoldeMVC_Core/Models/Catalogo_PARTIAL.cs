using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    [ModelMetadataType(typeof(CatalogoMetadata))]
    public partial class Catalogo
    {
        [BsonIgnore, ValidateNever]
        public string Etiqueta => $"{codigo} — {descripcion}";

        [BsonIgnore, ValidateNever]
        public List<Catalogo> ListadoCatalogos { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public Catalogo? CatalogoEnEdicion { get; set; }

        [BsonIgnore, ValidateNever]
        public string FiltroTipo { get; set; } = "Todos";

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> ListaTipos { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public int ReferenciasEnUso { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeExito { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeError { get; set; }
    }

    public class CatalogoMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Tipo de catálogo")]
        [Required(ErrorMessage = "El tipo de catálogo es obligatorio.")]
        [StringLength(60, ErrorMessage = "El tipo no puede superar 60 caracteres.")]
        public string tipo { get; set; } = default!;

        [Display(Name = "Código")]
        [Required(ErrorMessage = "El código es obligatorio.")]
        [StringLength(40, ErrorMessage = "El código no puede superar 40 caracteres.")]
        public string codigo { get; set; } = default!;

        [Display(Name = "Descripción")]
        [Required(ErrorMessage = "La descripción es obligatoria.")]
        [StringLength(200, ErrorMessage = "La descripción no puede superar 200 caracteres.")]
        public string descripcion { get; set; } = default!;
    }
}
