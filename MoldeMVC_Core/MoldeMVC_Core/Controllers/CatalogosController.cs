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
    public class CatalogosController : Controller
    {
        private readonly AerolineaMongoContext _mongo;

        public CatalogosController(AerolineaMongoContext mongo)
        {
            _mongo = mongo;
        }

        // GET: Catalogos
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Index(
            string? tipo = null,
            string? mensajeExito = null,
            string? mensajeError = null)
        {
            var todos = await _mongo.Catalogos
                .Find(Builders<Catalogo>.Filter.Empty)
                .SortBy(c => c.tipo)
                .ThenBy(c => c.codigo)
                .ToListAsync();

            var filtro = string.IsNullOrWhiteSpace(tipo) ? "Todos" : tipo.Trim();
            var filtrados = filtro == "Todos"
                ? todos
                : todos.Where(c => string.Equals(c.tipo, filtro, StringComparison.OrdinalIgnoreCase)).ToList();

            var modelo = new Catalogo
            {
                FiltroTipo = filtro,
                ListadoCatalogos = filtrados,
                MensajeExito = mensajeExito,
                MensajeError = mensajeError
            };
            await CargarListasAsync(modelo, todos);
            return View(modelo);
        }

        // GET: Catalogos/Details/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var catalogo = await _mongo.Catalogos.Find(c => c._id == id).FirstOrDefaultAsync();
            if (catalogo == null) return NotFound();

            catalogo.ReferenciasEnUso = await ContarReferenciasEnUsoAsync(catalogo);
            return View(catalogo);
        }

        // GET: Catalogos/Create
        [HttpGet]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> Create(string? tipo = null)
        {
            var form = new Catalogo
            {
                tipo = string.IsNullOrWhiteSpace(tipo) || tipo == "Todos" ? string.Empty : tipo.Trim()
            };
            await CargarListasAsync(form);
            return View(form);
        }

        // POST: Catalogos/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> Create([Bind("tipo,codigo,descripcion")] Catalogo form)
        {
            form.tipo = (form.tipo ?? string.Empty).Trim();
            form.codigo = (form.codigo ?? string.Empty).Trim().ToUpperInvariant();
            form.descripcion = (form.descripcion ?? string.Empty).Trim();

            if (!string.IsNullOrWhiteSpace(form.tipo) && !string.IsNullOrWhiteSpace(form.codigo) &&
                await _mongo.Catalogos.Find(c => c.tipo == form.tipo && c.codigo == form.codigo).AnyAsync())
            {
                ModelState.AddModelError(nameof(Catalogo.codigo), $"Ya existe el código {form.codigo} dentro del catálogo {form.tipo}.");
            }

            if (!ModelState.IsValid)
            {
                await CargarListasAsync(form);
                return View(form);
            }

            try
            {
                var nuevo = new Catalogo
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    tipo = form.tipo,
                    codigo = form.codigo,
                    descripcion = form.descripcion
                };

                await _mongo.Catalogos.InsertOneAsync(nuevo);
                return RedirectToAction(nameof(Index), new
                {
                    tipo = nuevo.tipo,
                    mensajeExito = $"Catálogo {nuevo.tipo} · {nuevo.codigo} creado correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                await CargarListasAsync(form);
                return View(form);
            }
        }

        // GET: Catalogos/Edit/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var catalogo = await _mongo.Catalogos.Find(c => c._id == id).FirstOrDefaultAsync();
            if (catalogo == null) return NotFound();

            return View(catalogo);
        }

        // POST: Catalogos/Edit/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> Edit(string id, [Bind("_id,tipo,codigo,descripcion")] Catalogo form)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _) || id != form._id) return NotFound();

            var original = await _mongo.Catalogos.Find(c => c._id == id).FirstOrDefaultAsync();
            if (original == null) return NotFound();

            form.tipo = original.tipo;
            form.codigo = original.codigo;
            form.descripcion = (form.descripcion ?? string.Empty).Trim();

            ModelState.Remove(nameof(Catalogo.tipo));
            ModelState.Remove(nameof(Catalogo.codigo));

            if (!ModelState.IsValid)
            {
                return View(form);
            }

            try
            {
                original.descripcion = form.descripcion;
                var resultado = await _mongo.Catalogos.ReplaceOneAsync(c => c._id == id, original);
                if (resultado.MatchedCount == 0) return NotFound();

                return RedirectToAction(nameof(Index), new
                {
                    tipo = original.tipo,
                    mensajeExito = $"Catálogo {original.tipo} · {original.codigo} actualizado correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                return View(form);
            }
        }

        // GET: Catalogos/Delete/{id}
        [HttpGet]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var catalogo = await _mongo.Catalogos.Find(c => c._id == id).FirstOrDefaultAsync();
            if (catalogo == null) return NotFound();

            catalogo.ReferenciasEnUso = await ContarReferenciasEnUsoAsync(catalogo);
            return View(catalogo);
        }

        // POST: Catalogos/Delete/{id}
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var catalogo = await _mongo.Catalogos.Find(c => c._id == id).FirstOrDefaultAsync();
            if (catalogo == null) return NotFound();

            var enUso = await ContarReferenciasEnUsoAsync(catalogo);
            if (enUso > 0)
            {
                catalogo.ReferenciasEnUso = enUso;
                ModelState.AddModelError(string.Empty, $"No se puede eliminar {catalogo.tipo} · {catalogo.codigo} porque está en uso en {enUso} registro(s) operacional(es).");
                return View("Delete", catalogo);
            }

            try
            {
                await _mongo.Catalogos.DeleteOneAsync(c => c._id == id);
                return RedirectToAction(nameof(Index), new
                {
                    tipo = catalogo.tipo,
                    mensajeExito = $"Registro {catalogo.tipo} · {catalogo.codigo} eliminado correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongo(ex));
                return View("Delete", catalogo);
            }
        }

        private async Task CargarListasAsync(Catalogo modelo, List<Catalogo>? precargados = null)
        {
            var todos = precargados ?? await _mongo.Catalogos
                .Find(Builders<Catalogo>.Filter.Empty)
                .SortBy(c => c.tipo)
                .ToListAsync();

            var tipos = new List<SelectListItem> { new("Todos los tipos", "Todos", modelo.FiltroTipo == "Todos") };
            tipos.AddRange(todos
                .Select(c => c.tipo)
                .Distinct()
                .OrderBy(t => t)
                .Select(t => new SelectListItem(t, t, string.Equals(t, modelo.FiltroTipo, StringComparison.OrdinalIgnoreCase))));

            modelo.ListaTipos = tipos;
        }

        private async Task<int> ContarReferenciasEnUsoAsync(Catalogo catalogo)
        {
            var cod = catalogo.codigo;
            return catalogo.tipo switch
            {
                "EstadoAeronave" => (int)await _mongo.Aeronaves.CountDocumentsAsync(a => a.estado == cod),
                "EstadoVuelo" => (int)await _mongo.Vuelos.CountDocumentsAsync(v => v.estado == cod),
                "EstadoItinerario" => (int)await _mongo.Itinerarios.CountDocumentsAsync(i => i.estado == cod),
                "EstadoReserva" => (int)await _mongo.Reservas.CountDocumentsAsync(r => r.estado == cod),
                "EstadoAsignacion" => (int)await _mongo.Asignaciones.CountDocumentsAsync(a => a.estado == cod),
                "EstadoCompra" => (int)await _mongo.Compras.CountDocumentsAsync(c => c.estado == cod),
                "Moneda" => (int)await _mongo.Compras.CountDocumentsAsync(c => c.moneda == cod),
                "TipoDocumentoIdentidad" => (int)await _mongo.Pasajeros.CountDocumentsAsync(p => p.tipoDocumento.codigo == cod),
                "EstadoCheckIn" => (int)await _mongo.Asignaciones.CountDocumentsAsync(a => a.checkIn != null && a.checkIn.estado == cod),
                "EstadoPago" => (int)await _mongo.Compras.CountDocumentsAsync(Builders<Compra>.Filter.ElemMatch(c => c.pagos, p => p.estado == cod)),
                "MetodoPago" => (int)await _mongo.Compras.CountDocumentsAsync(Builders<Compra>.Filter.ElemMatch(c => c.pagos, p => p.metodoPago == cod)),
                "MarcaTarjeta" => (int)await _mongo.Compras.CountDocumentsAsync(Builders<Compra>.Filter.ElemMatch(c => c.pagos, p => p.marcaTarjeta == cod)),
                "TipoComprobante" => (int)await _mongo.Compras.CountDocumentsAsync(Builders<Compra>.Filter.ElemMatch(c => c.comprobantes, comp => comp.tipo == cod)),
                "EstadoComprobante" => (int)await _mongo.Compras.CountDocumentsAsync(Builders<Compra>.Filter.ElemMatch(c => c.comprobantes, comp => comp.estado == cod)),
                _ => 0
            };
        }

        private static string MensajeMongo(MongoWriteException ex)
        {
            if (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
                return "MongoDB rechazó el registro: ya existe un catálogo con esa combinación de tipo y código.";
            if (ex.WriteError?.Code == 121)
                return "MongoDB rechazó el registro: no cumple el esquema de validación ($jsonSchema).";
            return "Error al guardar en MongoDB: " + ex.Message;
        }
    }
}
