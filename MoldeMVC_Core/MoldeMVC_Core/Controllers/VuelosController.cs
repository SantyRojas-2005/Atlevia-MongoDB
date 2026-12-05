using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    public partial class VuelosController : Controller
    {
        private readonly AerolineaMongoContext _mongo;
        private static readonly string[] DiasNombres = { "", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo" };

        public VuelosController(AerolineaMongoContext mongo)
        {
            _mongo = mongo;
        }

        // Búsqueda de vuelos
        [HttpGet]
        public async Task<IActionResult> Buscar(string? origen, string? destino, DateTime? fecha, int? pasajeros, string? mensaje)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            var aeropuertos = await _mongo.Aeropuertos.Find(a => a.activo).SortBy(a => a.idSql).ToListAsync();
            var rutas = await _mongo.Rutas.Find(r => r.activa).SortBy(r => r.idSql).ToListAsync();

            var origenSel = string.IsNullOrWhiteSpace(origen) ? "UIO" : origen.Trim().ToUpperInvariant();
            var destinos = ObtenerDestinosSelect(origenSel, aeropuertos, rutas);
            var destinoSel = !string.IsNullOrWhiteSpace(destino)
                ? destino.Trim().ToUpperInvariant()
                : (destinos.FirstOrDefault()?.Value ?? "GYE");

            var fechaBusq = fecha.HasValue && fecha.Value.Date >= DateTime.Today
                ? fecha.Value.Date
                : DateTime.Today;

            var modelo = new Vuelo
            {
                OrigenBusqueda = origenSel,
                DestinoBusqueda = destinoSel,
                FechaBusqueda = fechaBusq,
                CantidadPasajeros = Math.Clamp(pasajeros ?? 1, 1, 7),
                AeropuertosOrigen = aeropuertos
                    .Select(a => new SelectListItem { Value = a.codigoIATA, Text = $"{a.localidad} ({a.codigoIATA})" })
                    .ToList(),
                AeropuertosDestino = destinos,
                HorariosOperacion = ConstruirHorariosOperacion(rutas),
                MensajeInformativo = mensaje
            };

            return View(modelo);
        }

        // Resultados de búsqueda y horarios
        [HttpGet]
        public async Task<IActionResult> Resultados(
            string? origen, string? origenBusqueda,
            string? destino, string? destinoBusqueda,
            DateTime? fecha, DateTime? fechaBusqueda,
            int? pasajeros, int? cantidadPasajeros,
            string? filtroHorario = "Todos")
        {
            await _mongo.ExpirarReservasVencidasAsync();

            var origenCod = (origen ?? origenBusqueda ?? string.Empty).Trim().ToUpperInvariant();
            var destinoCod = (destino ?? destinoBusqueda ?? string.Empty).Trim().ToUpperInvariant();
            var fechaConsulta = (fecha ?? fechaBusqueda ?? DateTime.Today).Date;
            var numPasajeros = pasajeros ?? cantidadPasajeros ?? 1;
            var filtro = string.IsNullOrWhiteSpace(filtroHorario) ? "Todos" : filtroHorario.Trim();

            var (valido, errorMsg) = await ValidarCriteriosBusquedaAsync(origenCod, destinoCod, fechaConsulta, numPasajeros);
            if (!valido)
            {
                return RedirectToAction(nameof(Buscar), new
                {
                    origen = origenCod,
                    destino = destinoCod,
                    fecha = fechaConsulta.ToString("yyyy-MM-dd"),
                    pasajeros = Math.Clamp(numPasajeros, 1, 7),
                    mensaje = errorMsg
                });
            }

            var aeropuertos = await _mongo.Aeropuertos.Find(a => a.activo).ToListAsync();
            var aeroOrigen = aeropuertos.FirstOrDefault(a => a.codigoIATA == origenCod);
            var aeroDestino = aeropuertos.FirstOrDefault(a => a.codigoIATA == destinoCod);

            var fechaUtcInicio = DateTime.SpecifyKind(fechaConsulta, DateTimeKind.Utc);
            var fechaUtcFin = fechaUtcInicio.AddDays(1);

            var opciones = new List<OpcionItinerario>();
            string? avisoDia = null;

            var vuelosDirectos = await _mongo.Vuelos
                .Find(v => v.ruta.origen.codigoIATA == origenCod
                        && v.ruta.destino.codigoIATA == destinoCod
                        && v.fechaOperacion >= fechaUtcInicio
                        && v.fechaOperacion < fechaUtcFin)
                .SortBy(v => v.frecuencia.horaSalida)
                .ToListAsync();

            if (vuelosDirectos.Count > 0)
            {
                var asigDirectas = await _mongo.ObtenerAsignacionesQueOcupanAsync(
                    Builders<Asignacion>.Filter.In(a => a.vueloId, vuelosDirectos.Select(v => v._id)));
                Vuelo.CalcularOcupacion(vuelosDirectos, asigDirectas);

                foreach (var v in vuelosDirectos)
                {
                    var disponibles = v.AsientosDisponibles ?? 0;
                    var pasado = v.EsPasado;
                    var cancelado = v.estado == "CANCELADO" || v.estado == "COMPLETADO";
                    var comercializable = !pasado && !cancelado && v.TieneAeronave && disponibles >= numPasajeros;

                    var msgEstado = pasado
                        ? "Vuelo ya realizado (fecha pasada)"
                        : cancelado
                            ? $"Vuelo {v.estado.ToLowerInvariant()}"
                            : !v.TieneAeronave
                                ? "Sin aeronave asignada"
                                : disponibles == 0
                                    ? "Sin asientos disponibles"
                                    : disponibles < numPasajeros
                                        ? $"Solo quedan {disponibles} asientos (solicitados: {numPasajeros})"
                                        : null;

                    opciones.Add(new OpcionItinerario
                    {
                        EsEscala = false,
                        VueloPrincipalId = v._id,
                        Titulo = $"{v.HorarioTexto} · Vuelo de {v.FranjaHoraria.ToLowerInvariant()} · Directo",
                        Subtitulo = $"{v.CodigoVuelo} · {v.AeronaveTexto}",
                        CodigoResumen = v.CodigoVuelo,
                        FechaTexto = v.FechaTexto,
                        HorarioTotal = v.HorarioTexto,
                        FranjaHoraria = v.FranjaHoraria,
                        TotalDisponibles = disponibles,
                        TarifaPorPasajero = v.Precio,
                        TarifaTexto = v.PrecioTexto,
                        Comercializable = comercializable,
                        Cancelado = cancelado || pasado,
                        MensajeEstado = msgEstado,
                        Tramos = new List<Vuelo> { v }
                    });
                }
            }

            if ((origenCod == "UIO" && destinoCod == "GPS") || (origenCod == "GPS" && destinoCod == "UIO"))
            {
                var opcionesEscala = await ConstruirOpcionesEscalaGalapagosAsync(origenCod, destinoCod, fechaUtcInicio, fechaUtcFin, numPasajeros);
                opciones.AddRange(opcionesEscala);
            }

            if (opciones.Count == 0)
            {
                avisoDia = await ObtenerAvisoDiaOperacionAsync(origenCod, destinoCod, fechaConsulta);
            }

            if (filtro != "Todos")
            {
                opciones = opciones
                    .Where(o => string.Equals(o.FranjaHoraria, filtro, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            var modelo = new Vuelo
            {
                OrigenBusqueda = origenCod,
                OrigenNombre = aeroOrigen != null ? $"{aeroOrigen.localidad} ({aeroOrigen.codigoIATA})" : origenCod,
                DestinoBusqueda = destinoCod,
                DestinoNombre = aeroDestino != null ? $"{aeroDestino.localidad} ({aeroDestino.codigoIATA})" : destinoCod,
                FechaBusqueda = fechaConsulta,
                CantidadPasajeros = numPasajeros,
                FiltroHorario = filtro,
                MensajeInformativo = avisoDia,
                OpcionesHorario = new List<SelectListItem>
                {
                    new("Todos", "Todos"),
                    new("Mañana", "Mañana"),
                    new("Tarde", "Tarde"),
                    new("Noche", "Noche")
                },
                OpcionesItinerario = opciones
            };

            return View(modelo);
        }

        // Consulta de disponibilidad de asientos (solo lectura)
        [HttpGet]
        public async Task<IActionResult> Disponibilidad(string id, string? itinerarioId, string? tramo2Id, int pasajeros = 1)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _))
            {
                return RedirectToAction(nameof(Buscar), new { mensaje = "El vuelo seleccionado no es válido." });
            }

            var vuelo = await _mongo.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null)
            {
                return RedirectToAction(nameof(Buscar), new { mensaje = "El vuelo seleccionado no está disponible." });
            }

            var tramos = new List<Vuelo> { vuelo };
            bool esEscala = false;

            if (!string.IsNullOrWhiteSpace(tramo2Id))
            {
                if (!ObjectId.TryParse(tramo2Id, out _) || tramo2Id == id)
                {
                    return RedirectToAction(nameof(Buscar), new { mensaje = "El segundo tramo indicado no es válido." });
                }

                var v2 = await _mongo.Vuelos.Find(v => v._id == tramo2Id).FirstOrDefaultAsync();
                if (v2 == null)
                {
                    return RedirectToAction(nameof(Buscar), new { mensaje = "No se encontró el segundo tramo seleccionado." });
                }

                var (conexionValida, errorConexion) = Itinerario.ValidarConexionComercial(vuelo, v2);
                if (!conexionValida)
                {
                    return RedirectToAction(nameof(Buscar), new { mensaje = errorConexion });
                }

                tramos = new List<Vuelo> { vuelo, v2 };
                esEscala = true;
            }
            else if (!string.IsNullOrWhiteSpace(itinerarioId))
            {
                if (!ObjectId.TryParse(itinerarioId, out _))
                {
                    return RedirectToAction(nameof(Buscar), new { mensaje = "El itinerario indicado no es válido." });
                }

                var itin = await _mongo.Itinerarios.Find(i => i._id == itinerarioId).FirstOrDefaultAsync();
                if (itin != null && itin.tramos.Count > 1)
                {
                    var ids = itin.tramos.OrderBy(t => t.orden).Select(t => t.vueloId).ToList();
                    var idx = ids.IndexOf(id);
                    if (idx >= 0 && idx + 1 < ids.Count)
                    {
                        var v2 = await _mongo.Vuelos.Find(v => v._id == ids[idx + 1]).FirstOrDefaultAsync();
                        if (v2 == null)
                        {
                            return RedirectToAction(nameof(Buscar), new { mensaje = "El segundo tramo del itinerario no existe." });
                        }

                        var (conexionValida, errorConexion) = Itinerario.ValidarConexionComercial(vuelo, v2);
                        if (!conexionValida)
                        {
                            return RedirectToAction(nameof(Buscar), new { mensaje = errorConexion });
                        }

                        tramos = new List<Vuelo> { vuelo, v2 };
                        esEscala = true;
                    }
                }
            }

            if (tramos.Count == 1 && Itinerario.EsTramoIndividualProhibidoGyeGps(tramos[0]))
            {
                return RedirectToAction(nameof(Buscar), new
                {
                    mensaje = "Por política comercial, no se comercializan tramos individuales entre Guayaquil y Galápagos. Seleccione el itinerario integral Quito (UIO) ↔ Galápagos (GPS)."
                });
            }

            if (tramos.Any(t => t.EsPasado))
            {
                return RedirectToAction(nameof(Buscar), new
                {
                    mensaje = "No se puede ingresar a un vuelo cuya fecha y hora de salida ya pasaron."
                });
            }

            var aeronaveIds = tramos.Where(t => t.aeronave != null).Select(t => t.aeronave!.aeronaveId).Distinct().ToList();
            var aeronaves = aeronaveIds.Count > 0
                ? await _mongo.Aeronaves.Find(Builders<Aeronave>.Filter.In(a => a._id, aeronaveIds)).ToListAsync()
                : new List<Aeronave>();

            var asignaciones = await _mongo.ObtenerAsignacionesQueOcupanAsync(
                Builders<Asignacion>.Filter.In(a => a.vueloId, tramos.Select(t => t._id)));

            foreach (var t in tramos)
            {
                var aero = t.aeronave != null ? aeronaves.FirstOrDefault(a => a._id == t.aeronave.aeronaveId) : null;
                t.CalcularAsientos(aero, asignaciones);
            }

            var principal = tramos.First();
            string? advertencia = null;
            bool puedeContinuar = tramos.All(t =>
                t.TieneAeronave &&
                (t.estado == "PROGRAMADO" || t.estado == "CONFIRMADO") &&
                (t.AsientosDisponibles ?? 0) >= Math.Clamp(pasajeros, 1, 7));

            if (tramos.Any(t => !t.TieneAeronave))
            {
                advertencia = "Este vuelo aún no tiene aeronave asignada; sus asientos no pueden reservarse.";
            }
            else if (tramos.Any(t => t.estado == "CANCELADO" || t.estado == "COMPLETADO"))
            {
                advertencia = "El vuelo seleccionado no se encuentra habilitado para nuevas reservas.";
            }
            else if (tramos.Any(t => (t.AsientosDisponibles ?? 0) == 0))
            {
                advertencia = "No quedan asientos disponibles en este vuelo.";
            }
            else if (tramos.Any(t => (t.AsientosDisponibles ?? 0) < pasajeros))
            {
                advertencia = $"No hay suficientes asientos consecutivos para {pasajeros} pasajeros en todos los tramos.";
            }

            principal.EsEscala = esEscala;
            principal.ItinerarioId = itinerarioId;
            principal.Tramo2Id = tramos.Count > 1 ? tramos[1]._id : tramo2Id;
            principal.CantidadPasajeros = Math.Clamp(pasajeros, 1, 7);
            principal.TramosRelacionados = tramos;
            principal.FechaConsultaTexto = DateTime.Now.ToString("HH:mm");
            principal.MensajeAdvertencia = advertencia;
            principal.PuedeContinuar = puedeContinuar;

            return View(principal);
        }
    }
}
