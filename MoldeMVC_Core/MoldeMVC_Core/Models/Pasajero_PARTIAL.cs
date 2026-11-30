using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using MongoDB.Bson.Serialization.Attributes;

namespace MoldeMVC_Core.Models
{
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
    public sealed class CedulaEcuatorianaAttribute : ValidationAttribute
    {
        public override bool IsValid(object? value)
        {
            if (value == null) return true;
            var str = value.ToString()?.Trim();
            if (string.IsNullOrEmpty(str)) return true;
            return Pasajero.ValidarCedulaEcuatoriana(str);
        }
    }

    [ModelMetadataType(typeof(PasajeroMetadata))]
    public partial class Pasajero
    {
        [BsonIgnore]
        [Display(Name = "Tipo de documento")]
        [Required(ErrorMessage = "Seleccione el tipo de documento.")]
        public string tipoDocumentoCodigo { get; set; } = "CEDULA";

        [BsonIgnore, ValidateNever]
        public List<SelectListItem> ListaTiposDocumento { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<ViajePasajero> Viajes { get; set; } = new();

        // Campos auxiliares para el flujo de reserva y pantalla 20 (Gestión)
        [BsonIgnore, ValidateNever]
        public int IndiceFormulario { get; set; }

        [BsonIgnore, ValidateNever]
        public string AsientosResumen { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public List<string> AsientosPorTramo { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public string ImporteEstimadoTexto { get; set; } = string.Empty;

        [BsonIgnore, ValidateNever]
        public string TabActivo { get; set; } = "pasajeros";

        [BsonIgnore, ValidateNever]
        public string? FiltroBuscar { get; set; }

        [BsonIgnore, ValidateNever]
        public string FiltroEstado { get; set; } = "Todos";

        [BsonIgnore, ValidateNever]
        public List<Pasajero> ListadoPasajeros { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<Reserva> ListadoReservas { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public List<UsuarioSistema> ListadoUsuarios { get; set; } = new();

        [BsonIgnore, ValidateNever]
        public bool EsSuperUsuario { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeExito { get; set; }

        [BsonIgnore, ValidateNever]
        public string? MensajeError { get; set; }

        [BsonIgnore, ValidateNever]
        public string NombreCompleto => $"{nombres} {apellidos}".Trim();

        [BsonIgnore, ValidateNever]
        public string DocumentoTexto => tipoDocumento != null ? $"{tipoDocumento.descripcion}: {numeroDocumento}" : numeroDocumento;

        [BsonIgnore, ValidateNever]
        public string FechaNacimientoTexto => fechaNacimiento == null ? "No registrada" : fechaNacimiento.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        [BsonIgnore, ValidateNever]
        public string EdadTexto => CalcularEdad() == null ? "—" : CalcularEdad() + " años";

        [BsonIgnore, ValidateNever]
        public string CorreoTexto => string.IsNullOrWhiteSpace(correo) ? "—" : correo;

        [BsonIgnore, ValidateNever]
        public string TelefonoTexto => string.IsNullOrWhiteSpace(telefono) ? "—" : telefono;

        [BsonIgnore, ValidateNever]
        public string RegistroTexto => fechaRegistro.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        private int? CalcularEdad()
        {
            if (fechaNacimiento == null) return null;
            var hoy = DateTime.Today;
            var edad = hoy.Year - fechaNacimiento.Value.Year;
            if (fechaNacimiento.Value.Date > hoy.AddYears(-edad)) edad--;
            return edad;
        }

        public static bool ValidarCedulaEcuatoriana(string? cedula)
        {
            if (string.IsNullOrWhiteSpace(cedula)) return false;
            cedula = cedula.Trim();
            if (cedula.Length != 10 || !cedula.All(char.IsDigit)) return false;

            int provincia = int.Parse(cedula.Substring(0, 2));
            if (provincia < 1 || provincia > 24) return false;

            int tercerDigito = cedula[2] - '0';
            if (tercerDigito >= 6) return false;

            int[] coef = { 2, 1, 2, 1, 2, 1, 2, 1, 2 };
            int suma = 0;
            for (int i = 0; i < 9; i++)
            {
                int val = (cedula[i] - '0') * coef[i];
                if (val >= 10) val -= 9;
                suma += val;
            }

            int decenaSuperior = ((suma + 9) / 10) * 10;
            int digitoVerificador = (decenaSuperior - suma) % 10;
            return digitoVerificador == (cedula[9] - '0');
        }

        public static (bool EsValido, string? Error) ValidarDocumentoPorTipo(string tipoCodigo, string? numero)
        {
            if (string.IsNullOrWhiteSpace(numero))
                return (false, "El número de documento es obligatorio.");

            var doc = numero.Trim().ToUpperInvariant();
            if (tipoCodigo == "CEDULA")
            {
                if (!Regex.IsMatch(doc, @"^\d{10}$"))
                    return (false, "La cédula debe tener exactamente 10 dígitos numéricos.");
                if (!ValidarCedulaEcuatoriana(doc))
                    return (false, "La cédula ingresada no es válida según el dígito verificador ecuatoriano.");
                return (true, null);
            }

            if (tipoCodigo == "PASAPORTE")
            {
                if (!Regex.IsMatch(doc, @"^[A-Z0-9]{5,20}$"))
                    return (false, "El pasaporte debe contener entre 5 y 20 caracteres alfanuméricos.");
                return (true, null);
            }

            return (false, "Tipo de documento no reconocido.");
        }

        public static (bool EsValido, string? Error) ValidarDatosBasicos(
            string tipoCodigo, string? numeroDocumento, string? nombres, string? apellidos,
            DateTime? fechaNacimiento, string? correo, string? telefono)
        {
            var docRes = ValidarDocumentoPorTipo(tipoCodigo, numeroDocumento);
            if (!docRes.EsValido) return docRes;

            if (string.IsNullOrWhiteSpace(nombres) || !Regex.IsMatch(nombres.Trim(), @"^[a-zA-ZÁÉÍÓÚáéíóúÑñÜü\s]{2,100}$"))
                return (false, "Los nombres deben tener entre 2 y 100 letras y espacios.");

            if (string.IsNullOrWhiteSpace(apellidos) || !Regex.IsMatch(apellidos.Trim(), @"^[a-zA-ZÁÉÍÓÚáéíóúÑñÜü\s]{2,100}$"))
                return (false, "Los apellidos deben tener entre 2 y 100 letras y espacios.");

            if (fechaNacimiento.HasValue && (fechaNacimiento.Value.Date <= new DateTime(1900, 1, 1) || fechaNacimiento.Value.Date > DateTime.Today))
                return (false, "La fecha de nacimiento debe ser posterior a 01/01/1900 y no futura.");

            if (!string.IsNullOrWhiteSpace(correo) && (correo.Trim().Length > 256 || !new EmailAddressAttribute().IsValid(correo.Trim())))
                return (false, "El correo electrónico del pasajero no tiene un formato válido.");

            if (!string.IsNullOrWhiteSpace(telefono) && (telefono.Trim().Length > 20 || !Regex.IsMatch(telefono.Trim(), @"^[0-9+\s]{6,20}$")))
                return (false, "El teléfono solo puede contener dígitos, espacios y '+' (6 a 20 caracteres).");

            return (true, null);
        }

        public void CalcularViajes(IEnumerable<Asignacion> asignaciones, IEnumerable<Vuelo> vuelos)
        {
            var vuelosPorId = vuelos.ToDictionary(v => v._id);
            Viajes = asignaciones
                .Where(a => vuelosPorId.ContainsKey(a.vueloId))
                .Select(a => new ViajePasajero
                {
                    VueloId = a.vueloId,
                    CodigoVuelo = vuelosPorId[a.vueloId].CodigoVuelo,
                    Fecha = vuelosPorId[a.vueloId].fechaOperacion,
                    FechaTexto = vuelosPorId[a.vueloId].FechaTexto,
                    Ruta = vuelosPorId[a.vueloId].RutaTexto,
                    Asiento = a.numeroAsiento,
                    ImporteTexto = "$ " + a.importeTramo.ToString("N2", CultureInfo.InvariantCulture),
                    Estado = a.estado
                })
                .OrderBy(v => v.Fecha)
                .ToList();
        }
    }

    public class PasajeroMetadata
    {
        [Key]
        [ValidateNever]
        public string _id { get; set; } = default!;

        [ValidateNever]
        public TipoDocumento tipoDocumento { get; set; } = default!;

        [ValidateNever]
        public DateTime fechaRegistro { get; set; }

        [Display(Name = "Número de documento")]
        [Required(ErrorMessage = "El número de documento es obligatorio.")]
        [StringLength(20, MinimumLength = 5, ErrorMessage = "El documento debe tener entre 5 y 20 caracteres.")]
        public string numeroDocumento { get; set; } = default!;

        [Display(Name = "Nombres")]
        [Required(ErrorMessage = "Los nombres son obligatorios.")]
        [RegularExpression(@"^[a-zA-ZÁÉÍÓÚáéíóúÑñÜü\s]{2,100}$", ErrorMessage = "Los nombres solo pueden contener letras y espacios (2 a 100 caracteres).")]
        public string nombres { get; set; } = default!;

        [Display(Name = "Apellidos")]
        [Required(ErrorMessage = "Los apellidos son obligatorios.")]
        [RegularExpression(@"^[a-zA-ZÁÉÍÓÚáéíóúÑñÜü\s]{2,100}$", ErrorMessage = "Los apellidos solo pueden contener letras y espacios (2 a 100 caracteres).")]
        public string apellidos { get; set; } = default!;

        [Display(Name = "Fecha de nacimiento")]
        [DataType(DataType.Date)]
        public DateTime? fechaNacimiento { get; set; }

        [Display(Name = "Correo electrónico")]
        [EmailAddress(ErrorMessage = "El formato del correo electrónico no es válido.")]
        [StringLength(256)]
        public string? correo { get; set; }

        [Display(Name = "Teléfono")]
        [RegularExpression(@"^[0-9+\s]{6,20}$", ErrorMessage = "El teléfono solo debe contener dígitos, espacios y '+'.")]
        [StringLength(20)]
        public string? telefono { get; set; }
    }

    public class ViajePasajero
    {
        public string VueloId { get; set; } = string.Empty;
        public string CodigoVuelo { get; set; } = string.Empty;
        public DateTime Fecha { get; set; }
        public string FechaTexto { get; set; } = string.Empty;
        public string Ruta { get; set; } = string.Empty;
        public int Asiento { get; set; }
        public string ImporteTexto { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
    }
}
