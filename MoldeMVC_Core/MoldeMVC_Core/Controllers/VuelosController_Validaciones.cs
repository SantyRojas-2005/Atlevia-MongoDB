using Microsoft.AspNetCore.Mvc.Rendering;
using MoldeMVC_Core.Models;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    public partial class VuelosController
    {
        private async Task<(bool Valido, string? Error)> ValidarCriteriosBusquedaAsync(
            string origen, string destino, DateTime fecha, int pasajeros)
        {
            if (string.IsNullOrWhiteSpace(origen) || string.IsNullOrWhiteSpace(destino))
            {
                return (false, "Seleccione el aeropuerto de origen y el de destino.");
            }

            if (origen == destino)
            {
                return (false, "El aeropuerto de origen y destino deben ser distintos.");
            }

            if (pasajeros < 1 || pasajeros > 7)
            {
                return (false, "La cantidad de pasajeros debe estar entre 1 y 7.");
            }

            if (fecha.Date < DateTime.Today)
            {
                return (false, "No se pueden consultar ni reservar vuelos en fechas que ya pasaron.");
            }

            if ((origen == "GYE" && destino == "GPS") || (origen == "GPS" && destino == "GYE"))
            {
                return (false, "Por política comercial, no se comercializan tramos individuales entre Guayaquil y Galápagos. Seleccione el itinerario integral Quito (UIO) ↔ Galápagos (GPS).");
            }

            var esEscalaGalapagos = (origen == "UIO" && destino == "GPS") || (origen == "GPS" && destino == "UIO");
            if (!esEscalaGalapagos)
            {
                var existeRuta = await _mongo.Rutas
                    .Find(r => r.activa && r.origen.codigoIATA == origen && r.destino.codigoIATA == destino)
                    .AnyAsync();

                if (!existeRuta)
                {
                    return (false, "No existe una ruta activa entre el origen y el destino seleccionados.");
                }
            }

            return (true, null);
        }

        private async Task<List<OpcionItinerario>> ConstruirOpcionesEscalaGalapagosAsync(
            string origenCod, string destinoCod, DateTime fechaInicio, DateTime fechaFin, int pasajeros)
        {
            var resultado = new List<OpcionItinerario>();
            var tramoIntermedio = "GYE";

            var vuelosTramo1 = await _mongo.Vuelos
                .Find(v => v.ruta.origen.codigoIATA == origenCod
                        && v.ruta.destino.codigoIATA == tramoIntermedio
                        && v.fechaOperacion >= fechaInicio
                        && v.fechaOperacion < fechaFin)
                .SortBy(v => v.frecuencia.horaSalida)
                .ToListAsync();

            var vuelosTramo2 = await _mongo.Vuelos
                .Find(v => v.ruta.origen.codigoIATA == tramoIntermedio
                        && v.ruta.destino.codigoIATA == destinoCod
                        && v.fechaOperacion >= fechaInicio
                        && v.fechaOperacion < fechaFin)
                .SortBy(v => v.frecuencia.horaSalida)
                .ToListAsync();

            if (vuelosTramo1.Count == 0 || vuelosTramo2.Count == 0)
            {
                return resultado;
            }

            var todosIds = vuelosTramo1.Concat(vuelosTramo2).Select(v => v._id).ToList();
            var asignaciones = await _mongo.ObtenerAsignacionesQueOcupanAsync(
                Builders<Asignacion>.Filter.In(a => a.vueloId, todosIds));
            Vuelo.CalcularOcupacion(vuelosTramo1, asignaciones);
            Vuelo.CalcularOcupacion(vuelosTramo2, asignaciones);

            var itinerariosActivos = await _mongo.Itinerarios
                .Find(i => i.estado == "ACTIVO")
                .ToListAsync();

            foreach (var v1 in vuelosTramo1)
            {
                var llegada1 = TimeSpan.Parse(v1.frecuencia.horaLlegada);
                foreach (var v2 in vuelosTramo2)
                {
                    var salida2 = TimeSpan.Parse(v2.frecuencia.horaSalida);
                    // DP-10: Escala fija de 1 hora en Guayaquil y misma aeronave en ambos tramos
                    if (salida2 - llegada1 != TimeSpan.FromHours(1)) continue;
                    if (v1.aeronave == null || v2.aeronave == null || v1.aeronave.aeronaveId != v2.aeronave.aeronaveId) continue;

                    var ocupadosV1 = asignaciones.Where(a => a.vueloId == v1._id).Select(a => a.numeroAsiento).ToHashSet();
                    var ocupadosV2 = asignaciones.Where(a => a.vueloId == v2._id).Select(a => a.numeroAsiento).ToHashSet();
                    var libresComunes = Enumerable.Range(1, v1.aeronave.capacidadAsientos)
                        .Count(s => !ocupadosV1.Contains(s) && !ocupadosV2.Contains(s));

                    var pasado = v1.EsPasado || v2.EsPasado;
                    var cancelado = v1.estado == "CANCELADO" || v2.estado == "CANCELADO" ||
                                    v1.estado == "COMPLETADO" || v2.estado == "COMPLETADO";
                    var comercializable = !pasado && !cancelado && libresComunes >= pasajeros;

                    var itinMatch = itinerariosActivos.FirstOrDefault(i =>
                        i.tramos.Any(t => t.vueloId == v1._id) && i.tramos.Any(t => t.vueloId == v2._id));

                    var tarifaTotal = v1.Precio + v2.Precio;
                    var horarioTotal = $"{v1.HoraSalidaCorta} – {v2.HoraLlegadaCorta}";

                    resultado.Add(new OpcionItinerario
                    {
                        EsEscala = true,
                        ItinerarioId = itinMatch?._id,
                        VueloPrincipalId = v1._id,
                        VueloSegundoTramoId = v2._id,
                        Titulo = $"{origenCod} → {destinoCod} · Domingo · Escala fija 1h en GYE (misma aeronave)",
                        Subtitulo = $"Tramo 1 ({v1.CodigoVuelo}): {v1.HorarioTexto} · Tramo 2 ({v2.CodigoVuelo}): {v2.HorarioTexto} · {v1.AeronaveTexto}",
                        CodigoResumen = $"{v1.CodigoVuelo} + {v2.CodigoVuelo}",
                        FechaTexto = v1.FechaTexto,
                        HorarioTotal = horarioTotal,
                        FranjaHoraria = v1.FranjaHoraria,
                        TotalDisponibles = libresComunes,
                        TarifaPorPasajero = tarifaTotal,
                        TarifaTexto = $"$ {tarifaTotal:N2} USD",
                        Comercializable = comercializable,
                        Cancelado = cancelado || pasado,
                        MensajeEstado = !comercializable
                            ? (pasado
                                ? "Vuelo ya realizado (fecha pasada)"
                                : cancelado
                                    ? "Tramo no disponible"
                                    : libresComunes < pasajeros ? $"Disponibilidad insuficiente ({libresComunes} asiento(s) continuo(s) disp.)" : "Sin aeronave asignada")
                            : null,
                        Tramos = new List<Vuelo> { v1, v2 }
                    });
                }
            }

            return resultado;
        }

        private async Task<string> ObtenerAvisoDiaOperacionAsync(string origenCod, string destinoCod, DateTime fecha)
        {
            int diaBuscado = ((int)fecha.DayOfWeek + 6) % 7 + 1;

            if ((origenCod == "UIO" && destinoCod == "GPS") || (origenCod == "GPS" && destinoCod == "UIO"))
            {
                if (diaBuscado != 7)
                {
                    return $"La ruta {origenCod} → {destinoCod} (con escala en Guayaquil) opera exclusivamente los domingos. Elija otra fecha.";
                }
                return "No hay vuelos programados para la ruta a Galápagos en la fecha seleccionada.";
            }

            var ruta = await _mongo.Rutas
                .Find(r => r.activa && r.origen.codigoIATA == origenCod && r.destino.codigoIATA == destinoCod)
                .FirstOrDefaultAsync();

            if (ruta == null)
            {
                return "No existe una ruta activa para los criterios seleccionados.";
            }

            var diasActivos = ruta.frecuencias.Where(f => f.activa).Select(f => f.diaSemana).Distinct().OrderBy(d => d).ToList();
            if (!diasActivos.Contains(diaBuscado))
            {
                var nombres = string.Join(", ", diasActivos.Select(d => DiasNombres[d].ToLowerInvariant()));
                return $"La ruta {ruta.origen.localidad}–{ruta.destino.localidad} opera los días {nombres}. Elija otra fecha.";
            }

            return "No hay vuelos programados para los criterios seleccionados.";
        }

        private static List<SelectListItem> ObtenerDestinosSelect(
            string origenIata, List<Aeropuerto> aeropuertos, List<Ruta> rutas)
        {
            var destinosIata = rutas
                .Where(r => r.origen.codigoIATA == origenIata)
                .Select(r => r.destino.codigoIATA)
                .Distinct()
                .ToHashSet();

            // DP-09: Bloquear venta individual de tramos GYE <-> GPS
            if (origenIata == "GYE")
            {
                destinosIata.Remove("GPS");
            }

            if (origenIata == "GPS")
            {
                destinosIata.Remove("GYE");
            }

            if (origenIata == "UIO" &&
                rutas.Any(r => r.origen.codigoIATA == "UIO" && r.destino.codigoIATA == "GYE") &&
                rutas.Any(r => r.origen.codigoIATA == "GYE" && r.destino.codigoIATA == "GPS"))
            {
                destinosIata.Add("GPS");
            }

            if (origenIata == "GPS" &&
                rutas.Any(r => r.origen.codigoIATA == "GPS" && r.destino.codigoIATA == "GYE") &&
                rutas.Any(r => r.origen.codigoIATA == "GYE" && r.destino.codigoIATA == "UIO"))
            {
                destinosIata.Add("UIO");
            }

            return aeropuertos
                .Where(a => a.codigoIATA != origenIata && destinosIata.Contains(a.codigoIATA))
                .OrderBy(a => a.idSql)
                .Select(a => new SelectListItem
                {
                    Value = a.codigoIATA,
                    Text = (a.codigoIATA == "GPS" && origenIata == "UIO") || (a.codigoIATA == "UIO" && origenIata == "GPS")
                        ? $"{a.localidad} ({a.codigoIATA}) — escala GYE"
                        : $"{a.localidad} ({a.codigoIATA})"
                })
                .ToList();
        }

        private static List<HorarioOperacion> ConstruirHorariosOperacion(List<Ruta> rutas)
        {
            var lista = new List<HorarioOperacion>();
            foreach (var r in rutas.Where(x => x.origen.codigoIATA == "UIO"))
            {
                var dias = string.Join(" · ", r.frecuencias.Where(f => f.activa).Select(f => f.diaSemana).Distinct().OrderBy(d => d).Select(d => DiasNombres[d].Substring(0, 3)));
                var horas = string.Join(", ", r.frecuencias.Where(f => f.activa).Select(f => f.horaSalida[..5]).Distinct().OrderBy(h => h));
                lista.Add(new HorarioOperacion
                {
                    Ruta = $"{r.origen.localidad} ({r.origen.codigoIATA}) → {r.destino.localidad} ({r.destino.codigoIATA})",
                    Dias = dias,
                    Horarios = horas
                });
            }
            return lista;
        }
    }
}
