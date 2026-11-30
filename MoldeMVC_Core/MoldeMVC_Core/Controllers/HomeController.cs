using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly AerolineaMongoContext _mongo;

        public HomeController(ILogger<HomeController> logger, AerolineaMongoContext mongo)
        {
            _logger = logger;
            _mongo = mongo;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var aeropuertos = await _mongo.Aeropuertos
                .Find(a => a.activo)
                .SortBy(a => a.idSql)
                .ToListAsync();

            var rutas = await _mongo.Rutas
                .Find(r => r.activa)
                .SortBy(r => r.idSql)
                .ToListAsync();

            var origenDefault = aeropuertos.FirstOrDefault(a => a.codigoIATA == "UIO")?.codigoIATA
                ?? aeropuertos.FirstOrDefault()?.codigoIATA
                ?? "UIO";

            var destinosDesdeOrigen = ObtenerDestinosDesde(origenDefault, aeropuertos, rutas);

            var modelo = new Vuelo
            {
                OrigenBusqueda = origenDefault,
                DestinoBusqueda = destinosDesdeOrigen.FirstOrDefault()?.Value ?? string.Empty,
                FechaBusqueda = DateTime.Today,
                CantidadPasajeros = 1,
                AeropuertosOrigen = aeropuertos
                    .Select(a => new SelectListItem { Value = a.codigoIATA, Text = $"{a.localidad} ({a.codigoIATA})" })
                    .ToList(),
                AeropuertosDestino = destinosDesdeOrigen,
                DestinosResumen = ConstruirResumenDestinos(rutas)
            };

            return View(modelo);
        }

        [HttpGet]
        public async Task<IActionResult> DestinosPorOrigen(string origen)
        {
            if (string.IsNullOrWhiteSpace(origen))
            {
                return Json(Array.Empty<object>());
            }

            var aeropuertos = await _mongo.Aeropuertos.Find(a => a.activo).ToListAsync();
            var rutas = await _mongo.Rutas.Find(r => r.activa).ToListAsync();
            var items = ObtenerDestinosDesde(origen.Trim().ToUpperInvariant(), aeropuertos, rutas);

            return Json(items.Select(x => new { value = x.Value, text = x.Text }));
        }

        [HttpGet]
        public async Task<IActionResult> Privacy()
        {
            await Task.CompletedTask;
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> Error()
        {
            await Task.CompletedTask;
            return View(new ErrorAplicacion { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        private static List<SelectListItem> ObtenerDestinosDesde(
            string origenIata,
            List<Aeropuerto> aeropuertos,
            List<Ruta> rutas)
        {
            var destinosIata = rutas
                .Where(r => r.origen.codigoIATA == origenIata)
                .Select(r => r.destino.codigoIATA)
                .Distinct()
                .ToHashSet();

            // DP-09: No se comercializan tramos fragmentados GYE <-> GPS por separado; solo bloque integral UIO <-> GPS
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

        private static List<DestinoResumen> ConstruirResumenDestinos(List<Ruta> rutas)
        {
            var lista = new List<DestinoResumen>();

            var rutaGye = rutas.FirstOrDefault(r => r.origen.codigoIATA == "UIO" && r.destino.codigoIATA == "GYE");
            if (rutaGye != null)
            {
                lista.Add(new DestinoResumen
                {
                    CodigoIATA = "GYE",
                    Titulo = "Guayaquil",
                    Subtitulo = "Quito (UIO) → Guayaquil (GYE)",
                    DiasOperacion = "Martes, jueves y sábado",
                    TarifaTexto = rutaGye.PrecioTexto + " USD"
                });
            }

            var rutaMec = rutas.FirstOrDefault(r => r.origen.codigoIATA == "UIO" && r.destino.codigoIATA == "MEC");
            if (rutaMec != null)
            {
                lista.Add(new DestinoResumen
                {
                    CodigoIATA = "MEC",
                    Titulo = "Manta",
                    Subtitulo = "Quito (UIO) → Manta (MEC)",
                    DiasOperacion = "Lunes, miércoles y viernes",
                    TarifaTexto = rutaMec.PrecioTexto + " USD"
                });
            }

            var rutaGps = rutas.FirstOrDefault(r => r.origen.codigoIATA == "GYE" && r.destino.codigoIATA == "GPS");
            if (rutaGps != null)
            {
                var tarifaEscala = (rutaGye?.tarifaReferencial ?? 450m) + rutaGps.tarifaReferencial;
                lista.Add(new DestinoResumen
                {
                    CodigoIATA = "GPS",
                    Titulo = "Galápagos (escala en Guayaquil)",
                    Subtitulo = "Quito (UIO) → GYE → Galápagos (GPS)",
                    DiasOperacion = "Domingo",
                    TarifaTexto = $"$ {tarifaEscala:N2} USD"
                });
            }

            return lista;
        }
    }
}
