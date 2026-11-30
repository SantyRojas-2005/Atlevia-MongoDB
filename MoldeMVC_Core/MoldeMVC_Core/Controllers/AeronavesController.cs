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
    public class AeronavesController : Controller
    {
        private readonly AerolineaMongoContext _mongo;

        public AeronavesController(AerolineaMongoContext mongo)
        {
            _mongo = mongo;
        }

        // Listado de aeronaves (patrón CRUD guía)
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Index(
            string? mensajeExito = null,
            string? mensajeError = null,
            string? mensajeAdvertencia = null)
        {
            var aeronaves = await _mongo.Aeronaves
                .Find(Builders<Aeronave>.Filter.Empty)
                .SortBy(a => a.matricula)
                .ToListAsync();

            var vuelos = await _mongo.Vuelos
                .Find(Builders<Vuelo>.Filter.Empty)
                .ToListAsync();

            foreach (var aero in aeronaves)
            {
                aero.VuelosProximos = vuelos.Count(v =>
                    v.aeronave?.aeronaveId == aero._id &&
                    (v.estado == "PROGRAMADO" || v.estado == "CONFIRMADO") &&
                    !v.EsPasado);
            }

            var modelo = new Aeronave
            {
                ListadoAeronaves = aeronaves,
                MensajeExito = mensajeExito,
                MensajeError = mensajeError,
                MensajeAdvertencia = mensajeAdvertencia
            };
            return View(modelo);
        }

        // GET: Aeronaves/Details/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var aeronave = await _mongo.Aeronaves.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeronave == null) return NotFound();

            aeronave.VuelosAsignados = await _mongo.Vuelos
                .Find(v => v.aeronave != null && v.aeronave.aeronaveId == id)
                .SortByDescending(v => v.fechaOperacion)
                .ToListAsync();

            return View(aeronave);
        }

        // GET: Aeronaves/Create
        [HttpGet]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> Create()
        {
            var form = new Aeronave
            {
                estado = "DISPONIBLE",
                asientos = Aeronave.ObtenerAsientosPhenom300E(),
                modelo = new ModeloAeronave
                {
                    idSql = 1,
                    fabricante = "Embraer",
                    nombre = "Phenom 300E",
                    capacidadAsientos = 7
                }
            };
            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Aeronaves/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> Create([Bind("matricula,estado")] Aeronave form)
        {
            form.matricula = (form.matricula ?? string.Empty).Trim().ToUpperInvariant();
            form.estado = (form.estado ?? string.Empty).Trim().ToUpperInvariant();

            if (!string.IsNullOrWhiteSpace(form.matricula) &&
                await _mongo.Aeronaves.Find(a => a.matricula == form.matricula).AnyAsync())
            {
                ModelState.AddModelError(nameof(Aeronave.matricula), $"La matrícula {form.matricula} ya está registrada en otra aeronave.");
            }

            if (!string.IsNullOrWhiteSpace(form.estado) &&
                !await _mongo.Catalogos.Find(c => c.tipo == "EstadoAeronave" && c.codigo == form.estado).AnyAsync())
            {
                ModelState.AddModelError(nameof(Aeronave.estado), "El estado operativo seleccionado no es válido.");
            }

            if (!ModelState.IsValid)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                var nueva = new Aeronave
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    idSql = await _mongo.ObtenerSiguienteIdSqlAsync(_mongo.Aeronaves, a => a.idSql),
                    matricula = form.matricula,
                    estado = form.estado,
                    modelo = new ModeloAeronave
                    {
                        idSql = 1,
                        fabricante = "Embraer",
                        nombre = "Phenom 300E",
                        capacidadAsientos = 7
                    },
                    asientos = Aeronave.ObtenerAsientosPhenom300E()
                };

                await _mongo.Aeronaves.InsertOneAsync(nueva);
                return RedirectToAction(nameof(Index), new
                {
                    mensajeExito = $"Aeronave {nueva.matricula} (Embraer Phenom 300E · 7 asientos) registrada correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Aeronaves/Edit/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var aeronave = await _mongo.Aeronaves.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeronave == null) return NotFound();

            await CargarListasAsync(aeronave);
            return View(aeronave);
        }

        // POST: Aeronaves/Edit/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> Edit(string id, [Bind("_id,matricula,estado")] Aeronave form)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _) || id != form._id) return NotFound();

            var original = await _mongo.Aeronaves.Find(a => a._id == id).FirstOrDefaultAsync();
            if (original == null) return NotFound();

            form.matricula = (form.matricula ?? string.Empty).Trim().ToUpperInvariant();
            form.estado = (form.estado ?? string.Empty).Trim().ToUpperInvariant();
            form.modelo = original.modelo;
            form.asientos = original.asientos;

            if (!string.IsNullOrWhiteSpace(form.matricula) &&
                await _mongo.Aeronaves.Find(a => a._id != id && a.matricula == form.matricula).AnyAsync())
            {
                ModelState.AddModelError(nameof(Aeronave.matricula), "La matrícula ingresada ya está registrada en otra aeronave.");
            }

            if (!string.IsNullOrWhiteSpace(form.estado) &&
                !await _mongo.Catalogos.Find(c => c.tipo == "EstadoAeronave" && c.codigo == form.estado).AnyAsync())
            {
                ModelState.AddModelError(nameof(Aeronave.estado), "El estado operativo seleccionado no es válido.");
            }

            if (!ModelState.IsValid)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                var vuelosActivos = await _mongo.Vuelos.CountDocumentsAsync(v =>
                    v.aeronave != null && v.aeronave.aeronaveId == id &&
                    (v.estado == "PROGRAMADO" || v.estado == "CONFIRMADO"));

                original.matricula = form.matricula;
                original.estado = form.estado;

                var resultado = await _mongo.Aeronaves.ReplaceOneAsync(a => a._id == id, original);
                if (resultado.MatchedCount == 0) return NotFound();

                await _mongo.Vuelos.UpdateManyAsync(
                    v => v.aeronave != null && v.aeronave.aeronaveId == id && (v.estado == "PROGRAMADO" || v.estado == "CONFIRMADO"),
                    Builders<Vuelo>.Update.Set(v => v.aeronave!.matricula, original.matricula));

                string? advertencia = (original.estado == "NO_DISPONIBLE" && vuelosActivos > 0)
                    ? $"La aeronave tiene {vuelosActivos} vuelo(s) asignado(s) próximamente. Revise la programación en Administrar vuelos."
                    : null;

                return RedirectToAction(nameof(Index), new
                {
                    mensajeExito = $"Aeronave {original.matricula} actualizada correctamente.",
                    mensajeAdvertencia = advertencia
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Aeronaves/Delete/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var aeronave = await _mongo.Aeronaves.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeronave == null) return NotFound();

            return View(aeronave);
        }

        // POST: Aeronaves/Delete/{id}
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var aeronave = await _mongo.Aeronaves.Find(a => a._id == id).FirstOrDefaultAsync();
            if (aeronave == null) return NotFound();

            if (await _mongo.Vuelos.Find(v => v.aeronave != null && v.aeronave.aeronaveId == id).AnyAsync())
            {
                ModelState.AddModelError(string.Empty, $"No se puede eliminar la aeronave {aeronave.matricula} porque tiene vuelos históricos o programados asociados.");
                return View("Delete", aeronave);
            }

            try
            {
                await _mongo.Aeronaves.DeleteOneAsync(a => a._id == id);
                return RedirectToAction(nameof(Index), new
                {
                    mensajeExito = $"Aeronave {aeronave.matricula} eliminada correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                return View("Delete", aeronave);
            }
        }

        private async Task CargarListasAsync(Aeronave form)
        {
            var estados = await _mongo.Catalogos
                .Find(c => c.tipo == "EstadoAeronave")
                .SortBy(c => c.descripcion)
                .ToListAsync();

            form.ListaEstados = estados
                .Select(e => new SelectListItem(e.descripcion, e.codigo, e.codigo == form.estado))
                .ToList();
        }

        private static string MensajeMongo(MongoWriteException ex)
        {
            if (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
                return "MongoDB rechazó la aeronave: ya existe otro registro con la misma matrícula o idSql.";
            if (ex.WriteError?.Code == 121)
                return "MongoDB rechazó la aeronave: el documento no cumple el esquema de validación ($jsonSchema).";
            return "Error al guardar en MongoDB: " + ex.Message;
        }
    }
}
