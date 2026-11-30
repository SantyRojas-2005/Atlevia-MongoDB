using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    [Authorize]
    public class CheckInController : Controller
    {
        private readonly AerolineaMongoContext _mongo;
        private readonly UserManager<IdentityUser> _userManager;

        public CheckInController(AerolineaMongoContext mongo, UserManager<IdentityUser> userManager)
        {
            _mongo = mongo;
            _userManager = userManager;
        }

        // Check-in en línea
        [HttpGet]
        public async Task<IActionResult> Index(
            string? codigoReserva,
            string? numeroDocumento,
            string? mensajeExito = null,
            string? mensajeError = null)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            var modelo = new Asignacion
            {
                FiltroCodigoReserva = (codigoReserva ?? string.Empty).Trim().ToUpperInvariant(),
                FiltroNumeroDocumento = (numeroDocumento ?? string.Empty).Trim().ToUpperInvariant(),
                MensajeExito = mensajeExito,
                MensajeError = mensajeError
            };

            if (!string.IsNullOrWhiteSpace(modelo.FiltroCodigoReserva) &&
                !string.IsNullOrWhiteSpace(modelo.FiltroNumeroDocumento))
            {
                await CargarResultadosCheckInAsync(modelo);
            }

            return View(modelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Buscar(Asignacion form)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            ModelState.Remove(nameof(Asignacion.numeroAsiento));
            form.FiltroCodigoReserva = (form.FiltroCodigoReserva ?? string.Empty).Trim().ToUpperInvariant();
            form.FiltroNumeroDocumento = (form.FiltroNumeroDocumento ?? string.Empty).Trim().ToUpperInvariant();

            if (string.IsNullOrWhiteSpace(form.FiltroCodigoReserva))
            {
                ModelState.AddModelError(nameof(Asignacion.FiltroCodigoReserva), "El código de reserva es obligatorio.");
            }
            if (string.IsNullOrWhiteSpace(form.FiltroNumeroDocumento))
            {
                ModelState.AddModelError(nameof(Asignacion.FiltroNumeroDocumento), "El número de documento es obligatorio.");
            }

            if (!ModelState.IsValid)
            {
                return View(nameof(Index), form);
            }

            await CargarResultadosCheckInAsync(form);
            return View(nameof(Index), form);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Confirmar(
            string filtroCodigoReserva,
            string filtroNumeroDocumento,
            List<string> asignacionesSeleccionadas)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            var modelo = new Asignacion
            {
                FiltroCodigoReserva = (filtroCodigoReserva ?? string.Empty).Trim().ToUpperInvariant(),
                FiltroNumeroDocumento = (filtroNumeroDocumento ?? string.Empty).Trim().ToUpperInvariant()
            };

            if (asignacionesSeleccionadas == null || asignacionesSeleccionadas.Count == 0)
            {
                modelo.MensajeError = "Seleccione al menos un pasajero/tramo elegible para confirmar el check-in.";
                await CargarResultadosCheckInAsync(modelo);
                return View(nameof(Index), modelo);
            }

            var reserva = await _mongo.Reservas.Find(r => r.codigoReserva == modelo.FiltroCodigoReserva).FirstOrDefaultAsync();
            if (reserva == null || (!EsStaff() && reserva.usuarioId != _userManager.GetUserId(User)))
            {
                modelo.MensajeError = "No se encontró una reserva autorizada con esos datos.";
                return View(nameof(Index), modelo);
            }

            var asignaciones = await _mongo.Asignaciones
                .Find(Builders<Asignacion>.Filter.In(a => a._id, asignacionesSeleccionadas.Where(id => ObjectId.TryParse(id, out _))))
                .ToListAsync();

            if (asignaciones.Count == 0 || asignaciones.Any(a => a.reservaId != reserva._id))
            {
                modelo.MensajeError = "Las asignaciones seleccionadas no pertenecen a la reserva indicada.";
                await CargarResultadosCheckInAsync(modelo);
                return View(nameof(Index), modelo);
            }

            var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = vueloIds.Count > 0
                ? await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, vueloIds)).ToListAsync()
                : new List<Vuelo>();

            // Calcular siguiente idSql de check-in
            var todasConCheckIn = await _mongo.Asignaciones
                .Find(a => a.checkIn != null)
                .ToListAsync();
            int nextCheckInId = todasConCheckIn
                .Where(a => a.checkIn != null)
                .Select(a => a.checkIn!.idSql)
                .DefaultIfEmpty(0)
                .Max() + 1;

            int completados = 0;
            foreach (var asig in asignaciones)
            {
                if (asig.estado != "CONFIRMADA" || reserva.estado != "CONFIRMADA") continue;
                if (asig.checkIn != null && asig.checkIn.estado == "COMPLETADO") continue;

                var vueloAsig = vuelos.FirstOrDefault(v => v._id == asig.vueloId);
                if (vueloAsig == null || vueloAsig.estado == "CANCELADO") continue;
                var (enVentana, _) = EvaluarVentanaCheckInDP12(vueloAsig);
                if (!enVentana) continue;

                asig.checkIn = new CheckInAsignacion
                {
                    idSql = nextCheckInId++,
                    fechaRegistro = DateTime.UtcNow,
                    estado = "COMPLETADO"
                };

                await _mongo.Asignaciones.ReplaceOneAsync(a => a._id == asig._id, asig);
                completados++;
            }

            if (completados == 0)
            {
                modelo.MensajeError = "El check-in solo puede completarse para reservas pagadas (CONFIRMADA), sin check-in previo y dentro de la ventana de 48h a 2h antes del despegue.";
            }
            else
            {
                modelo.MensajeExito = $"Check-in completado correctamente para {completados} registro(s).";
            }

            await CargarResultadosCheckInAsync(modelo);
            return View(nameof(Index), modelo);
        }

        private async Task CargarResultadosCheckInAsync(Asignacion modelo)
        {
            modelo.BusquedaRealizada = true;
            var reserva = await _mongo.Reservas.Find(r => r.codigoReserva == modelo.FiltroCodigoReserva).FirstOrDefaultAsync();
            if (reserva == null)
            {
                modelo.MensajeError ??= "No se encontró una reserva con esos datos.";
                return;
            }

            var userId = _userManager.GetUserId(User);
            if (!EsStaff() && reserva.usuarioId != userId)
            {
                modelo.MensajeError ??= "No se encontró una reserva con esos datos.";
                return;
            }

            var asignaciones = await _mongo.Asignaciones.Find(a => a.reservaId == reserva._id).ToListAsync();
            var pasIds = asignaciones.Select(a => a.pasajeroId).Distinct().ToList();
            var pasajeros = pasIds.Count > 0
                ? await _mongo.Pasajeros.Find(Builders<Pasajero>.Filter.In(p => p._id, pasIds)).ToListAsync()
                : new List<Pasajero>();

            if (!pasajeros.Any(p => p.numeroDocumento.Equals(modelo.FiltroNumeroDocumento, StringComparison.OrdinalIgnoreCase)))
            {
                modelo.MensajeError ??= "No se encontró una reserva con esos datos.";
                return;
            }

            var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = vueloIds.Count > 0
                ? await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, vueloIds)).ToListAsync()
                : new List<Vuelo>();

            modelo.ReservaAsociada = reserva;
            modelo.reservaId = reserva._id;

            foreach (var a in asignaciones)
            {
                var p = pasajeros.FirstOrDefault(x => x._id == a.pasajeroId);
                var v = vuelos.FirstOrDefault(x => x._id == a.vueloId);

                bool yaCompletado = a.checkIn?.estado == "COMPLETADO";
                bool vueloCancelado = v?.estado == "CANCELADO";
                bool pagada = a.estado == "CONFIRMADA" && reserva.estado == "CONFIRMADA";
                var (enVentana, motivoVentana) = EvaluarVentanaCheckInDP12(v);
                bool elegible = pagada && !yaCompletado && !vueloCancelado && enVentana;

                string motivo = yaCompletado
                    ? "Check-in completado"
                    : !pagada
                        ? "Requiere compra pagada"
                        : vueloCancelado
                            ? "Vuelo cancelado"
                            : !enVentana
                                ? motivoVentana
                                : "Elegible";

                a.PasajeroAsociado = p;
                a.VueloAsociado = v;
                a.ReservaAsociada = reserva;
                a.ElegibleCheckIn = elegible;
                a.MotivoElegibilidad = motivo;

                modelo.AsignacionesCheckIn.Add(a);
            }
        }

        private static (bool DentroVentana, string Motivo) EvaluarVentanaCheckInDP12(Vuelo? v)
        {
            if (v == null || v.frecuencia == null || !TimeSpan.TryParse(v.frecuencia.horaSalida, out var horaSalida))
            {
                return (false, "Horario de vuelo no disponible");
            }

            var salida = v.fechaOperacion.Date.Add(horaSalida);
            var faltan = salida - DateTime.Now;

            if (faltan > TimeSpan.FromHours(48))
            {
                return (false, "Disponible desde 48h antes del despegue");
            }

            if (faltan < TimeSpan.FromHours(2))
            {
                return (false, "Ventana cerrada (< 2h antes del despegue)");
            }

            return (true, "Elegible");
        }

        private bool EsStaff() =>
            User.IsInRole(RolesUsuarios.RolCounter) ||
            User.IsInRole(RolesUsuarios.RolAdministrador) ||
            User.IsInRole(RolesUsuarios.RolSuperUsuario);
    }
}
