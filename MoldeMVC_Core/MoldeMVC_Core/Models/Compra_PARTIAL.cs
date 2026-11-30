using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    [ModelMetadataType(typeof(CompraMetadata))]
    public partial class Compra
    {
        [BsonIgnore, ValidateNever]
        public string FechaTexto => fechaCompra.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        [BsonIgnore, ValidateNever]
        public string ImporteTexto => "$ " + importe.ToString("N2", CultureInfo.InvariantCulture) + " " + moneda;

        [BsonIgnore, ValidateNever]
        public PagoCompra? UltimoPago => pagos.OrderByDescending(p => p.fechaPago).ThenByDescending(p => p.idSql).FirstOrDefault();

        [BsonIgnore, ValidateNever]
        public string EstadoBadge => estado switch
        {
            "PAGADA" => "bg-success",
            "PENDIENTE" => "bg-warning text-dark",
            "ANULADA" => "bg-danger",
            _ => "bg-secondary"
        };

        // Composición con Reserva y Asignaciones
        [BsonIgnore, ValidateNever]
        public Reserva? ReservaAsociada { get; set; }

        [BsonIgnore, ValidateNever]
        public string CodigoReservaTexto => ReservaAsociada?.CodigoTexto ?? reservaId;

        [BsonIgnore, ValidateNever]
        public string RutaResumen { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public string FechaViajeTexto { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public string HorarioTexto { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public int CantidadPasajeros { get; set; }

        [BsonIgnore, ValidateNever]
        public string NombresPasajeros { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public string AsientosTexto { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public List<Asignacion> AsignacionesDetalle { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public bool YaPagadaOCancelada { get; set; }

        [BsonIgnore, ValidateNever]
        public bool EsCompraPagada { get; set; }

        [BsonIgnore, ValidateNever]
        public bool EsPagoRechazado { get; set; }

        [BsonIgnore, ValidateNever]
        public string MensajePrincipal { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public string TipoAlerta { get; set; } = "info";

        [BsonIgnore, ValidateNever]
        public string? MensajeError { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeInfo { get; set; }

        // Campos del formulario de pago simulado
        [BsonIgnore]
        [Display(Name = "Método de pago")]
        [Required(ErrorMessage = "Seleccione el método de pago.")]
        public string MetodoPagoCodigo { get; set; } = "TARJETA_CREDITO";

        [BsonIgnore]
        [Display(Name = "Marca de tarjeta")]
        [Required(ErrorMessage = "Seleccione la marca de tarjeta.")]
        public string MarcaTarjetaCodigo { get; set; } = "VISA";

        [BsonIgnore]
        [Display(Name = "Número de tarjeta")]
        [Required(ErrorMessage = "Ingrese el número de tarjeta.")]
        public string NumeroTarjeta { get; set; } = string.Empty;

        [BsonIgnore]
        [Display(Name = "Nombre del titular")]
        [Required(ErrorMessage = "Ingrese el nombre del titular.")]
        [RegularExpression(@"^[a-zA-ZÁÉÍÓÚáéíóúÑñÜü\s]{2,100}$", ErrorMessage = "Solo letras y espacios (2 a 100 caracteres).")]
        public string NombreTitular { get; set; } = string.Empty;

        [BsonIgnore]
        [Display(Name = "Vencimiento (MM/AA)")]
        [Required(ErrorMessage = "Ingrese la fecha de vencimiento.")]
        [RegularExpression(@"^(0[1-9]|1[0-2])\/\d{2}$", ErrorMessage = "Formato inválido. Use MM/AA.")]
        public string Vencimiento { get; set; } = string.Empty;

        [BsonIgnore]
        [Display(Name = "Código de seguridad")]
        [Required(ErrorMessage = "Ingrese el código de seguridad.")]
        [RegularExpression(@"^\d{3,4}$", ErrorMessage = "Ingrese 3 o 4 dígitos.")]
        public string CodigoSeguridad { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public List<Catalogo> MetodosPago { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Catalogo> MarcasTarjeta { get; set; } = new();

        // Propiedades auxiliares para Comprobantes
        [BsonIgnore, ValidateNever]
        [DataType(DataType.Date)]
        public DateTime? FiltroDesde { get; set; }

        [BsonIgnore, ValidateNever]
        [DataType(DataType.Date)]
        public DateTime? FiltroHasta { get; set; }

        [BsonIgnore, ValidateNever]
        public string FiltroTipo { get; set; } = "Todos";

        [BsonIgnore, ValidateNever]
        public string? SeleccionadoNumero { get; set; }

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> TiposComprobanteLista { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<ComprobanteResumen> ComprobantesListado { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public ComprobanteResumen? VistaPreviaComprobante { get; set; }
    }

    public class CompraMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [ValidateNever]
        public string reservaId { get; set; } = default!;

        [ValidateNever]
        public string moneda { get; set; } = default!;

        [ValidateNever]
        public string estado { get; set; } = default!;

        [ValidateNever]
        public string claveIdempotencia { get; set; } = default!;

        [ValidateNever]
        public List<PagoCompra> pagos { get; set; } = new();

        [ValidateNever]
        public List<ComprobanteCompra> comprobantes { get; set; } = new();

        [ValidateNever]
        public decimal importe { get; set; }
    }

    public class ComprobanteResumen
    {
        public string CompraId { get; set; } = string.Empty;
        public string ReservaId { get; set; } = string.Empty;
        public string CodigoReserva { get; set; } = string.Empty;
        public string Numero { get; set; } = string.Empty;
        public string Tipo { get; set; } = string.Empty;
        public string TipoDescripcion { get; set; } = string.Empty;
        public DateTime FechaEmision { get; set; }
        public string FechaTexto { get; set; } = string.Empty;
        public string FechaEmisionHoraTexto { get; set; } = string.Empty;
        public decimal ImporteBase { get; set; }
        public string ImporteTexto { get; set; } = string.Empty;
        public bool EsNotaCredito => Tipo == "NOTA_CREDITO";
        public decimal PenalidadPorcentaje => 20m;
        public decimal MontoPenalidad => EsNotaCredito ? Math.Round(ImporteBase * 0.20m, 2) : 0m;
        public decimal MontoNetoCredito => EsNotaCredito ? Math.Round(ImporteBase - MontoPenalidad, 2) : ImporteBase;
        public string PenalidadTexto => "$ " + MontoPenalidad.ToString("N2", CultureInfo.InvariantCulture) + " USD";
        public string NetoCreditoTexto => "$ " + MontoNetoCredito.ToString("N2", CultureInfo.InvariantCulture) + " USD";
        public string Estado { get; set; } = string.Empty;
        public string EstadoBadge => Estado == "EMITIDO" ? "bg-success" : "bg-danger";
        public DatosEmisor Emisor { get; set; } = new();
        public string ClienteNombre { get; set; } = string.Empty;
        public string PagoResumen { get; set; } = string.Empty;
        public List<Asignacion> Lineas { get; set; } = new();
    }
}
