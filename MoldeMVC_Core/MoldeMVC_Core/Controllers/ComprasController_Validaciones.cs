using System.Globalization;
using System.Text.RegularExpressions;
using MoldeMVC_Core.Models;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    public partial class ComprasController
    {
        private async Task<Compra> ConstruirCompraParaPagoAsync(Reserva reserva)
        {
            var asignaciones = await _mongo.Asignaciones.Find(a => a.reservaId == reserva._id).ToListAsync();
            var compra = await _mongo.Compras.Find(c => c.reservaId == reserva._id).FirstOrDefaultAsync();
            var metodos = await _mongo.Catalogos.Find(c => c.tipo == "MetodoPago" && c.activo == true).SortBy(c => c.codigo).ToListAsync();
            var marcas = await _mongo.Catalogos.Find(c => c.tipo == "MarcaTarjeta" && c.activa == true).SortBy(c => c.codigo).ToListAsync();

            var vueloIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var pasIds = asignaciones.Select(a => a.pasajeroId).Distinct().ToList();

            var vuelos = vueloIds.Count > 0
                ? await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, vueloIds)).ToListAsync()
                : new List<Vuelo>();
            var pasajeros = pasIds.Count > 0
                ? await _mongo.Pasajeros.Find(Builders<Pasajero>.Filter.In(p => p._id, pasIds)).ToListAsync()
                : new List<Pasajero>();

            var vuelosOrdenados = vuelos.OrderBy(v => v.fechaOperacion).ThenBy(v => v.frecuencia.horaSalida).ToList();
            var primerVuelo = vuelosOrdenados.FirstOrDefault();
            var ultimoVuelo = vuelosOrdenados.LastOrDefault();

            var rutaResumen = vuelosOrdenados.Count > 1
                ? $"{primerVuelo!.ruta.origen.localidad} → {ultimoVuelo!.ruta.destino.localidad} ({vuelosOrdenados.Count} tramos)"
                : primerVuelo?.RutaLocalidadesTexto ?? "—";

            var horarioResumen = vuelosOrdenados.Count > 1
                ? $"{primerVuelo!.HoraSalidaCorta} – {ultimoVuelo!.HoraLlegadaCorta} ({vuelosOrdenados.Count} tramos)"
                : primerVuelo?.HorarioTexto ?? "—";

            var total = compra?.importe ?? asignaciones.Sum(a => a.importeTramo);
            var yaCerrada = reserva.estado != "PENDIENTE" || compra?.estado == "PAGADA";

            var modelo = compra ?? new Compra
            {
                reservaId = reserva._id,
                moneda = "USD",
                estado = "PENDIENTE"
            };

            modelo.importe = total;
            modelo.ReservaAsociada = reserva;
            modelo.RutaResumen = rutaResumen;
            modelo.FechaViajeTexto = primerVuelo?.FechaTexto ?? "—";
            modelo.HorarioTexto = horarioResumen;
            modelo.CantidadPasajeros = pasajeros.Count;
            modelo.NombresPasajeros = string.Join(", ", pasajeros.Select(p => p.NombreCompleto));
            modelo.AsientosTexto = string.Join(", ", asignaciones.Select(a => a.CodigoAsiento).Distinct());
            modelo.YaPagadaOCancelada = yaCerrada;
            modelo.MensajeInfo = yaCerrada
                ? $"Esta reserva se encuentra en estado {reserva.estado} y no requiere nuevo pago."
                : "Simulación académica: no se realizan cobros reales. Use una tarjeta válida (terminada en 0000 simula rechazo).";
            modelo.MetodosPago = metodos;
            modelo.MarcasTarjeta = marcas;

            return modelo;
        }

        private void ValidarDatosPagoEnServidor(
            Compra form,
            string numeroLimpio,
            List<Catalogo> metodos,
            List<Catalogo> marcas)
        {
            if (!metodos.Any(m => m.codigo == form.MetodoPagoCodigo))
            {
                ModelState.AddModelError(nameof(form.MetodoPagoCodigo), "Seleccione un método de pago válido.");
            }

            var marca = marcas.FirstOrDefault(m => m.codigo == form.MarcaTarjetaCodigo);
            if (marca == null)
            {
                ModelState.AddModelError(nameof(form.MarcaTarjetaCodigo), "Seleccione una marca de tarjeta válida.");
            }
            else
            {
                int longEsperada = marca.longitudNumero ?? 16;
                if (numeroLimpio.Length != longEsperada)
                {
                    ModelState.AddModelError(nameof(form.NumeroTarjeta),
                        $"El número de tarjeta debe tener {longEsperada} dígitos para {marca.descripcion}.");
                }

                int cvvEsperado = marca.longitudCodigoSeguridad ?? 3;
                var cvvLimpio = (form.CodigoSeguridad ?? string.Empty).Trim();
                if (!Regex.IsMatch(cvvLimpio, @"^\d+$") || cvvLimpio.Length != cvvEsperado)
                {
                    ModelState.AddModelError(nameof(form.CodigoSeguridad),
                        $"El código de seguridad debe tener {cvvEsperado} dígitos para {marca.descripcion}.");
                }
            }

            if (DateTime.TryParseExact("01/" + (form.Vencimiento ?? string.Empty).Trim(),
                    "dd/MM/yy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fechaVenc))
            {
                var finMes = new DateTime(fechaVenc.Year, fechaVenc.Month, DateTime.DaysInMonth(fechaVenc.Year, fechaVenc.Month));
                if (finMes < DateTime.Today)
                {
                    ModelState.AddModelError(nameof(form.Vencimiento), "La tarjeta ingresada se encuentra vencida.");
                }
            }
            else
            {
                ModelState.AddModelError(nameof(form.Vencimiento), "Ingrese un vencimiento válido en formato MM/AA.");
            }
        }

        private async Task<Compra> ConstruirCompraConfirmacionAsync(Reserva reserva)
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

            var ultimoPago = compra?.UltimoPago;
            var total = compra?.importe ?? asignaciones.Sum(a => a.importeTramo);
            bool cancelada = reserva.estado == "CANCELADA" || compra?.estado == "ANULADA";
            bool expirada = !cancelada && reserva.estado == "EXPIRADA";
            bool pagada = !cancelada && !expirada && compra?.estado == "PAGADA";
            bool rechazado = !cancelada && !expirada && !pagada && ultimoPago?.estado == "RECHAZADO";
            bool tieneComprobantes = compra != null && compra.comprobantes.Count > 0;

            string msg;
            string tipoAlerta;

            if (cancelada)
            {
                msg = tieneComprobantes
                    ? $"La reserva {reserva.CodigoTexto} fue cancelada y su compra quedó anulada. Puede consultar la nota de crédito académica en Comprobantes."
                    : $"La reserva {reserva.CodigoTexto} fue cancelada. Los asientos fueron liberados y no admite pagos.";
                tipoAlerta = "secondary";
            }
            else if (expirada)
            {
                msg = $"La reserva {reserva.CodigoTexto} expiró por falta de pago dentro del plazo de 2 horas. Los asientos fueron liberados y no admite pagos.";
                tipoAlerta = "warning";
            }
            else if (pagada)
            {
                msg = $"Compra {reserva.CodigoTexto} pagada. Pago simulado aprobado {ultimoPago?.codigoOperacion}.";
                tipoAlerta = "success";
            }
            else if (rechazado)
            {
                msg = $"El pago simulado fue rechazado ({ultimoPago?.codigoOperacion}). La reserva {reserva.CodigoTexto} sigue pendiente de pago.";
                tipoAlerta = "danger";
            }
            else
            {
                msg = $"Reserva {reserva.CodigoTexto} registrada en estado {reserva.estado}. La compra continúa pendiente de pago.";
                tipoAlerta = "info";
            }

            var estadoCompraFallback = cancelada ? "ANULADA" : expirada ? "EXPIRADA" : "PENDIENTE";
            var modelo = compra ?? new Compra
            {
                reservaId = reserva._id,
                moneda = "USD",
                estado = estadoCompraFallback
            };
            if (expirada && modelo.estado == "PENDIENTE")
            {
                modelo.estado = "EXPIRADA";
            }
            else if (cancelada && modelo.estado == "PENDIENTE")
            {
                modelo.estado = "ANULADA";
            }

            modelo.importe = total;
            modelo.ReservaAsociada = reserva;
            modelo.AsignacionesDetalle = asignaciones;
            modelo.EsCompraPagada = pagada;
            modelo.EsPagoRechazado = rechazado;
            modelo.MensajePrincipal = msg;
            modelo.TipoAlerta = tipoAlerta;

            return modelo;
        }
    }
}
