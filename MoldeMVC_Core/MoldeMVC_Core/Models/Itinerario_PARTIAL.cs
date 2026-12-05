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

        /// <summary>
        /// Política DP-09: no se comercializan tramos individuales entre Guayaquil (GYE) y Galápagos (GPS).
        /// </summary>
        public static bool EsTramoIndividualProhibidoGyeGps(Vuelo vuelo)
        {
            var origen = vuelo?.ruta?.origen?.codigoIATA;
            var destino = vuelo?.ruta?.destino?.codigoIATA;
            return (string.Equals(origen, "GYE", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(destino, "GPS", StringComparison.OrdinalIgnoreCase)) ||
                   (string.Equals(origen, "GPS", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(destino, "GYE", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Valida la continuidad geográfica y cronológica entre tramos consecutivos de un itinerario (PU-03).
        /// </summary>
        public static (bool Valido, string? Error) ValidarContinuidadTramos(IReadOnlyList<Vuelo> tramos)
        {
            if (tramos == null || tramos.Count < 2)
            {
                return (false, "Un itinerario con conexión debe contener al menos dos tramos válidos.");
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in tramos)
            {
                if (t == null || string.IsNullOrWhiteSpace(t._id) || !ids.Add(t._id))
                {
                    return (false, "Los tramos seleccionados contienen vuelos duplicados o inválidos.");
                }
            }

            for (int i = 0; i < tramos.Count - 1; i++)
            {
                var actual = tramos[i];
                var siguiente = tramos[i + 1];

                var destinoActual = actual.ruta?.destino?.codigoIATA;
                var origenSiguiente = siguiente.ruta?.origen?.codigoIATA;

                if (string.IsNullOrWhiteSpace(destinoActual) || string.IsNullOrWhiteSpace(origenSiguiente))
                {
                    return (false, "No se pudo verificar la ruta de alguno de los tramos seleccionados.");
                }

                if (!string.Equals(destinoActual, origenSiguiente, StringComparison.OrdinalIgnoreCase))
                {
                    return (false,
                        $"Los tramos seleccionados no tienen continuidad geográfica: el tramo {i + 1} llega a {destinoActual}, pero el tramo {i + 2} sale desde {origenSiguiente}.");
                }

                if (!TimeSpan.TryParse(actual.frecuencia?.horaLlegada, out var llegadaActual) ||
                    !TimeSpan.TryParse(siguiente.frecuencia?.horaSalida, out var salidaSiguiente))
                {
                    return (false, "No se pudo verificar el horario de conexión entre los tramos seleccionados.");
                }

                var fechaLlegadaActual = actual.fechaOperacion.Date.Add(llegadaActual);
                var fechaSalidaSiguiente = siguiente.fechaOperacion.Date.Add(salidaSiguiente);

                if (fechaSalidaSiguiente < fechaLlegadaActual)
                {
                    return (false,
                        $"Los tramos seleccionados no tienen continuidad horaria: el tramo {i + 2} sale antes de la llegada del tramo {i + 1}.");
                }
            }

            return (true, null);
        }

        /// <summary>
        /// Valida que dos vuelos formen una conexión comercial autorizada (PU-03, DP-09 y DP-10):
        /// continuidad geográfica/horaria, misma fecha, escala fija de 1h en GYE (UIO→GYE→GPS o GPS→GYE→UIO)
        /// y misma aeronave asignada. Impide combinar vuelos desconectados o evadir el bloqueo GYE↔GPS.
        /// </summary>
        public static (bool Valido, string? Error) ValidarConexionComercial(Vuelo tramo1, Vuelo tramo2)
        {
            if (tramo1 == null || tramo2 == null)
            {
                return (false, "Los vuelos de la conexión seleccionada no son válidos.");
            }

            var (continuo, errorContinuidad) = ValidarContinuidadTramos(new[] { tramo1, tramo2 });
            if (!continuo)
            {
                return (false, errorContinuidad);
            }

            if (tramo1.fechaOperacion.Date != tramo2.fechaOperacion.Date)
            {
                return (false, "Los tramos de una conexión con escala deben operar en la misma fecha.");
            }

            var orig1 = tramo1.ruta.origen.codigoIATA.ToUpperInvariant();
            var dest1 = tramo1.ruta.destino.codigoIATA.ToUpperInvariant();
            var orig2 = tramo2.ruta.origen.codigoIATA.ToUpperInvariant();
            var dest2 = tramo2.ruta.destino.codigoIATA.ToUpperInvariant();

            bool esIdaGalapagos = orig1 == "UIO" && dest1 == "GYE" && orig2 == "GYE" && dest2 == "GPS";
            bool esRegresoGalapagos = orig1 == "GPS" && dest1 == "GYE" && orig2 == "GYE" && dest2 == "UIO";

            if (!esIdaGalapagos && !esRegresoGalapagos)
            {
                return (false,
                    "La combinación de vuelos indicada no corresponde a una conexión comercial autorizada (solo se permite UIO ↔ GPS con escala en Guayaquil).");
            }

            var llegada1 = TimeSpan.Parse(tramo1.frecuencia.horaLlegada);
            var salida2 = TimeSpan.Parse(tramo2.frecuencia.horaSalida);
            if (salida2 - llegada1 != TimeSpan.FromHours(1))
            {
                return (false,
                    "Por política operativa, la conexión Quito ↔ Galápagos requiere una escala exacta de 1 hora en Guayaquil.");
            }

            if (tramo1.aeronave == null || tramo2.aeronave == null ||
                tramo1.aeronave.aeronaveId != tramo2.aeronave.aeronaveId)
            {
                return (false,
                    "Por política operativa, ambos tramos de la conexión con escala deben operar con la misma aeronave.");
            }

            return (true, null);
        }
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
