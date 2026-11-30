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
    public partial class ComprasController : Controller
    {
        private readonly AerolineaMongoContext _mongo;
        private readonly UserManager<IdentityUser> _userManager;

        public ComprasController(AerolineaMongoContext mongo, UserManager<IdentityUser> userManager)
        {
            _mongo = mongo;
            _userManager = userManager;
        }

        // Proceso de compra y pago simulado
        [HttpGet]
        public async Task<IActionResult> Pagar(string id)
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
            if (!EsPersonalAutorizado() && reserva.usuarioId != userId)
            {
                return Forbid();
            }

            var compraModelo = await ConstruirCompraParaPagoAsync(reserva);
            return View(compraModelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Pagar(string id, Compra form)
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
            if (!EsPersonalAutorizado() && reserva.usuarioId != userId)
            {
                return Forbid();
            }

            var compraExistente = await _mongo.Compras.Find(c => c.reservaId == id).FirstOrDefaultAsync();
            if (reserva.estado != "PENDIENTE" || compraExistente?.estado == "PAGADA")
            {
                return RedirectToAction(nameof(Confirmacion), new { id });
            }

            var metodos = await _mongo.Catalogos.Find(c => c.tipo == "MetodoPago" && c.activo == true).ToListAsync();
            var marcas = await _mongo.Catalogos.Find(c => c.tipo == "MarcaTarjeta" && c.activa == true).ToListAsync();

            var numeroLimpio = new string((form.NumeroTarjeta ?? string.Empty).Where(char.IsDigit).ToArray());
            ValidarDatosPagoEnServidor(form, numeroLimpio, metodos, marcas);

            if (!ModelState.IsValid)
            {
                var compraErr = await ConstruirCompraParaPagoAsync(reserva);
                compraErr.MetodoPagoCodigo = form.MetodoPagoCodigo;
                compraErr.MarcaTarjetaCodigo = form.MarcaTarjetaCodigo;
                compraErr.NombreTitular = form.NombreTitular;
                compraErr.Vencimiento = form.Vencimiento;
                // Por seguridad se limpian número de tarjeta y CVV al re-renderizar
                compraErr.NumeroTarjeta = string.Empty;
                compraErr.CodigoSeguridad = string.Empty;
                compraErr.MensajeError = "Revise los datos de la tarjeta antes de procesar el pago simulado.";
                return View(compraErr);
            }

            var asignaciones = await _mongo.Asignaciones.Find(a => a.reservaId == id).ToListAsync();
            if (asignaciones.Count == 0)
            {
                return RedirectToAction("MisReservas", "Reservas");
            }

            // Importe SIEMPRE recalculado en el servidor
            var importeReal = asignaciones.Sum(a => a.importeTramo);
            var ultimosCuatro = numeroLimpio.Length >= 4 ? numeroLimpio[^4..] : "0000";

            // Regla de simulación académica documentada: terminación 0000 -> RECHAZADO; cualquier otra tarjeta válida -> APROBADO
            bool pagoAprobado = ultimosCuatro != "0000";

            var todasCompras = await _mongo.Compras.Find(Builders<Compra>.Filter.Empty).ToListAsync();
            var maxPagoId = todasCompras.SelectMany(c => c.pagos).Select(p => p.idSql).DefaultIfEmpty(0).Max();
            var maxCompId = todasCompras.SelectMany(c => c.comprobantes).Select(cb => cb.idSql).DefaultIfEmpty(0).Max();

            if (compraExistente == null)
            {
                var siguienteCompraId = await _mongo.ObtenerSiguienteIdSqlAsync(_mongo.Compras, c => c.idSql);
                compraExistente = new Compra
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    idSql = siguienteCompraId,
                    reservaId = reserva._id,
                    fechaCompra = DateTime.UtcNow,
                    importe = importeReal,
                    moneda = "USD",
                    estado = "PENDIENTE",
                    claveIdempotencia = Guid.NewGuid().ToString(),
                    pagos = new List<PagoCompra>(),
                    comprobantes = new List<ComprobanteCompra>()
                };
                await _mongo.Compras.InsertOneAsync(compraExistente);
            }

            // Prevenir doble pago aprobado (RF-034)
            if (compraExistente.pagos.Any(p => p.estado == "APROBADO"))
            {
                return RedirectToAction(nameof(Confirmacion), new { id });
            }

            int intento = compraExistente.pagos.Count + 1;
            var nuevoPago = new PagoCompra
            {
                idSql = maxPagoId + 1,
                fechaPago = DateTime.UtcNow,
                importe = importeReal,
                estado = pagoAprobado ? "APROBADO" : "RECHAZADO",
                metodoPago = form.MetodoPagoCodigo,
                marcaTarjeta = form.MarcaTarjetaCodigo,
                ultimosCuatroDigitos = ultimosCuatro,
                nombreTitular = form.NombreTitular.Trim().ToUpperInvariant(),
                codigoOperacion = $"SIM-{reserva.CodigoTexto}-{intento:D2}",
                esSimulado = true,
                mensajeResultado = pagoAprobado
                    ? "Pago simulado aprobado (operación académica)."
                    : "Pago simulado rechazado (tarjeta de prueba terminada en 0000)."
            };

            compraExistente.pagos.Add(nuevoPago);

            if (pagoAprobado)
            {
                compraExistente.estado = "PAGADA";
                var numConf = todasCompras.SelectMany(c => c.comprobantes).Count(cb => cb.tipo == "CONFIRMACION") + 1;
                var numFact = todasCompras.SelectMany(c => c.comprobantes).Count(cb => cb.tipo == "FACTURA") + 1;

                compraExistente.comprobantes.Add(new ComprobanteCompra
                {
                    idSql = maxCompId + 1,
                    tipo = "CONFIRMACION",
                    numero = $"CNF-{numConf:D6}",
                    fechaEmision = DateTime.UtcNow,
                    estado = "EMITIDO"
                });
                compraExistente.comprobantes.Add(new ComprobanteCompra
                {
                    idSql = maxCompId + 2,
                    tipo = "FACTURA",
                    numero = $"ACAD-{numFact:D6}",
                    fechaEmision = DateTime.UtcNow,
                    estado = "EMITIDO"
                });

                await _mongo.Compras.ReplaceOneAsync(c => c._id == compraExistente._id, compraExistente);

                // Solo tras pago aprobado la reserva y sus asientos pasan a CONFIRMADA (rojos)
                await _mongo.Reservas.UpdateOneAsync(
                    r => r._id == reserva._id,
                    Builders<Reserva>.Update
                        .Set(r => r.estado, "CONFIRMADA")
                        .Set(r => r.fechaExpiracion, null));

                await _mongo.Asignaciones.UpdateManyAsync(
                    a => a.reservaId == reserva._id && a.estado == "PENDIENTE",
                    Builders<Asignacion>.Update.Set(a => a.estado, "CONFIRMADA"));
            }
            else
            {
                compraExistente.estado = "PENDIENTE";
                await _mongo.Compras.ReplaceOneAsync(c => c._id == compraExistente._id, compraExistente);
            }

            return RedirectToAction(nameof(Confirmacion), new { id = reserva._id });
        }

        // Confirmación de compra o reserva
        [HttpGet]
        public async Task<IActionResult> Confirmacion(string id)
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
            if (!EsPersonalAutorizado() && reserva.usuarioId != userId)
            {
                return Forbid();
            }

            var compraModelo = await ConstruirCompraConfirmacionAsync(reserva);
            return View(compraModelo);
        }

        private bool EsPersonalAutorizado() =>
            User.IsInRole(RolesUsuarios.RolCounter) ||
            User.IsInRole(RolesUsuarios.RolAdministrador) ||
            User.IsInRole(RolesUsuarios.RolSuperUsuario);
    }
}
