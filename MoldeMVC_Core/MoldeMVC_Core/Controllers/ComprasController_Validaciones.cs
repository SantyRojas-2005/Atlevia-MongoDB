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
            bool pagada = compra?.estado == "PAGADA";
            bool rechazado = !pagada && ultimoPago?.estado == "RECHAZADO";

            string msg = pagada
                ? $"Compra {reserva.CodigoTexto} pagada. Pago simulado aprobado {ultimoPago?.codigoOperacion}."
                : rechazado
                    ? $"El pago simulado fue rechazado ({ultimoPago?.codigoOperacion}). La reserva {reserva.CodigoTexto} sigue pendiente."
                    : $"Reserva {reserva.CodigoTexto} registrada en estado {reserva.estado}. La compra continúa pendiente de pago.";

            var modelo = compra ?? new Compra
            {
                reservaId = reserva._id,
                moneda = "USD",
                estado = "PENDIENTE"
            };

            modelo.importe = total;
            modelo.ReservaAsociada = reserva;
            modelo.AsignacionesDetalle = asignaciones;
            modelo.EsCompraPagada = pagada;
            modelo.EsPagoRechazado = rechazado;
            modelo.MensajePrincipal = msg;
            modelo.TipoAlerta = pagada ? "success" : rechazado ? "danger" : "info";

            return modelo;
        }
    }
}
