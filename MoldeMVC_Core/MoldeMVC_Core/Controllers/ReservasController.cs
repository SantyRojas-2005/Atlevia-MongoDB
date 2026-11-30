using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    [Authorize]
    public partial class ReservasController : Controller
    {
        private const string SessionKeyReserva = "ReservaEnCurso";
        private readonly AerolineaMongoContext _mongo;
        private readonly UserManager<IdentityUser> _userManager;

        public ReservasController(AerolineaMongoContext mongo, UserManager<IdentityUser> userManager)
        {
            _mongo = mongo;
            _userManager = userManager;
        }

        // Consulta de reservas del cliente autenticado
        [HttpGet]
        public async Task<IActionResult> MisReservas(
            DateTime? fechaDesde,
            DateTime? fechaHasta,
            string? estado = "Todos",
            int pagina = 1,
            string? mensajeExito = null,
            string? mensajeError = null)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(userId))
            {
                return Challenge();
            }

            string? errorFiltro = mensajeError;
            if (fechaDesde.HasValue && fechaHasta.HasValue && fechaHasta.Value.Date < fechaDesde.Value.Date)
            {
                errorFiltro = "La fecha 'Hasta' no puede ser anterior a 'Desde'.";
            }

            var reservasUsuario = await _mongo.Reservas
                .Find(r => r.usuarioId == userId)
                .SortByDescending(r => r.fechaCreacion)
                .ToListAsync();

            var resIds = reservasUsuario.Select(r => r._id).ToList();
            var asignaciones = resIds.Count > 0
                ? await _mongo.Asignaciones.Find(Builders<Asignacion>.Filter.In(a => a.reservaId, resIds)).ToListAsync()
                : new List<Asignacion>();
            var compras = resIds.Count > 0
                ? await _mongo.Compras.Find(Builders<Compra>.Filter.In(c => c.reservaId, resIds)).ToListAsync()
                : new List<Compra>();

            var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = vueloIds.Count > 0
                ? await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, vueloIds)).ToListAsync()
                : new List<Vuelo>();

            var filtradas = new List<Reserva>();
            foreach (var r in reservasUsuario)
            {
                var asigRes = asignaciones.Where(a => a.reservaId == r._id).ToList();
                var vuelosRes = asigRes
                    .Select(a => vuelos.FirstOrDefault(v => v._id == a.vueloId))
                    .Where(v => v != null)
                    .Cast<Vuelo>()
                    .DistinctBy(v => v._id)
                    .OrderBy(v => v.fechaOperacion)
                    .ThenBy(v => v.frecuencia.horaSalida)
                    .ToList();

                var primerVuelo = vuelosRes.FirstOrDefault();
                var fechaViaje = primerVuelo?.fechaOperacion.Date;

                if (!string.IsNullOrWhiteSpace(estado) && estado != "Todos" &&
                    !string.Equals(r.estado, estado, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (errorFiltro == null)
                {
                    if (fechaDesde.HasValue && fechaViaje.HasValue && fechaViaje.Value < fechaDesde.Value.Date)
                        continue;
                    if (fechaHasta.HasValue && fechaViaje.HasValue && fechaViaje.Value > fechaHasta.Value.Date)
                        continue;
                }

                var compraRes = compras.FirstOrDefault(c => c.reservaId == r._id);
                var total = compraRes?.importe ?? asigRes.Sum(a => a.importeTramo);
                var rutaTxt = vuelosRes.Count > 1
                    ? $"{vuelosRes.First().ruta.origen.localidad} → {vuelosRes.Last().ruta.destino.localidad} (escala)"
                    : primerVuelo?.RutaLocalidadesTexto ?? "—";

                r.FechaViajeTexto = primerVuelo?.FechaTexto ?? "—";
                r.RutaResumen = rutaTxt;
                r.CantidadPasajeros = asigRes.Select(a => a.pasajeroId).Distinct().Count();
                r.CompraAsociada = compraRes;
                r.TotalEstimado = total;
                r.TotalTexto = $"$ {total:N2} USD";
                r.PuedePagar = r.estado == "PENDIENTE" && compraRes?.estado != "PAGADA";
                r.AvisoExpiracion = r.estado == "PENDIENTE" && r.fechaExpiracion.HasValue
                    ? $"Expira: {r.ExpiraTexto}"
                    : null;

                filtradas.Add(r);
            }

            const int tamPagina = 8;
            var totalPaginas = Math.Max(1, (int)Math.Ceiling(filtradas.Count / (double)tamPagina));
            pagina = Math.Clamp(pagina, 1, totalPaginas);
            var paginados = filtradas.Skip((pagina - 1) * tamPagina).Take(tamPagina).ToList();

            var modelo = new Reserva
            {
                FiltroFechaDesde = fechaDesde,
                FiltroFechaHasta = fechaHasta,
                FiltroEstado = string.IsNullOrWhiteSpace(estado) ? "Todos" : estado,
                PaginaActual = pagina,
                TotalPaginas = totalPaginas,
                EstadosLista = new List<SelectListItem>
                {
                    new("Todos", "Todos"),
                    new("Pendiente", "PENDIENTE"),
                    new("Confirmada", "CONFIRMADA"),
                    new("Cancelada", "CANCELADA"),
                    new("Expirada", "EXPIRADA")
                },
                ListadoReservas = paginados,
                MensajeError = errorFiltro,
                MensajeExito = mensajeExito
            };

            return View(modelo);
        }

        // Detalle, gestión y cancelación de reserva
        [HttpGet]
        public async Task<IActionResult> Gestionar(string id, string? mensajeExito = null, string? mensajeError = null)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var reserva = await _mongo.Reservas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (reserva == null)
            {
                return NotFound();
            }

            var userId = _userManager.GetUserId(User);
            var esStaff = EsPersonalAutorizado();
            if (!esStaff && reserva.usuarioId != userId)
            {
                return Forbid();
            }

            await PoblarGestionarReservaAsync(reserva, esStaff);
            reserva.MensajeExito = mensajeExito;
            reserva.MensajeError = mensajeError;
            return View(reserva);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SolicitarCancelacion(string id, string motivoCancelacion)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _))
            {
                return NotFound();
            }

            var reserva = await _mongo.Reservas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (reserva == null)
            {
                return NotFound();
            }

            var userId = _userManager.GetUserId(User);
            var esStaff = EsPersonalAutorizado();
            if (!esStaff && reserva.usuarioId != userId)
            {
                return Forbid();
            }

            var motivoLimpio = (motivoCancelacion ?? string.Empty).Trim();
            if (motivoLimpio.Length < 10 || motivoLimpio.Length > 300)
            {
                await PoblarGestionarReservaAsync(reserva, esStaff);
                reserva.MotivoCancelacion = motivoCancelacion ?? string.Empty;
                reserva.MensajeError = "El motivo de cancelación debe tener entre 10 y 300 caracteres.";
                return View(nameof(Gestionar), reserva);
            }

            if (reserva.estado == "CANCELADA" || reserva.estado == "EXPIRADA")
            {
                return RedirectToAction(nameof(Gestionar), new
                {
                    id,
                    mensajeError = $"La reserva {reserva.CodigoTexto} ya se encuentra en estado {reserva.estado}."
                });
            }

            var asignaciones = await _mongo.Asignaciones.Find(a => a.reservaId == id).ToListAsync();
            var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = vueloIds.Count > 0
                ? await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, vueloIds)).ToListAsync()
                : new List<Vuelo>();

            // No se cancela una reserva cuyo vuelo ya salió ni una con check-in completado (aplica también a Counter/Admin)
            var motivoNoCancelable = MotivoNoCancelablePorVueloOCheckIn(asignaciones, vuelos);
            if (motivoNoCancelable != null)
            {
                await PoblarGestionarReservaAsync(reserva, esStaff);
                reserva.MotivoCancelacion = motivoCancelacion ?? string.Empty;
                reserva.MensajeError = motivoNoCancelable;
                return View(nameof(Gestionar), reserva);
            }

            // Política: las cancelaciones del cliente requieren al menos 24h de anticipación; Counter/Admin pueden asistir en casos autorizados
            var primerVuelo = vuelos.OrderBy(v => v.fechaOperacion).FirstOrDefault();
            if (!esStaff && primerVuelo != null && TimeSpan.TryParse(primerVuelo.frecuencia.horaSalida, out var horaSalida))
            {
                var salida = primerVuelo.fechaOperacion.Date.Add(horaSalida);
                if (salida - DateTime.Now < TimeSpan.FromHours(24) && salida > DateTime.Now)
                {
                    await PoblarGestionarReservaAsync(reserva, esStaff);
                    reserva.MotivoCancelacion = motivoCancelacion ?? string.Empty;
                    reserva.MensajeError = "Según la política vigente, solo se puede cancelar hasta 24 horas antes de la salida (acuda a Counter para asistencia).";
                    return View(nameof(Gestionar), reserva);
                }
            }

            // Actualizar reserva y liberar asientos a CANCELADA (vuelven a verde)
            await _mongo.Reservas.UpdateOneAsync(
                r => r._id == id,
                Builders<Reserva>.Update
                    .Set(r => r.estado, "CANCELADA")
                    .Set(r => r.fechaExpiracion, null));

            await _mongo.Asignaciones.UpdateManyAsync(
                a => a.reservaId == id,
                Builders<Asignacion>.Update.Set(a => a.estado, "CANCELADA"));

            // Si existía compra pagada, anularla y emitir Nota de Crédito académica con retención del 20% (DP-08)
            string detalleNota = string.Empty;
            var compra = await _mongo.Compras.Find(c => c.reservaId == id).FirstOrDefaultAsync();
            if (compra != null && compra.estado == "PAGADA")
            {
                var siguienteCompId = await ObtenerSiguienteComprobanteIdSqlAsync();
                var todasCompras = await _mongo.Compras.Find(Builders<Compra>.Filter.Empty).ToListAsync();
                var totalNotas = todasCompras.SelectMany(c => c.comprobantes).Count(cb => cb.tipo == "NOTA_CREDITO") + 1;
                var retencion = Math.Round(compra.importe * 0.20m, 2);
                var creditoNeto = Math.Round(compra.importe - retencion, 2);
                var numNc = $"NC-ACAD-{totalNotas:D6}";

                compra.estado = "ANULADA";
                foreach (var p in compra.pagos.Where(p => p.estado == "APROBADO"))
                {
                    p.estado = "REVERSADO";
                    p.mensajeResultado = $"Nota de Crédito {numNc} emitida: crédito neto $ {creditoNeto:N2} USD (80%) tras retención del 20% ($ {retencion:N2} USD). Motivo: {motivoLimpio}.";
                }
                foreach (var cb in compra.comprobantes.Where(cb => cb.tipo == "CONFIRMACION"))
                {
                    cb.estado = "ANULADO";
                }
                compra.comprobantes.Add(new ComprobanteCompra
                {
                    idSql = siguienteCompId,
                    tipo = "NOTA_CREDITO",
                    numero = numNc,
                    fechaEmision = DateTime.UtcNow,
                    estado = "EMITIDO"
                });

                await _mongo.Compras.ReplaceOneAsync(c => c._id == compra._id, compra);
                detalleNota = $" Se emitió la Nota de Crédito académica {numNc} por $ {creditoNeto:N2} USD (retención penalidad 20%: $ {retencion:N2} USD).";
            }
            else if (compra != null && compra.estado == "PENDIENTE")
            {
                await _mongo.Compras.UpdateOneAsync(
                    c => c._id == compra._id,
                    Builders<Compra>.Update.Set(c => c.estado, "ANULADA"));
            }

            return RedirectToAction(nameof(Gestionar), new
            {
                id,
                mensajeExito = $"Reserva {reserva.CodigoTexto} cancelada correctamente. Los asientos fueron liberados.{detalleNota}"
            });
        }

        private bool EsPersonalAutorizado() =>
            User.IsInRole(RolesUsuarios.RolCounter) ||
            User.IsInRole(RolesUsuarios.RolAdministrador) ||
            User.IsInRole(RolesUsuarios.RolSuperUsuario);
    }
}
