using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    [Authorize(Roles = RolesUsuarios.RolCounter + "," + RolesUsuarios.RolAdministrador + "," + RolesUsuarios.RolSuperUsuario)]
    public class CounterController : Controller
    {
        private readonly AerolineaMongoContext _mongo;
        private readonly UserManager<IdentityUser> _userManager;

        public CounterController(AerolineaMongoContext mongo, UserManager<IdentityUser> userManager)
        {
            _mongo = mongo;
            _userManager = userManager;
        }

        // Atención presencial de counter (retorna entidad Reserva con sus parciales)
        [HttpGet]
        public async Task<IActionResult> Index(
            string? codigoReserva,
            string? numeroDocumento,
            string? filtroCodigoReserva,
            string? filtroNumeroDocumento)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            var cod = (codigoReserva ?? filtroCodigoReserva)?.Trim().ToUpperInvariant();
            var doc = (numeroDocumento ?? filtroNumeroDocumento)?.Trim().ToUpperInvariant();

            var modelo = new Reserva
            {
                FiltroCodigoReserva = cod,
                FiltroNumeroDocumento = doc,
                BusquedaRealizada = !string.IsNullOrWhiteSpace(cod) || !string.IsNullOrWhiteSpace(doc)
            };

            var hoyUtc = DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Utc);
            var candidatos = await _mongo.Vuelos
                .Find(v => v.fechaOperacion >= hoyUtc && (v.estado == "PROGRAMADO" || v.estado == "CONFIRMADO"))
                .SortBy(v => v.fechaOperacion)
                .ToListAsync();
            modelo.VuelosProximos = candidatos.Where(v => !v.EsPasado).Take(8).ToList();

            var asigProximos = await _mongo.ObtenerAsignacionesQueOcupanAsync(
                Builders<Asignacion>.Filter.In(a => a.vueloId, modelo.VuelosProximos.Select(v => v._id)));
            Vuelo.CalcularOcupacion(modelo.VuelosProximos, asigProximos);

            if (modelo.BusquedaRealizada)
            {
                var reservasEncontradas = new List<Reserva>();

                if (!string.IsNullOrWhiteSpace(modelo.FiltroCodigoReserva))
                {
                    var porCodigo = await _mongo.Reservas
                        .Find(r => r.codigoReserva == modelo.FiltroCodigoReserva)
                        .ToListAsync();
                    reservasEncontradas.AddRange(porCodigo);
                }

                if (!string.IsNullOrWhiteSpace(modelo.FiltroNumeroDocumento))
                {
                    var pasajero = await _mongo.Pasajeros
                        .Find(p => p.numeroDocumento == modelo.FiltroNumeroDocumento)
                        .FirstOrDefaultAsync();

                    if (pasajero != null)
                    {
                        var asigPas = await _mongo.Asignaciones
                            .Find(a => a.pasajeroId == pasajero._id)
                            .ToListAsync();
                        var resIds = asigPas.Select(a => a.reservaId).Distinct().ToList();
                        if (resIds.Count > 0)
                        {
                            var porDoc = await _mongo.Reservas
                                .Find(Builders<Reserva>.Filter.In(r => r._id, resIds))
                                .ToListAsync();
                            reservasEncontradas.AddRange(porDoc);
                        }
                    }
                }

                reservasEncontradas = reservasEncontradas
                    .GroupBy(r => r._id)
                    .Select(g => g.First())
                    .OrderByDescending(r => r.fechaCreacion)
                    .ToList();

                if (reservasEncontradas.Count == 0)
                {
                    modelo.MensajeInfo = "No se encontraron reservas para los criterios ingresados.";
                }
                else
                {
                    modelo.ListadoReservas = await EnriquecerListadoReservasAsync(reservasEncontradas);
                }
            }
            else
            {
                var recientes = await _mongo.Reservas
                    .Find(Builders<Reserva>.Filter.Empty)
                    .SortByDescending(r => r.fechaCreacion)
                    .Limit(10)
                    .ToListAsync();
                modelo.ListadoReservas = await EnriquecerListadoReservasAsync(recientes);
            }

            return View(modelo);
        }

        private async Task<List<Reserva>> EnriquecerListadoReservasAsync(List<Reserva> reservas)
        {
            if (reservas.Count == 0) return reservas;

            var resIds = reservas.Select(r => r._id).ToList();
            var asignaciones = await _mongo.Asignaciones
                .Find(Builders<Asignacion>.Filter.In(a => a.reservaId, resIds))
                .ToListAsync();
            var compras = await _mongo.Compras
                .Find(Builders<Compra>.Filter.In(c => c.reservaId, resIds))
                .ToListAsync();
            var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = vueloIds.Count > 0
                ? await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, vueloIds)).ToListAsync()
                : new List<Vuelo>();

            foreach (var r in reservas)
            {
                var asigRes = asignaciones.Where(a => a.reservaId == r._id).ToList();
                var compraRes = compras.FirstOrDefault(c => c.reservaId == r._id);
                var vuelosRes = asigRes.Select(a => vuelos.FirstOrDefault(v => v._id == a.vueloId)).Where(v => v != null).Cast<Vuelo>().ToList();
                var primerVuelo = vuelosRes.OrderBy(v => v.fechaOperacion).FirstOrDefault();
                var user = await _userManager.FindByIdAsync(r.usuarioId);

                var total = compraRes?.importe ?? asigRes.Sum(a => a.importeTramo);
                r.TitularNombre = user?.UserName ?? r.usuarioId;
                r.FechaViajeTexto = primerVuelo?.FechaTexto ?? "—";
                r.RutaResumen = vuelosRes.Count > 1
                    ? $"{vuelosRes.First().ruta.origen.codigoIATA} → {vuelosRes.Last().ruta.destino.codigoIATA} (escala)"
                    : primerVuelo?.RutaTexto ?? "—";
                r.CantidadPasajeros = asigRes.Select(a => a.pasajeroId).Distinct().Count();
                r.CompraAsociada = compraRes;
                r.TotalEstimado = total;
                r.TotalTexto = $"$ {total:N2} USD";
                r.PuedePagar = r.estado == "PENDIENTE" && compraRes?.estado != "PAGADA";
            }

            return reservas;
        }
    }
}
