using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    [ModelMetadataType(typeof(RutaMetadata))]
    public partial class Ruta
    {
        private static readonly string[] DiasCortos = { "", "Lun", "Mar", "Mié", "Jue", "Vie", "Sáb", "Dom" };

        [BsonIgnore, ValidateNever]
        public List<Ruta> ListadoRutas { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public Ruta? RutaEnEdicion { get; set; }

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> ListaAeropuertos { get; set; } = new();

        [BsonIgnore]
        [Display(Name = "Aeropuerto de origen")]
        [Required(ErrorMessage = "Seleccione el aeropuerto de origen.")]
        public string OrigenIdSeleccionado { get; set; } = string.Empty;

        [BsonIgnore]
        [Display(Name = "Aeropuerto de destino")]
        [Required(ErrorMessage = "Seleccione el aeropuerto de destino.")]
        public string DestinoIdSeleccionado { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public int VuelosAsociadosCount { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeExito { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeError { get; set; }

        [BsonIgnore, ValidateNever]
        public string RutaTexto => origen != null && destino != null
            ? origen.codigoIATA + " → " + destino.codigoIATA
            : string.Empty;

        [BsonIgnore, ValidateNever]
        public string RutaCompletaTexto => origen != null && destino != null
            ? $"{origen.localidad} ({origen.codigoIATA}) → {destino.localidad} ({destino.codigoIATA})"
            : string.Empty;

        [BsonIgnore, ValidateNever]
        public string PrecioTexto => "$ " + tarifaReferencial.ToString("N2", CultureInfo.InvariantCulture);

        [BsonIgnore, ValidateNever]
        public int FrecuenciasActivas => frecuencias.Count(f => f.activa);

        [BsonIgnore, ValidateNever]
        public string EstadoTexto => activa ? "Activa" : "Inactiva";

        [BsonIgnore, ValidateNever]
        public string DiasOperacionTexto => string.Join(" · ",
            frecuencias.Where(f => f.activa)
                .Select(f => f.diaSemana)
                .Distinct()
                .OrderBy(d => d)
                .Select(d => d >= 1 && d <= 7 ? DiasCortos[d] : ""));
    }

    public class RutaMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [Display(Name = "Tarifa referencial (USD)")]
        [Required(ErrorMessage = "La tarifa referencial es obligatoria.")]
        [Range(1, 50000, ErrorMessage = "La tarifa debe ser mayor a $0 y menor o igual a $50,000 USD.")]
        public decimal tarifaReferencial { get; set; }

        [Display(Name = "Ruta habilitada comercialmente")]
        public bool activa { get; set; }

        [ValidateNever]
        public AeropuertoResumen origen { get; set; } = default!;

        [ValidateNever]
        public AeropuertoResumen destino { get; set; } = default!;
    }
}
