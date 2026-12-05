using Microsoft.AspNetCore.Mvc.Rendering;
using MoldeMVC_Core.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    public partial class ReservasController
    {
        private async Task<(List<Vuelo> Tramos, string? Error)> CargarTramosParaReservaAsync(
            string vueloPrincipalId, string? itinerarioId, string? tramo2Id = null)
        {
            var principal = await _mongo.Vuelos.Find(v => v._id == vueloPrincipalId).FirstOrDefaultAsync();
            if (principal == null)
            {
                return (new List<Vuelo>(), "No se encontró el vuelo seleccionado.");
            }

            if (!string.IsNullOrWhiteSpace(tramo2Id))
            {
                if (!ObjectId.TryParse(tramo2Id, out _) || tramo2Id == vueloPrincipalId)
                {
                    return (new List<Vuelo>(), "El segundo tramo indicado no es válido.");
                }

                var v2 = await _mongo.Vuelos.Find(v => v._id == tramo2Id).FirstOrDefaultAsync();
                if (v2 == null)
                {
                    return (new List<Vuelo>(), "No se encontró el segundo tramo seleccionado.");
                }

                var (conexionValida, errorConexion) = Itinerario.ValidarConexionComercial(principal, v2);
                if (!conexionValida)
                {
                    return (new List<Vuelo>(), errorConexion);
                }

                return (new List<Vuelo> { principal, v2 }, null);
            }

            if (!string.IsNullOrWhiteSpace(itinerarioId))
            {
                if (!ObjectId.TryParse(itinerarioId, out _))
                {
                    return (new List<Vuelo>(), "El itinerario indicado no es válido.");
                }

                var itin = await _mongo.Itinerarios.Find(i => i._id == itinerarioId).FirstOrDefaultAsync();
                if (itin != null && itin.tramos.Count > 1)
                {
                    var ids = itin.tramos.OrderBy(t => t.orden).Select(t => t.vueloId).ToList();
                    var idx = ids.IndexOf(vueloPrincipalId);
                    if (idx >= 0 && idx + 1 < ids.Count)
                    {
                        var v2 = await _mongo.Vuelos.Find(v => v._id == ids[idx + 1]).FirstOrDefaultAsync();
                        if (v2 == null)
                        {
                            return (new List<Vuelo>(), "El segundo tramo del itinerario no existe.");
                        }

                        var (conexionValida, errorConexion) = Itinerario.ValidarConexionComercial(principal, v2);
                        if (!conexionValida)
                        {
                            return (new List<Vuelo>(), errorConexion);
                        }

                        return (new List<Vuelo> { principal, v2 }, null);
                    }
                }
            }

            if (Itinerario.EsTramoIndividualProhibidoGyeGps(principal))
            {
                return (new List<Vuelo>(),
                    "Por política comercial, no se comercializan tramos individuales entre Guayaquil y Galápagos. Seleccione el itinerario integral UIO ↔ GPS.");
            }

            return (new List<Vuelo> { principal }, null);
        }

        private async Task<Reserva> ArmarSeleccionAsientoReservaAsync(
            List<Vuelo> tramos, string vueloPrincipalId, string? itinerarioId, int pasajerosCount)
        {
            var aeroIds = tramos.Where(t => t.aeronave != null).Select(t => t.aeronave!.aeronaveId).Distinct().ToList();
            var aeronaves = aeroIds.Count > 0
                ? await _mongo.Aeronaves.Find(Builders<Aeronave>.Filter.In(a => a._id, aeroIds)).ToListAsync()
                : new List<Aeronave>();

            var asignaciones = await _mongo.ObtenerAsignacionesQueOcupanAsync(
                Builders<Asignacion>.Filter.In(a => a.vueloId, tramos.Select(t => t._id)));

            for (int i = 0; i < tramos.Count; i++)
            {
                var t = tramos[i];
                var aero = t.aeronave != null ? aeronaves.FirstOrDefault(a => a._id == t.aeronave.aeronaveId) : null;
                t.CalcularAsientos(aero, asignaciones);
            }

            // DP-10: En itinerarios con escala, el cliente conserva exactamente el mismo asiento en todos los tramos
            if (tramos.Count > 1)
            {
                var bloqueadosPorNum = new Dictionary<int, string>();
                for (int num = 1; num <= 7; num++)
                {
                    if (tramos.Any(t => t.Asientos.Any(a => a.NumeroAsiento == num && a.Ocupado)))
                        bloqueadosPorNum[num] = "OCUPADO";
                    else if (tramos.Any(t => t.Asientos.Any(a => a.NumeroAsiento == num && a.Reservado)))
                        bloqueadosPorNum[num] = "RESERVADO";
                }

                foreach (var t in tramos)
                {
                    foreach (var asiento in t.Asientos)
                    {
                        if (bloqueadosPorNum.TryGetValue(asiento.NumeroAsiento, out var estadoBlk))
                        {
                            asiento.Ocupado = estadoBlk == "OCUPADO";
                            asiento.Reservado = estadoBlk == "RESERVADO";
                            asiento.EstadoVisual = estadoBlk;
                            asiento.ColorEstado = estadoBlk == "OCUPADO" ? "Rojo" : "Morado";
                            asiento.ClaseCss = estadoBlk == "OCUPADO" ? "asiento-ocupado" : "asiento-reservado";
                        }
                    }
                    t.AsientosConfirmados = t.Asientos.Count(a => a.Ocupado);
                    t.AsientosReservados = t.Asientos.Count(a => a.Reservado);
                    t.AsientosOcupados = t.AsientosConfirmados + t.AsientosReservados;
                }
            }

            return new Reserva
            {
                EsEscala = tramos.Count > 1,
                VueloPrincipalId = vueloPrincipalId,
                ItinerarioId = itinerarioId,
                VueloSegundoTramoId = tramos.Count > 1 ? tramos[1]._id : null,
                CantidadPasajeros = pasajerosCount,
                Tramos = tramos,
                EsStaff = EsPersonalAutorizado(),
                MensajeInfo = tramos.Count > 1
                    ? "Itinerario con escala fija de 1h en Guayaquil: se utiliza la misma aeronave y el asiento elegido se aplica de forma continua a ambos tramos. Su selección es temporal."
                    : "Su selección es temporal: la reserva se registra al confirmar en el paso 3."
            };
        }

        private async Task<(bool Valido, string? Error)> ValidarSeleccionAsientosAsync(
            List<Vuelo> tramos, int pasajerosCount, Dictionary<string, int> mapaSeleccion)
        {
            if (tramos.Any(t => t.EsPasado))
            {
                return (false, "No se pueden reservar vuelos cuya fecha y hora de salida ya pasaron.");
            }

            if (tramos.Any(t => !t.TieneAeronave || (t.estado != "PROGRAMADO" && t.estado != "CONFIRMADO")))
            {
                return (false, "Alguno de los tramos seleccionados no está habilitado o no tiene aeronave asignada.");
            }

            if (tramos.Count == 1 && Itinerario.EsTramoIndividualProhibidoGyeGps(tramos[0]))
            {
                return (false, "Por política comercial, no se comercializan tramos individuales entre Guayaquil y Galápagos.");
            }

            if (tramos.Count > 1)
            {
                var (conexionOk, errorConexion) = Itinerario.ValidarConexionComercial(tramos[0], tramos[1]);
                if (!conexionOk)
                {
                    return (false, errorConexion);
                }
            }

            var asignacionesOcupan = await _mongo.ObtenerAsignacionesQueOcupanAsync(
                Builders<Asignacion>.Filter.In(a => a.vueloId, tramos.Select(t => t._id)));

            for (int tIdx = 0; tIdx < tramos.Count; tIdx++)
            {
                var vuelo = tramos[tIdx];
                var ocupados = asignacionesOcupan
                    .Where(a => a.vueloId == vuelo._id)
                    .Select(a => a.numeroAsiento)
                    .ToHashSet();

                if (ocupados.Count + pasajerosCount > (vuelo.Capacidad ?? 7))
                {
                    return (false, $"El vuelo {vuelo.CodigoVuelo} no cuenta con {pasajerosCount} asientos disponibles (capacidad máxima: 7).");
                }

                var elegidosEnTramo = new HashSet<int>();
                for (int pIdx = 0; pIdx < pasajerosCount; pIdx++)
                {
                    var key = $"{pIdx}_{tIdx}";
                    if (!mapaSeleccion.TryGetValue(key, out var asiento) || asiento < 1 || asiento > 7)
                    {
                        return (false, $"Falta asignar asiento al Pasajero {pIdx + 1} en el tramo {tIdx + 1}.");
                    }

                    if (!elegidosEnTramo.Add(asiento))
                    {
                        return (false, "No se puede asignar el mismo asiento a dos pasajeros en el mismo tramo.");
                    }

                    if (ocupados.Contains(asiento))
                    {
                        var cod = new Asignacion { numeroAsiento = asiento }.CodigoAsiento;
                        return (false, $"El asiento {cod} acaba de ser ocupado en el vuelo {vuelo.CodigoVuelo}. Seleccione otro.");
                    }
                }
            }

            if (tramos.Count > 1)
            {
                for (int pIdx = 0; pIdx < pasajerosCount; pIdx++)
                {
                    var asientoBase = mapaSeleccion[$"{pIdx}_0"];
                    for (int tIdx = 1; tIdx < tramos.Count; tIdx++)
                    {
                        if (mapaSeleccion[$"{pIdx}_{tIdx}"] != asientoBase)
                        {
                            return (false, $"Por política de escala continua, el Pasajero {pIdx + 1} debe conservar el mismo asiento en todos los tramos.");
                        }
                    }
                }
            }

            return (true, null);
        }

        private async Task<Reserva> ArmarPasajerosReservaAsync(
            ReservaEnCursoSession sesion, List<Pasajero>? actuales = null)
        {
            var tramos = await _mongo.Vuelos
                .Find(Builders<Vuelo>.Filter.In(v => v._id, sesion.TramoVueloIds))
                .ToListAsync();
            tramos = sesion.TramoVueloIds.Select(id => tramos.First(v => v._id == id)).ToList();

            var tipos = await _mongo.Catalogos
                .Find(c => c.tipo == "TipoDocumentoIdentidad")
                .SortBy(c => c.descripcion)
                .ToListAsync();

            var listaPasajeros = new List<Pasajero>();
            for (int i = 0; i < sesion.PasajerosCount; i++)
            {
                var item = (actuales != null && i < actuales.Count)
                    ? actuales[i]
                    : (i < sesion.Pasajeros.Count ? sesion.Pasajeros[i] : new Pasajero());
                item.IndiceFormulario = i + 1;
                item.AsientosResumen = ConstruirResumenAsientosPasajero(sesion, i, tramos);
                if (string.IsNullOrWhiteSpace(item.tipoDocumentoCodigo) && item.tipoDocumento != null)
                {
                    item.tipoDocumentoCodigo = item.tipoDocumento.codigo;
                }
                listaPasajeros.Add(item);
            }

            return new Reserva
            {
                VueloPrincipalId = sesion.VueloPrincipalId,
                ItinerarioId = sesion.ItinerarioId,
                EsEscala = sesion.EsEscala,
                CantidadPasajeros = sesion.PasajerosCount,
                Tramos = tramos,
                PasajerosFormulario = listaPasajeros,
                TiposDocumento = tipos.Count > 0
                    ? tipos.Select(t => new SelectListItem(t.descripcion, t.codigo)).ToList()
                    : new List<SelectListItem> { new("Cédula de identidad", "CEDULA"), new("Pasaporte", "PASAPORTE") }
            };
        }

        private async Task<Dictionary<string, string>> ValidarPasajerosEnServidorAsync(
            List<Pasajero> pasajeros, List<string> tramoVueloIds)
        {
            var errores = new Dictionary<string, string>();
            var docsEnReserva = new HashSet<string>();

            var asignacionesOcupan = await _mongo.ObtenerAsignacionesQueOcupanAsync(
                Builders<Asignacion>.Filter.In(a => a.vueloId, tramoVueloIds));
            var pasIdsActivos = asignacionesOcupan.Select(a => a.pasajeroId).Distinct().ToList();
            var pasajerosEnVuelos = pasIdsActivos.Count > 0
                ? await _mongo.Pasajeros.Find(Builders<Pasajero>.Filter.In(p => p._id, pasIdsActivos)).ToListAsync()
                : new List<Pasajero>();

            for (int i = 0; i < pasajeros.Count; i++)
            {
                var p = pasajeros[i];
                var (esValido, msg) = Pasajero.ValidarDatosBasicos(
                    p.tipoDocumentoCodigo, p.numeroDocumento, p.nombres, p.apellidos,
                    p.fechaNacimiento, p.correo, p.telefono);

                if (!esValido && msg != null)
                {
                    errores[$"PasajerosFormulario[{i}].numeroDocumento"] = msg;
                    continue;
                }

                var docKey = $"{p.tipoDocumentoCodigo}:{p.numeroDocumento.Trim().ToUpperInvariant()}";
                if (!docsEnReserva.Add(docKey))
                {
                    errores[$"PasajerosFormulario[{i}].numeroDocumento"] = "No se puede repetir el mismo pasajero en la misma reserva.";
                    continue;
                }

                var existente = pasajerosEnVuelos.FirstOrDefault(db =>
                    db.tipoDocumento.codigo == p.tipoDocumentoCodigo &&
                    db.numeroDocumento.Equals(p.numeroDocumento.Trim(), StringComparison.OrdinalIgnoreCase));

                if (existente != null && asignacionesOcupan.Any(a => a.pasajeroId == existente._id))
                {
                    errores[$"PasajerosFormulario[{i}].numeroDocumento"] = "Este pasajero ya tiene un asiento asignado en uno de los vuelos seleccionados.";
                }
            }

            return errores;
        }

        private async Task<Reserva> ArmarConfirmarReservaAsync(ReservaEnCursoSession sesion)
        {
            var tramos = await _mongo.Vuelos
                .Find(Builders<Vuelo>.Filter.In(v => v._id, sesion.TramoVueloIds))
                .ToListAsync();
            tramos = sesion.TramoVueloIds.Select(id => tramos.First(v => v._id == id)).ToList();

            var tarifaPorPasajero = tramos.Sum(t => t.Precio);
            var total = tarifaPorPasajero * sesion.PasajerosCount;
            var listaPasajeros = new List<Pasajero>();

            for (int i = 0; i < sesion.Pasajeros.Count; i++)
            {
                var p = sesion.Pasajeros[i];
                var asientosTramo = new List<string>();
                for (int tIdx = 0; tIdx < tramos.Count; tIdx++)
                {
                    sesion.AsientosPorPasajeroTramo.TryGetValue($"{i}_{tIdx}", out var num);
                    asientosTramo.Add(new Asignacion { numeroAsiento = num }.CodigoAsiento);
                }

                p.IndiceFormulario = i + 1;
                p.tipoDocumento ??= new TipoDocumento
                {
                    codigo = p.tipoDocumentoCodigo,
                    descripcion = p.tipoDocumentoCodigo == "PASAPORTE" ? "Pasaporte" : "Cédula de identidad"
                };
                p.AsientosPorTramo = asientosTramo;
                p.ImporteEstimadoTexto = $"$ {tarifaPorPasajero:N2} USD";
                listaPasajeros.Add(p);
            }

            return new Reserva
            {
                VueloPrincipalId = sesion.VueloPrincipalId,
                ItinerarioId = sesion.ItinerarioId,
                EsEscala = sesion.EsEscala,
                CantidadPasajeros = sesion.PasajerosCount,
                Tramos = tramos,
                PasajerosFormulario = listaPasajeros,
                TotalEstimado = total,
                TotalTexto = $"$ {total:N2} USD"
            };
        }

        private static string ConstruirResumenAsientosPasajero(
            ReservaEnCursoSession sesion, int pIdx, List<Vuelo> tramos)
        {
            var partes = new List<string>();
            for (int tIdx = 0; tIdx < tramos.Count; tIdx++)
            {
                if (sesion.AsientosPorPasajeroTramo.TryGetValue($"{pIdx}_{tIdx}", out var num))
                {
                    var cod = new Asignacion { numeroAsiento = num }.CodigoAsiento;
                    partes.Add(tramos.Count > 1 ? $"Tramo {tIdx + 1}: {cod}" : $"Asiento {cod}");
                }
            }
            return string.Join(" · ", partes);
        }

        /// <summary>
        /// Devuelve el motivo por el que una reserva ya no puede cancelarse (null si todavía se puede):
        /// algún vuelo ya salió o algún pasajero ya completó el check-in. Aplica a todos los roles.
        /// </summary>
        private static string? MotivoNoCancelablePorVueloOCheckIn(IEnumerable<Asignacion> asignaciones, IEnumerable<Vuelo> vuelos)
        {
            if (vuelos.Any(v => v.estado == "COMPLETADO" || v.EsPasado))
            {
                return "No se puede cancelar la reserva porque incluye un vuelo que ya salió.";
            }

            if (asignaciones.Any(a => a.checkIn != null && a.checkIn.estado == "COMPLETADO"))
            {
                return "No se puede cancelar la reserva porque el pasajero ya realizó el check-in.";
            }

            return null;
        }

        private async Task PoblarGestionarReservaAsync(Reserva reserva, bool esStaff)
        {
            var asignaciones = await _mongo.Asignaciones.Find(a => a.reservaId == reserva._id).ToListAsync();
            var compra = await _mongo.Compras.Find(c => c.reservaId == reserva._id).FirstOrDefaultAsync();

            var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var pasIds = asignaciones.Select(a => a.pasajeroId).Distinct().ToList();
            var vuelos = vueloIds.Count > 0
                ? await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, vueloIds)).ToListAsync()
                : new List<Vuelo>();
            var pasajeros = pasIds.Count > 0
                ? await _mongo.Pasajeros.Find(Builders<Pasajero>.Filter.In(p => p._id, pasIds)).ToListAsync()
                : new List<Pasajero>();

            int orden = 1;
            foreach (var a in asignaciones)
            {
                a.OrdenTramo = orden++;
                a.VueloAsociado = vuelos.FirstOrDefault(x => x._id == a.vueloId);
                a.PasajeroAsociado = pasajeros.FirstOrDefault(x => x._id == a.pasajeroId);
            }

            bool estadoCancelable = reserva.estado == "PENDIENTE" || reserva.estado == "CONFIRMADA";
            var motivoOperativo = estadoCancelable ? MotivoNoCancelablePorVueloOCheckIn(asignaciones, vuelos) : null;
            bool puedeCancelar = estadoCancelable && motivoOperativo == null;
            var total = compra?.importe ?? asignaciones.Sum(a => a.importeTramo);

            reserva.CompraAsociada = compra;
            reserva.AsignacionesDetalle = asignaciones;
            reserva.TotalEstimado = total;
            reserva.TotalTexto = $"$ {total:N2} USD";
            reserva.PuedeCancelar = puedeCancelar;
            reserva.PuedePagar = reserva.estado == "PENDIENTE" && compra?.estado != "PAGADA";
            reserva.MotivoNoCancelable = puedeCancelar
                ? null
                : motivoOperativo ?? $"No se puede cancelar una reserva en estado {reserva.estado}.";
            reserva.EsStaff = esStaff;
        }

        private async Task<int> ObtenerSiguienteComprobanteIdSqlAsync()
        {
            var compras = await _mongo.Compras.Find(Builders<Compra>.Filter.Empty).ToListAsync();
            var max = compras.SelectMany(c => c.comprobantes).Select(cb => cb.idSql).DefaultIfEmpty(0).Max();
            return max + 1;
        }
    }
}
