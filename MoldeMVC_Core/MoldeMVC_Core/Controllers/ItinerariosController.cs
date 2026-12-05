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
    public class ItinerariosController : Controller
    {
        private readonly AerolineaMongoContext _mongo;

        public ItinerariosController(AerolineaMongoContext mongo)
        {
            _mongo = mongo;
        }

        // GET: Itinerarios
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Index(string? mensajeExito = null, string? mensajeError = null)
        {
            var itinerarios = await _mongo.Itinerarios
                .Find(Builders<Itinerario>.Filter.Empty)
                .SortByDescending(i => i.idSql)
                .ToListAsync();

            var vuelos = await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.Empty).ToListAsync();
            ResolverTramos(itinerarios, vuelos);

            var modelo = new Itinerario
            {
                ListadoItinerarios = itinerarios,
                MensajeExito = mensajeExito,
                MensajeError = mensajeError
            };
            return View(modelo);
        }

        // GET: Itinerarios/Details/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var itinerario = await _mongo.Itinerarios.Find(i => i._id == id).FirstOrDefaultAsync();
            if (itinerario == null) return NotFound();

            var ids = itinerario.tramos.Select(t => t.vueloId).Distinct().ToList();
            var vuelos = ids.Count > 0
                ? await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, ids)).ToListAsync()
                : new List<Vuelo>();
            ResolverTramos(new List<Itinerario> { itinerario }, vuelos);

            return View(itinerario);
        }

        // GET: Itinerarios/Create
        [HttpGet]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> Create()
        {
            var form = new Itinerario { estado = "ACTIVO" };
            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Itinerarios/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> Create([Bind("referencia,nombre,estado,VuelosSeleccionadosIds")] Itinerario form)
        {
            form.referencia = (form.referencia ?? string.Empty).Trim().ToUpperInvariant();
            form.nombre = (form.nombre ?? string.Empty).Trim();
            form.estado = string.IsNullOrWhiteSpace(form.estado) ? "ACTIVO" : form.estado.Trim().ToUpperInvariant();

            var vuelosOrdenados = await ValidarYOrdenarTramosAsync(form, null);
            if (!ModelState.IsValid || vuelosOrdenados == null)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                var nextIdSql = await _mongo.ObtenerSiguienteIdSqlAsync(_mongo.Itinerarios, i => i.idSql);
                var todosItin = await _mongo.Itinerarios.Find(Builders<Itinerario>.Filter.Empty).ToListAsync();
                var nextTramoSql = todosItin.SelectMany(i => i.tramos).Select(t => t.idSql).DefaultIfEmpty(0).Max() + 1;

                var nuevo = new Itinerario
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    idSql = nextIdSql,
                    referencia = form.referencia,
                    nombre = form.nombre,
                    estado = form.estado,
                    tramos = vuelosOrdenados.Select((v, idx) => new TramoItinerario
                    {
                        idSql = nextTramoSql + idx,
                        orden = idx + 1,
                        vueloId = v._id
                    }).ToList()
                };

                await _mongo.Itinerarios.InsertOneAsync(nuevo);
                return RedirectToAction(nameof(Index), new
                {
                    mensajeExito = $"Itinerario {nuevo.referencia} creado correctamente con {nuevo.tramos.Count} tramo(s)."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Itinerarios/Edit/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var itinerario = await _mongo.Itinerarios.Find(i => i._id == id).FirstOrDefaultAsync();
            if (itinerario == null) return NotFound();

            itinerario.VuelosSeleccionadosIds = itinerario.tramos
                .OrderBy(t => t.orden)
                .Select(t => t.vueloId)
                .ToList();

            await CargarListasAsync(itinerario);
            return View(itinerario);
        }

        // POST: Itinerarios/Edit/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> Edit(string id, [Bind("_id,referencia,nombre,estado,VuelosSeleccionadosIds")] Itinerario form)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _) || id != form._id) return NotFound();

            var original = await _mongo.Itinerarios.Find(i => i._id == id).FirstOrDefaultAsync();
            if (original == null) return NotFound();

            form.referencia = (form.referencia ?? string.Empty).Trim().ToUpperInvariant();
            form.nombre = (form.nombre ?? string.Empty).Trim();
            form.estado = string.IsNullOrWhiteSpace(form.estado) ? "ACTIVO" : form.estado.Trim().ToUpperInvariant();

            var vuelosOrdenados = await ValidarYOrdenarTramosAsync(form, id);
            if (!ModelState.IsValid || vuelosOrdenados == null)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                var todosItin = await _mongo.Itinerarios.Find(Builders<Itinerario>.Filter.Empty).ToListAsync();
                var nextTramoSql = todosItin.SelectMany(i => i.tramos).Select(t => t.idSql).DefaultIfEmpty(0).Max() + 1;

                original.referencia = form.referencia;
                original.nombre = form.nombre;
                original.estado = form.estado;
                original.tramos = vuelosOrdenados.Select((v, idx) => new TramoItinerario
                {
                    idSql = nextTramoSql + idx,
                    orden = idx + 1,
                    vueloId = v._id
                }).ToList();

                var resultado = await _mongo.Itinerarios.ReplaceOneAsync(i => i._id == id, original);
                if (resultado.MatchedCount == 0) return NotFound();

                return RedirectToAction(nameof(Index), new
                {
                    mensajeExito = $"Itinerario {original.referencia} actualizado correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Itinerarios/Delete/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var itinerario = await _mongo.Itinerarios.Find(i => i._id == id).FirstOrDefaultAsync();
            if (itinerario == null) return NotFound();

            var ids = itinerario.tramos.Select(t => t.vueloId).Distinct().ToList();
            var vuelos = ids.Count > 0
                ? await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, ids)).ToListAsync()
                : new List<Vuelo>();
            ResolverTramos(new List<Itinerario> { itinerario }, vuelos);

            return View(itinerario);
        }

        // POST: Itinerarios/Delete/{id}
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var itinerario = await _mongo.Itinerarios.Find(i => i._id == id).FirstOrDefaultAsync();
            if (itinerario == null) return NotFound();

            try
            {
                await _mongo.Itinerarios.DeleteOneAsync(i => i._id == id);
                return RedirectToAction(nameof(Index), new
                {
                    mensajeExito = $"Itinerario {itinerario.referencia} eliminado correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                return View("Delete", itinerario);
            }
        }

        private async Task<List<Vuelo>?> ValidarYOrdenarTramosAsync(Itinerario form, string? excluirId)
        {
            if (!string.IsNullOrWhiteSpace(form.referencia))
            {
                var dup = string.IsNullOrWhiteSpace(excluirId)
                    ? await _mongo.Itinerarios.Find(i => i.referencia == form.referencia).AnyAsync()
                    : await _mongo.Itinerarios.Find(i => i._id != excluirId && i.referencia == form.referencia).AnyAsync();
                if (dup)
                {
                    ModelState.AddModelError(nameof(Itinerario.referencia), $"Ya existe un itinerario con la referencia {form.referencia}.");
                }
            }

            if (form.estado != "ACTIVO" && form.estado != "INACTIVO")
            {
                ModelState.AddModelError(nameof(Itinerario.estado), "El estado del itinerario debe ser ACTIVO o INACTIVO.");
            }

            var ids = (form.VuelosSeleccionadosIds ?? new List<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x) && ObjectId.TryParse(x, out _))
                .Distinct()
                .ToList();

            if (ids.Count < 2 || ids.Count > 4)
            {
                ModelState.AddModelError(nameof(Itinerario.VuelosSeleccionadosIds), "Debe seleccionar entre 2 y 4 vuelos distintos para conformar el itinerario.");
                return null;
            }

            var vuelos = await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, ids)).ToListAsync();
            if (vuelos.Count != ids.Count)
            {
                ModelState.AddModelError(nameof(Itinerario.VuelosSeleccionadosIds), "Uno o más vuelos seleccionados no existen.");
                return null;
            }

            var ordenados = vuelos
                .OrderBy(v => v.fechaOperacion)
                .ThenBy(v => v.frecuencia.horaSalida)
                .ToList();

            var (continuo, errorContinuidad) = Itinerario.ValidarContinuidadTramos(ordenados);
            if (!continuo)
            {
                ModelState.AddModelError(nameof(Itinerario.VuelosSeleccionadosIds), errorContinuidad!);
                return null;
            }

            return ordenados;
        }

        private async Task CargarListasAsync(Itinerario form)
        {
            var estados = await _mongo.Catalogos
                .Find(c => c.tipo == "EstadoItinerario")
                .SortBy(c => c.descripcion)
                .ToListAsync();

            form.ListaEstados = estados.Count > 0
                ? estados.Select(e => new SelectListItem(e.descripcion, e.codigo, e.codigo == form.estado)).ToList()
                : new List<SelectListItem>
                {
                    new("Disponible para comercialización", "ACTIVO", form.estado == "ACTIVO"),
                    new("No disponible para comercialización", "INACTIVO", form.estado == "INACTIVO")
                };

            var todosVuelos = await _mongo.Vuelos
                .Find(v => v.estado != "CANCELADO")
                .SortBy(v => v.fechaOperacion)
                .ThenBy(v => v.frecuencia.horaSalida)
                .ToListAsync();

            var seleccionados = new HashSet<string>(form.VuelosSeleccionadosIds ?? new List<string>());
            var filtrados = todosVuelos
                .Where(v => !v.EsPasado || seleccionados.Contains(v._id))
                .Take(80)
                .ToList();

            form.ListaVuelosDisponibles = filtrados
                .Select(v => new SelectListItem(
                    $"{v.CodigoVuelo} · {v.FechaTexto} {v.HoraSalidaCorta} · {v.RutaTexto}",
                    v._id,
                    seleccionados.Contains(v._id)))
                .ToList();
        }

        private static void ResolverTramos(List<Itinerario> itinerarios, List<Vuelo> vuelos)
        {
            var map = vuelos.ToDictionary(v => v._id, v => v);
            foreach (var it in itinerarios)
            {
                it.TramosResueltos = it.tramos
                    .OrderBy(t => t.orden)
                    .Select(t => map.TryGetValue(t.vueloId, out var v) ? v : null)
                    .Where(v => v != null)
                    .Cast<Vuelo>()
                    .ToList();
            }
        }

        private static string MensajeMongo(MongoWriteException ex)
        {
            if (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
                return "MongoDB rechazó el itinerario: ya existe otro registro con la misma referencia o idSql.";
            if (ex.WriteError?.Code == 121)
                return "MongoDB rechazó el itinerario: no cumple el esquema de validación ($jsonSchema).";
            return "Error al guardar en MongoDB: " + ex.Message;
        }
    }
}
