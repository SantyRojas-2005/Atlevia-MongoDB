using Microsoft.AspNetCore.Authorization;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MoldeMVC_Core.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    public partial class AdminController
    {
        // Consultas y reportes administrativos
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Reportes(
            string tipoConsulta = "ocupacion",
            DateTime? fechaDesde = null,
            DateTime? fechaHasta = null,
            string? rutaId = null,
            string? aeronaveId = null,
            string estado = "Todos")
        {
            var modelo = await ConstruirDatosEmisorReportesAsync(tipoConsulta, fechaDesde, fechaHasta, rutaId, aeronaveId, estado);
            return View(modelo);
        }

        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> ExportarReporteCsv(
            string tipoConsulta = "ocupacion",
            DateTime? fechaDesde = null,
            DateTime? fechaHasta = null,
            string? rutaId = null,
            string? aeronaveId = null,
            string estado = "Todos")
        {
            var modelo = await ConstruirDatosEmisorReportesAsync(tipoConsulta, fechaDesde, fechaHasta, rutaId, aeronaveId, estado);
            var sb = new StringBuilder();

            if (modelo.TipoConsulta == "ocupacion")
            {
                sb.AppendLine("Vuelo,Fecha,Ruta,Aeronave,Capacidad,Ocupados,Disponibles,Estado");
                foreach (var v in modelo.VuelosReporte)
                {
                    var aero = v.aeronave?.matricula ?? "Sin asignar";
                    sb.AppendLine($"\"{v.CodigoVuelo}\",\"{v.FechaTexto}\",\"{v.RutaTexto}\",\"{aero}\",{v.Capacidad ?? 0},{v.AsientosOcupados},{v.AsientosDisponibles ?? 0},\"{v.estado}\"");
                }
            }
            else if (modelo.TipoConsulta == "reservas")
            {
                sb.AppendLine("Reserva,Fecha,Ruta,Pasajeros,EstadoReserva,EstadoCompra,Importe");
                foreach (var r in modelo.ReservasReporte)
                {
                    sb.AppendLine($"\"{r.CodigoTexto}\",\"{r.FechaTexto}\",\"{r.RutaResumen}\",{r.CantidadPasajeros},\"{r.estado}\",\"{r.EstadoCompra}\",\"{r.TotalTexto}\"");
                }
            }
            else
            {
                sb.AppendLine("Reserva,FechaCompra,EstadoCompra,EstadoPago,MetodoMarca,CodigoOperacion,Importe");
                foreach (var c in modelo.ComprasReporte)
                {
                    var pago = c.UltimoPago;
                    var estadoPago = pago?.estado ?? "SIN_INTENTO";
                    var metodoMarca = pago != null ? $"{pago.metodoPago} · {pago.marcaTarjeta} **** {pago.ultimosCuatroDigitos}" : "—";
                    var codOp = pago?.codigoOperacion ?? "—";
                    sb.AppendLine($"\"{c.CodigoReservaTexto}\",\"{c.FechaTexto}\",\"{c.estado}\",\"{estadoPago}\",\"{metodoMarca}\",\"{codOp}\",{c.importe.ToString("F2", CultureInfo.InvariantCulture)}");
                }
            }

            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return File(bytes, "text/csv", $"Reporte_{modelo.TipoConsulta}_{DateTime.Now:yyyyMMdd_HHmm}.csv");
        }

        private async Task<DatosEmisor> ConstruirDatosEmisorReportesAsync(
            string tipoConsulta, DateTime? fechaDesde, DateTime? fechaHasta,
            string? rutaId, string? aeronaveId, string estado)
        {
            var desde = (fechaDesde ?? DateTime.Today.AddDays(-60)).Date;
            var hasta = (fechaHasta ?? DateTime.Today.AddDays(30)).Date;
            string? error = null;

            if (hasta < desde || (hasta - desde).TotalDays > 366)
            {
                error = "El rango de fechas debe ser válido y no superior a 366 días.";
            }

            var emisor = await _mongo.DatosEmisor.Find(Builders<DatosEmisor>.Filter.Empty).FirstOrDefaultAsync()
                ?? new DatosEmisor
                {
                    nombreComercial = "Aerolínea VIP — ALTÉVIA",
                    identificacion = "PENDIENTE DE DEFINICIÓN",
                    direccion = "Quito, Ecuador"
                };

            var rutas = await _mongo.Rutas.Find(Builders<Ruta>.Filter.Empty).SortBy(r => r.idSql).ToListAsync();
            var aeronaves = await _mongo.Aeronaves.Find(Builders<Aeronave>.Filter.Empty).SortBy(a => a.matricula).ToListAsync();

            emisor.TipoConsulta = string.IsNullOrWhiteSpace(tipoConsulta) ? "ocupacion" : tipoConsulta.ToLowerInvariant();
            emisor.FiltroFechaDesde = desde;
            emisor.FiltroFechaHasta = hasta;
            emisor.FiltroRutaId = rutaId ?? string.Empty;
            emisor.FiltroAeronaveId = aeronaveId ?? string.Empty;
            emisor.FiltroEstado = string.IsNullOrWhiteSpace(estado) ? "Todos" : estado;
            emisor.FechaCorteTexto = DateTime.Now.ToString("dd/MM/yyyy HH:mm");
            emisor.MensajeError = error;
            emisor.TiposConsultaLista = new List<SelectListItem>
            {
                new("Ocupación por vuelo", "ocupacion"),
                new("Reservas por estado", "reservas"),
                new("Compras y pagos simulados", "compras")
            };
            emisor.RutasLista = new List<SelectListItem> { new("Todas", "") }
                .Concat(rutas.Select(r => new SelectListItem($"{r.origen.codigoIATA} → {r.destino.codigoIATA}", r._id)))
                .ToList();
            emisor.AeronavesLista = new List<SelectListItem> { new("Todas", "") }
                .Concat(aeronaves.Select(a => new SelectListItem(a.matricula, a._id)))
                .ToList();
            emisor.EstadosLista = new List<SelectListItem>
            {
                new("Todos", "Todos"),
                new("PROGRAMADO", "PROGRAMADO"),
                new("CONFIRMADO", "CONFIRMADO"),
                new("COMPLETADO", "COMPLETADO"),
                new("CANCELADO", "CANCELADO"),
                new("PENDIENTE", "PENDIENTE"),
                new("CONFIRMADA", "CONFIRMADA"),
                new("PAGADA", "PAGADA"),
                new("ANULADA", "ANULADA")
            };

            if (error != null) return emisor;

            var desdeUtc = DateTime.SpecifyKind(desde, DateTimeKind.Utc);
            var hastaUtc = DateTime.SpecifyKind(hasta.AddDays(1), DateTimeKind.Utc);

            if (emisor.TipoConsulta == "ocupacion")
            {
                var vuelos = await _mongo.Vuelos
                    .Find(v => v.fechaOperacion >= desdeUtc && v.fechaOperacion < hastaUtc)
                    .SortBy(v => v.fechaOperacion)
                    .ToListAsync();

                if (!string.IsNullOrWhiteSpace(rutaId) && ObjectId.TryParse(rutaId, out _))
                    vuelos = vuelos.Where(v => v.ruta.rutaId == rutaId).ToList();
                if (!string.IsNullOrWhiteSpace(aeronaveId) && ObjectId.TryParse(aeronaveId, out _))
                    vuelos = vuelos.Where(v => v.aeronave?.aeronaveId == aeronaveId).ToList();
                if (emisor.FiltroEstado != "Todos")
                    vuelos = vuelos.Where(v => v.estado == emisor.FiltroEstado).ToList();

                var asig = await _mongo.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.Empty);
                Vuelo.CalcularOcupacion(vuelos, asig);

                emisor.VuelosReporte = vuelos;
            }
            else if (emisor.TipoConsulta == "reservas")
            {
                var reservas = await _mongo.Reservas
                    .Find(r => r.fechaCreacion >= desdeUtc && r.fechaCreacion < hastaUtc)
                    .SortByDescending(r => r.fechaCreacion)
                    .ToListAsync();
                if (emisor.FiltroEstado != "Todos")
                    reservas = reservas.Where(r => r.estado == emisor.FiltroEstado).ToList();

                var asignaciones = await _mongo.Asignaciones.Find(Builders<Asignacion>.Filter.Empty).ToListAsync();
                var compras = await _mongo.Compras.Find(Builders<Compra>.Filter.Empty).ToListAsync();
                var vuelos = await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.Empty).ToListAsync();

                decimal total = 0;
                foreach (var r in reservas)
                {
                    var asigRes = asignaciones.Where(a => a.reservaId == r._id).ToList();
                    var compRes = compras.FirstOrDefault(c => c.reservaId == r._id);
                    var vRes = asigRes.Select(a => vuelos.FirstOrDefault(v => v._id == a.vueloId)).Where(v => v != null).Cast<Vuelo>().ToList();
                    var imp = compRes?.importe ?? asigRes.Sum(a => a.importeTramo);
                    total += imp;

                    r.RutaResumen = vRes.Count > 1
                        ? $"{vRes.First().ruta.origen.codigoIATA} → {vRes.Last().ruta.destino.codigoIATA} (escala)"
                        : vRes.FirstOrDefault()?.RutaTexto ?? "—";
                    r.CantidadPasajeros = asigRes.Select(a => a.pasajeroId).Distinct().Count();
                    r.CompraAsociada = compRes;
                    r.TotalEstimado = imp;
                    r.TotalTexto = $"$ {imp:N2} USD";
                    emisor.ReservasReporte.Add(r);
                }
                emisor.TotalGeneralTexto = $"$ {total:N2} USD";
            }
            else
            {
                var compras = await _mongo.Compras
                    .Find(c => c.fechaCompra >= desdeUtc && c.fechaCompra < hastaUtc)
                    .SortByDescending(c => c.fechaCompra)
                    .ToListAsync();
                if (emisor.FiltroEstado != "Todos")
                    compras = compras.Where(c => c.estado == emisor.FiltroEstado).ToList();

                var reservas = await _mongo.Reservas.Find(Builders<Reserva>.Filter.Empty).ToListAsync();
                decimal totalPagado = 0;

                foreach (var c in compras)
                {
                    c.ReservaAsociada = reservas.FirstOrDefault(r => r._id == c.reservaId);
                    if (c.estado == "PAGADA") totalPagado += c.importe;
                    emisor.ComprasReporte.Add(c);
                }
                emisor.TotalGeneralTexto = $"$ {totalPagado:N2} USD (pagadas)";
            }

            return emisor;
        }
    }
}
