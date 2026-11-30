using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    [Authorize]
    public class ComprobantesController : Controller
    {
        private readonly AerolineaMongoContext _mongo;
        private readonly UserManager<IdentityUser> _userManager;

        public ComprobantesController(AerolineaMongoContext mongo, UserManager<IdentityUser> userManager)
        {
            _mongo = mongo;
            _userManager = userManager;
        }

        // Visualización de comprobantes académicos
        [HttpGet]
        public async Task<IActionResult> Index(DateTime? desde, DateTime? hasta, string? tipo = "Todos", string? numero = null)
        {
            var modelo = await ConstruirCompraComprobantesAsync(desde, hasta, tipo, numero);
            return View(modelo);
        }

        // Abre el PDF directamente en el navegador (visor integrado) para revisarlo sin descargarlo.
        [HttpGet]
        public async Task<IActionResult> Ver(string numero)
        {
            if (string.IsNullOrWhiteSpace(numero))
            {
                return NotFound();
            }

            var detalle = await ObtenerDetalleComprobanteAutorizadoAsync(numero.Trim());
            if (detalle == null)
            {
                return Forbid();
            }

            var bytes = ComprobantePdfBuilder.GenerarPdf(detalle);
            Response.Headers["Content-Disposition"] = $"inline; filename=\"Comprobante_{detalle.Numero}.pdf\"";
            return File(bytes, "application/pdf");
        }

        [HttpGet]
        public async Task<IActionResult> DescargarPdf(string numero)
        {
            if (string.IsNullOrWhiteSpace(numero))
            {
                return NotFound();
            }

            var detalle = await ObtenerDetalleComprobanteAutorizadoAsync(numero.Trim());
            if (detalle == null)
            {
                return Forbid();
            }

            var bytes = ComprobantePdfBuilder.GenerarPdf(detalle);
            return File(bytes, "application/pdf", $"Comprobante_{detalle.Numero}.pdf");
        }

        private async Task<Compra> ConstruirCompraComprobantesAsync(
            DateTime? desde, DateTime? hasta, string? tipo, string? seleccionadoNumero)
        {
            var userId = _userManager.GetUserId(User);
            bool esStaff = EsStaff();

            var reservas = esStaff
                ? await _mongo.Reservas.Find(Builders<Reserva>.Filter.Empty).ToListAsync()
                : await _mongo.Reservas.Find(r => r.usuarioId == userId).ToListAsync();

            var resIds = reservas.Select(r => r._id).ToList();
            var compras = resIds.Count > 0
                ? await _mongo.Compras.Find(Builders<Compra>.Filter.In(c => c.reservaId, resIds)).ToListAsync()
                : new List<Compra>();

            var catalogosTipo = await _mongo.Catalogos
                .Find(c => c.tipo == "TipoComprobante")
                .ToListAsync();

            string? errorFiltro = null;
            if (desde.HasValue && hasta.HasValue && hasta.Value.Date < desde.Value.Date)
            {
                errorFiltro = "La fecha 'Hasta' no puede ser anterior a 'Desde'.";
            }

            var items = new List<ComprobanteResumen>();
            foreach (var compra in compras)
            {
                var reserva = reservas.FirstOrDefault(r => r._id == compra.reservaId);
                if (reserva == null) continue;

                foreach (var cb in compra.comprobantes)
                {
                    if (!string.IsNullOrWhiteSpace(tipo) && tipo != "Todos" &&
                        !string.Equals(cb.tipo, tipo, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (errorFiltro == null)
                    {
                        if (desde.HasValue && cb.fechaEmision.Date < desde.Value.Date) continue;
                        if (hasta.HasValue && cb.fechaEmision.Date > hasta.Value.Date) continue;
                    }

                    var desc = catalogosTipo.FirstOrDefault(t => t.codigo == cb.tipo)?.descripcion ?? cb.tipo;
                    var netCred = Math.Round(compra.importe * 0.80m, 2);
                    items.Add(new ComprobanteResumen
                    {
                        CompraId = compra._id,
                        ReservaId = reserva._id,
                        CodigoReserva = reserva.CodigoTexto,
                        Numero = cb.numero,
                        Tipo = cb.tipo,
                        TipoDescripcion = desc,
                        FechaEmision = cb.fechaEmision,
                        FechaTexto = cb.fechaEmision.ToLocalTime().ToString("dd/MM/yyyy"),
                        FechaEmisionHoraTexto = cb.fechaEmision.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),
                        ImporteBase = compra.importe,
                        ImporteTexto = cb.tipo == "CONFIRMACION"
                            ? "—"
                            : cb.tipo == "NOTA_CREDITO"
                                ? $"$ {netCred:N2} USD (80%)"
                                : compra.ImporteTexto,
                        Estado = cb.estado
                    });
                }
            }

            items = items.OrderByDescending(i => i.FechaEmision).ToList();

            ComprobanteResumen? vistaPrevia = null;
            var numPreview = !string.IsNullOrWhiteSpace(seleccionadoNumero)
                ? seleccionadoNumero.Trim()
                : items.FirstOrDefault()?.Numero;

            if (!string.IsNullOrWhiteSpace(numPreview))
            {
                vistaPrevia = await ObtenerDetalleComprobanteAutorizadoAsync(numPreview);
            }

            var tiposLista = new List<SelectListItem> { new("Todos", "Todos") };
            tiposLista.AddRange(catalogosTipo.Select(c => new SelectListItem(c.descripcion, c.codigo)));

            return new Compra
            {
                FiltroDesde = desde,
                FiltroHasta = hasta,
                FiltroTipo = string.IsNullOrWhiteSpace(tipo) ? "Todos" : tipo,
                SeleccionadoNumero = numPreview,
                TiposComprobanteLista = tiposLista,
                ComprobantesListado = items,
                VistaPreviaComprobante = vistaPrevia,
                MensajeError = errorFiltro
            };
        }

        private async Task<ComprobanteResumen?> ObtenerDetalleComprobanteAutorizadoAsync(string numero)
        {
            var compra = await _mongo.Compras
                .Find(Builders<Compra>.Filter.ElemMatch(c => c.comprobantes, cb => cb.numero == numero))
                .FirstOrDefaultAsync();

            if (compra == null) return null;

            var reserva = await _mongo.Reservas.Find(r => r._id == compra.reservaId).FirstOrDefaultAsync();
            if (reserva == null) return null;

            var userId = _userManager.GetUserId(User);
            if (!EsStaff() && reserva.usuarioId != userId)
            {
                return null;
            }

            var cb = compra.comprobantes.First(x => x.numero == numero);
            var emisor = await _mongo.DatosEmisor.Find(Builders<DatosEmisor>.Filter.Empty).FirstOrDefaultAsync()
                ?? new DatosEmisor
                {
                    nombreComercial = "Aerolínea VIP — ALTÉVIA (Proyecto Académico)",
                    identificacion = "PENDIENTE DE DEFINICIÓN",
                    direccion = "Quito, Ecuador",
                    leyendaComprobante = "Comprobante académico de una operación simulada. No constituye factura tributaria ni documento autorizado."
                };

            var tipoDesc = (await _mongo.Catalogos
                .Find(c => c.tipo == "TipoComprobante" && c.codigo == cb.tipo)
                .FirstOrDefaultAsync())?.descripcion ?? cb.tipo;

            var asignaciones = await _mongo.Asignaciones.Find(a => a.reservaId == reserva._id).ToListAsync();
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

            var titularUser = await _userManager.FindByIdAsync(reserva.usuarioId);
            var pago = compra.UltimoPago;

            return new ComprobanteResumen
            {
                CompraId = compra._id,
                ReservaId = reserva._id,
                Emisor = emisor,
                Numero = cb.numero,
                Tipo = cb.tipo,
                TipoDescripcion = tipoDesc,
                Estado = cb.estado,
                FechaEmision = cb.fechaEmision,
                FechaTexto = cb.fechaEmision.ToLocalTime().ToString("dd/MM/yyyy"),
                FechaEmisionHoraTexto = cb.fechaEmision.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),
                CodigoReserva = reserva.CodigoTexto,
                ClienteNombre = titularUser?.UserName ?? reserva.usuarioId,
                PagoResumen = pago != null
                    ? $"{pago.marcaTarjeta} **** {pago.ultimosCuatroDigitos} · {pago.codigoOperacion}"
                    : "Pendiente",
                ImporteBase = compra.importe,
                ImporteTexto = cb.tipo == "NOTA_CREDITO"
                    ? $"$ {Math.Round(compra.importe * 0.80m, 2):N2} USD (80%)"
                    : compra.ImporteTexto,
                Lineas = asignaciones
            };
        }

        private bool EsStaff() =>
            User.IsInRole(RolesUsuarios.RolCounter) ||
            User.IsInRole(RolesUsuarios.RolAdministrador) ||
            User.IsInRole(RolesUsuarios.RolSuperUsuario);
    }
}
