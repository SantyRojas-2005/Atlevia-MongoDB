using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    [Authorize(Policy = "SoloAdministrativos")]
    public class RutasController : Controller
    {
        private readonly AerolineaMongoContext _mongo;

        public RutasController(AerolineaMongoContext mongo)
        {
            _mongo = mongo;
        }

        // GET: Rutas
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Index(string? mensajeExito = null, string? mensajeError = null)
        {
            var rutas = await _mongo.Rutas
                .Find(Builders<Ruta>.Filter.Empty)
                .SortBy(r => r.idSql)
                .ToListAsync();

            var modelo = new Ruta
            {
                ListadoRutas = rutas,
                MensajeExito = mensajeExito,
                MensajeError = mensajeError
            };
            return View(modelo);
        }

        // GET: Rutas/Details/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var ruta = await _mongo.Rutas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (ruta == null) return NotFound();

            ruta.VuelosAsociadosCount = (int)await _mongo.Vuelos.CountDocumentsAsync(v => v.ruta.rutaId == id);
            return View(ruta);
        }

        // GET: Rutas/Create
        [HttpGet]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> Create()
        {
            var form = new Ruta { activa = true, tarifaReferencial = 450m };
            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Rutas/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> Create([Bind("OrigenIdSeleccionado,DestinoIdSeleccionado,tarifaReferencial,activa")] Ruta form)
        {
            Aeropuerto? origen = null;
            Aeropuerto? destino = null;

            if (!ObjectId.TryParse(form.OrigenIdSeleccionado, out _))
            {
                ModelState.AddModelError(nameof(Ruta.OrigenIdSeleccionado), "Seleccione un aeropuerto de origen válido.");
            }
            else
            {
                origen = await _mongo.Aeropuertos.Find(a => a._id == form.OrigenIdSeleccionado).FirstOrDefaultAsync();
                if (origen == null) ModelState.AddModelError(nameof(Ruta.OrigenIdSeleccionado), "El aeropuerto de origen no existe.");
            }

            if (!ObjectId.TryParse(form.DestinoIdSeleccionado, out _))
            {
                ModelState.AddModelError(nameof(Ruta.DestinoIdSeleccionado), "Seleccione un aeropuerto de destino válido.");
            }
            else
            {
                destino = await _mongo.Aeropuertos.Find(a => a._id == form.DestinoIdSeleccionado).FirstOrDefaultAsync();
                if (destino == null) ModelState.AddModelError(nameof(Ruta.DestinoIdSeleccionado), "El aeropuerto de destino no existe.");
            }

            if (origen != null && destino != null)
            {
                if (origen._id == destino._id)
                {
                    ModelState.AddModelError(nameof(Ruta.DestinoIdSeleccionado), "El aeropuerto de origen y destino no pueden ser iguales.");
                }
                else if (await _mongo.Rutas.Find(r => r.origen.aeropuertoId == origen._id && r.destino.aeropuertoId == destino._id).AnyAsync())
                {
                    ModelState.AddModelError(string.Empty, $"Ya existe una ruta registrada para {origen.codigoIATA} → {destino.codigoIATA}.");
                }
            }

            if (!ModelState.IsValid || origen == null || destino == null)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                var nueva = new Ruta
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    idSql = await _mongo.ObtenerSiguienteIdSqlAsync(_mongo.Rutas, r => r.idSql),
                    origen = new AeropuertoResumen
                    {
                        aeropuertoId = origen._id,
                        codigoIATA = origen.codigoIATA,
                        nombre = origen.nombre,
                        localidad = origen.localidad
                    },
                    destino = new AeropuertoResumen
                    {
                        aeropuertoId = destino._id,
                        codigoIATA = destino.codigoIATA,
                        nombre = destino.nombre,
                        localidad = destino.localidad
                    },
                    tarifaReferencial = form.tarifaReferencial,
                    activa = form.activa,
                    frecuencias = new List<FrecuenciaRuta>()
                };

                await _mongo.Rutas.InsertOneAsync(nueva);
                return RedirectToAction(nameof(Index), new
                {
                    mensajeExito = $"Ruta {nueva.RutaTexto} registrada correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Rutas/Edit/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var ruta = await _mongo.Rutas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (ruta == null) return NotFound();

            ruta.OrigenIdSeleccionado = ruta.origen?.aeropuertoId ?? string.Empty;
            ruta.DestinoIdSeleccionado = ruta.destino?.aeropuertoId ?? string.Empty;
            await CargarListasAsync(ruta);
            return View(ruta);
        }

        // POST: Rutas/Edit/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> Edit(string id, [Bind("_id,OrigenIdSeleccionado,DestinoIdSeleccionado,tarifaReferencial,activa")] Ruta form)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _) || id != form._id) return NotFound();

            var original = await _mongo.Rutas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (original == null) return NotFound();

            Aeropuerto? origen = null;
            Aeropuerto? destino = null;

            if (!ObjectId.TryParse(form.OrigenIdSeleccionado, out _))
            {
                ModelState.AddModelError(nameof(Ruta.OrigenIdSeleccionado), "Seleccione un aeropuerto de origen válido.");
            }
            else
            {
                origen = await _mongo.Aeropuertos.Find(a => a._id == form.OrigenIdSeleccionado).FirstOrDefaultAsync();
                if (origen == null) ModelState.AddModelError(nameof(Ruta.OrigenIdSeleccionado), "El aeropuerto de origen no existe.");
            }

            if (!ObjectId.TryParse(form.DestinoIdSeleccionado, out _))
            {
                ModelState.AddModelError(nameof(Ruta.DestinoIdSeleccionado), "Seleccione un aeropuerto de destino válido.");
            }
            else
            {
                destino = await _mongo.Aeropuertos.Find(a => a._id == form.DestinoIdSeleccionado).FirstOrDefaultAsync();
                if (destino == null) ModelState.AddModelError(nameof(Ruta.DestinoIdSeleccionado), "El aeropuerto de destino no existe.");
            }

            if (origen != null && destino != null)
            {
                if (origen._id == destino._id)
                {
                    ModelState.AddModelError(nameof(Ruta.DestinoIdSeleccionado), "El aeropuerto de origen y destino no pueden ser iguales.");
                }
                else if (await _mongo.Rutas.Find(r => r._id != id && r.origen.aeropuertoId == origen._id && r.destino.aeropuertoId == destino._id).AnyAsync())
                {
                    ModelState.AddModelError(string.Empty, $"Ya existe otra ruta registrada para {origen.codigoIATA} → {destino.codigoIATA}.");
                }
            }

            // Si la ruta ya tiene vuelos, no se pueden cambiar sus extremos (los vuelos guardan una copia de la ruta).
            if (origen != null && destino != null &&
                (origen._id != original.origen.aeropuertoId || destino._id != original.destino.aeropuertoId) &&
                await _mongo.Vuelos.Find(v => v.ruta.rutaId == id).AnyAsync())
            {
                ModelState.AddModelError(string.Empty, "No se puede cambiar el origen ni el destino: la ruta ya tiene vuelos asociados. Desactive esta ruta y cree una nueva.");
            }

            if (!ModelState.IsValid || origen == null || destino == null)
            {
                form.origen = original.origen;
                form.destino = original.destino;
                form.frecuencias = original.frecuencias;
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                original.origen = new AeropuertoResumen
                {
                    aeropuertoId = origen._id,
                    codigoIATA = origen.codigoIATA,
                    nombre = origen.nombre,
                    localidad = origen.localidad
                };
                original.destino = new AeropuertoResumen
                {
                    aeropuertoId = destino._id,
                    codigoIATA = destino.codigoIATA,
                    nombre = destino.nombre,
                    localidad = destino.localidad
                };
                original.tarifaReferencial = form.tarifaReferencial;
                original.activa = form.activa;

                var resultado = await _mongo.Rutas.ReplaceOneAsync(r => r._id == id, original);
                if (resultado.MatchedCount == 0) return NotFound();

                // La tarifa referencial se actualiza en los vuelos que aún no se han operado (los históricos conservan la suya).
                await _mongo.Vuelos.UpdateManyAsync(
                    v => v.ruta.rutaId == id && (v.estado == "PROGRAMADO" || v.estado == "CONFIRMADO"),
                    Builders<Vuelo>.Update.Set(v => v.ruta.tarifaReferencial, original.tarifaReferencial));

                return RedirectToAction(nameof(Index), new
                {
                    mensajeExito = $"Ruta {original.RutaTexto} actualizada correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Rutas/Delete/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var ruta = await _mongo.Rutas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (ruta == null) return NotFound();

            return View(ruta);
        }

        // POST: Rutas/Delete/{id}
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var ruta = await _mongo.Rutas.Find(r => r._id == id).FirstOrDefaultAsync();
            if (ruta == null) return NotFound();

            if (await _mongo.Vuelos.Find(v => v.ruta.rutaId == id).AnyAsync())
            {
                ModelState.AddModelError(string.Empty, $"No se puede eliminar la ruta {ruta.RutaTexto} porque tiene vuelos históricos o programados asociados.");
                return View("Delete", ruta);
            }

            try
            {
                await _mongo.Rutas.DeleteOneAsync(r => r._id == id);
                return RedirectToAction(nameof(Index), new
                {
                    mensajeExito = $"Ruta {ruta.RutaTexto} eliminada correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                return View("Delete", ruta);
            }
        }

        private async Task CargarListasAsync(Ruta form)
        {
            var aeropuertos = await _mongo.Aeropuertos
                .Find(Builders<Aeropuerto>.Filter.Empty)
                .SortBy(a => a.codigoIATA)
                .ToListAsync();

            form.ListaAeropuertos = aeropuertos
                .Select(a => new SelectListItem($"{a.localidad} ({a.codigoIATA})", a._id))
                .ToList();
        }

        private static string MensajeMongo(MongoWriteException ex)
        {
            if (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
                return "MongoDB rechazó la ruta: ya existe otro registro con el mismo identificador.";
            if (ex.WriteError?.Code == 121)
                return "MongoDB rechazó la ruta: el documento no cumple el esquema de validación ($jsonSchema).";
            return "Error al guardar en MongoDB: " + ex.Message;
        }
    }
}
