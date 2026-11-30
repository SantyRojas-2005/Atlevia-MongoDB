using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    [Authorize(Policy = "SoloAdministrativos")]
    public class AeropuertosController : Controller
    {
        private readonly AerolineaMongoContext _mongo;

        public AeropuertosController(AerolineaMongoContext mongo)
        {
            _mongo = mongo;
        }

        // GET: Aeropuertos
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Index(string? mensajeExito = null, string? mensajeError = null)
        {
            var aeropuertos = await _mongo.Aeropuertos
                .Find(Builders<Aeropuerto>.Filter.Empty)
                .SortBy(a => a.idSql)
                .ToListAsync();

            var modelo = new Aeropuerto
            {
                ListadoAeropuertos = aeropuertos,
                MensajeExito = mensajeExito,
                MensajeError = mensajeError
            };
            return View(modelo);
        }

        // GET: Aeropuertos/Details/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var aeropuerto = await _mongo.Aeropuertos.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeropuerto == null) return NotFound();

            aeropuerto.ListadoRutasRelacionadas = await _mongo.Rutas
                .Find(r => r.origen.aeropuertoId == id || r.destino.aeropuertoId == id)
                .SortBy(r => r.idSql)
                .ToListAsync();

            return View(aeropuerto);
        }

        // GET: Aeropuertos/Create
        [HttpGet]
        [Authorize(Policy = "PermisoCreate")]
        public Task<IActionResult> Create()
        {
            return Task.FromResult<IActionResult>(View(new Aeropuerto { activo = true }));
        }

        // POST: Aeropuertos/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> Create([Bind("codigoIATA,nombre,localidad,activo")] Aeropuerto form)
        {
            var iata = (form.codigoIATA ?? string.Empty).Trim().ToUpperInvariant();
            form.codigoIATA = iata;
            form.nombre = (form.nombre ?? string.Empty).Trim();
            form.localidad = (form.localidad ?? string.Empty).Trim();

            if (!string.IsNullOrWhiteSpace(iata) &&
                await _mongo.Aeropuertos.Find(a => a.codigoIATA == iata).AnyAsync())
            {
                ModelState.AddModelError(nameof(Aeropuerto.codigoIATA), $"Ya existe un aeropuerto registrado con el código IATA {iata}.");
            }

            if (!ModelState.IsValid)
            {
                return View(form);
            }

            try
            {
                var nuevo = new Aeropuerto
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    idSql = await _mongo.ObtenerSiguienteIdSqlAsync(_mongo.Aeropuertos, a => a.idSql),
                    codigoIATA = form.codigoIATA,
                    nombre = form.nombre,
                    localidad = form.localidad,
                    activo = form.activo
                };

                await _mongo.Aeropuertos.InsertOneAsync(nuevo);
                return RedirectToAction(nameof(Index), new
                {
                    mensajeExito = $"Aeropuerto {nuevo.codigoIATA} ({nuevo.localidad}) creado correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                return View(form);
            }
        }

        // GET: Aeropuertos/Edit/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var aeropuerto = await _mongo.Aeropuertos.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeropuerto == null) return NotFound();

            return View(aeropuerto);
        }

        // POST: Aeropuertos/Edit/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> Edit(string id, [Bind("_id,codigoIATA,nombre,localidad,activo")] Aeropuerto form)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _) || id != form._id) return NotFound();

            var original = await _mongo.Aeropuertos.Find(a => a._id == id).FirstOrDefaultAsync();
            if (original == null) return NotFound();

            var iata = (form.codigoIATA ?? string.Empty).Trim().ToUpperInvariant();
            form.codigoIATA = iata;
            form.nombre = (form.nombre ?? string.Empty).Trim();
            form.localidad = (form.localidad ?? string.Empty).Trim();

            if (!string.IsNullOrWhiteSpace(iata) &&
                await _mongo.Aeropuertos.Find(a => a._id != id && a.codigoIATA == iata).AnyAsync())
            {
                ModelState.AddModelError(nameof(Aeropuerto.codigoIATA), $"Otro aeropuerto ya utiliza el código IATA {iata}.");
            }

            if (!ModelState.IsValid)
            {
                return View(form);
            }

            try
            {
                original.codigoIATA = form.codigoIATA;
                original.nombre = form.nombre;
                original.localidad = form.localidad;
                original.activo = form.activo;

                var resultado = await _mongo.Aeropuertos.ReplaceOneAsync(a => a._id == id, original);
                if (resultado.MatchedCount == 0) return NotFound();

                // Las rutas y los vuelos guardan una copia embebida (AeropuertoResumen): se mantiene sincronizada.
                await SincronizarCopiasEmbebidasAsync(original);

                return RedirectToAction(nameof(Index), new
                {
                    mensajeExito = $"Aeropuerto {original.codigoIATA} actualizado correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                return View(form);
            }
        }

        // GET: Aeropuertos/Delete/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var aeropuerto = await _mongo.Aeropuertos.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeropuerto == null) return NotFound();

            return View(aeropuerto);
        }

        // POST: Aeropuertos/Delete/{id}
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var aeropuerto = await _mongo.Aeropuertos.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeropuerto == null) return NotFound();

            var enRutas = await _mongo.Rutas.Find(r => r.origen.aeropuertoId == id || r.destino.aeropuertoId == id).AnyAsync();
            var enVuelos = await _mongo.Vuelos.Find(v => v.ruta.origen.aeropuertoId == id || v.ruta.destino.aeropuertoId == id).AnyAsync();
            if (enRutas || enVuelos)
            {
                ModelState.AddModelError(string.Empty, $"No se puede eliminar el aeropuerto {aeropuerto.codigoIATA} porque está referenciado en rutas o vuelos.");
                return View("Delete", aeropuerto);
            }

            try
            {
                await _mongo.Aeropuertos.DeleteOneAsync(a => a._id == id);
                return RedirectToAction(nameof(Index), new
                {
                    mensajeExito = $"Aeropuerto {aeropuerto.codigoIATA} eliminado correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                return View("Delete", aeropuerto);
            }
        }

        private async Task SincronizarCopiasEmbebidasAsync(Aeropuerto a)
        {
            var resumen = new AeropuertoResumen
            {
                aeropuertoId = a._id,
                codigoIATA = a.codigoIATA,
                nombre = a.nombre,
                localidad = a.localidad
            };

            await _mongo.Rutas.UpdateManyAsync(r => r.origen.aeropuertoId == a._id,
                Builders<Ruta>.Update.Set(r => r.origen, resumen));
            await _mongo.Rutas.UpdateManyAsync(r => r.destino.aeropuertoId == a._id,
                Builders<Ruta>.Update.Set(r => r.destino, resumen));
            await _mongo.Vuelos.UpdateManyAsync(v => v.ruta.origen.aeropuertoId == a._id,
                Builders<Vuelo>.Update.Set(v => v.ruta.origen, resumen));
            await _mongo.Vuelos.UpdateManyAsync(v => v.ruta.destino.aeropuertoId == a._id,
                Builders<Vuelo>.Update.Set(v => v.ruta.destino, resumen));
        }

        private static string MensajeMongo(MongoWriteException ex)
        {
            if (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
                return "MongoDB rechazó el aeropuerto: ya existe otro registro con el mismo código IATA o idSql.";
            if (ex.WriteError?.Code == 121)
                return "MongoDB rechazó el aeropuerto: el documento no cumple el esquema de validación ($jsonSchema).";
            return "Error al guardar en MongoDB: " + ex.Message;
        }
    }
}
