using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    // DatosEmisor representa la aerolínea/organización; su clase parcial consolida los indicadores de Dashboard y Reportes
    [ModelMetadataType(typeof(DatosEmisorMetadata))]
    public partial class DatosEmisor
    {
        // Dashboard
        [BsonIgnore, ValidateNever]
        public bool EsSuperUsuario { get; set; }

        [BsonIgnore, ValidateNever]
        public int TotalVuelos { get; set; }

        [BsonIgnore, ValidateNever]
        public int VuelosProgramadosConfirmados { get; set; }

        [BsonIgnore, ValidateNever]
        public int VuelosSinAeronave { get; set; }

        [BsonIgnore, ValidateNever]
        public int TotalAeronaves { get; set; }

        [BsonIgnore, ValidateNever]
        public int AeronavesDisponibles { get; set; }

        [BsonIgnore, ValidateNever]
        public int ReservasActivas { get; set; }

        [BsonIgnore, ValidateNever]
        public int ReservasPendientes { get; set; }

        [BsonIgnore, ValidateNever]
        public int ReservasConfirmadas { get; set; }

        [BsonIgnore, ValidateNever]
        public int ReservasCanceladasExpiradas { get; set; }

        [BsonIgnore, ValidateNever]
        public int ComprasPagadas { get; set; }

        [BsonIgnore, ValidateNever]
        public decimal IngresosSimuladosUsd { get; set; }

        [BsonIgnore, ValidateNever]
        public string IngresosSimuladosTexto { get; set; } = "$ 0.00 USD";

        [BsonIgnore, ValidateNever]
        public double TasaOcupacionPorcentaje { get; set; }

        [BsonIgnore, ValidateNever]
        public int TotalPasajeros { get; set; }

        [BsonIgnore, ValidateNever]
        public int TotalUsuariosIdentity { get; set; }

        [BsonIgnore, ValidateNever]
        public int TotalRolesIdentity { get; set; }

        [BsonIgnore, ValidateNever]
        public List<Aeronave> Aeronaves { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Vuelo> ProximosVuelos { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Reserva> UltimasReservas { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Compra> UltimasCompras { get; set; } = new();

        // Reportes administrativos
        [BsonIgnore, ValidateNever]
        public string TipoConsulta { get; set; } = "ocupacion";

        [BsonIgnore, ValidateNever]
        [DataType(DataType.Date)]
        public DateTime FiltroFechaDesde { get; set; } = DateTime.Today.AddDays(-60);

        [BsonIgnore, ValidateNever]
        [DataType(DataType.Date)]
        public DateTime FiltroFechaHasta { get; set; } = DateTime.Today.AddDays(30);

        [BsonIgnore, ValidateNever]
        public string FiltroRutaId { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public string FiltroAeronaveId { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public string FiltroEstado { get; set; } = "Todos";

        [BsonIgnore, ValidateNever]
        public string FechaCorteTexto { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> TiposConsultaLista { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> RutasLista { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> AeronavesLista { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> EstadosLista { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Vuelo> VuelosReporte { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Reserva> ReservasReporte { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Compra> ComprasReporte { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public string TotalGeneralTexto { get; set; } = "$ 0.00 USD";

        [BsonIgnore, ValidateNever]
        public string? MensajeError { get; set; }
    }

    public class DatosEmisorMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;
    }
}
