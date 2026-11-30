using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    [Authorize(Policy = "SoloAdministrativos")]
    public partial class AdminController : Controller
    {
        private readonly AerolineaMongoContext _mongo;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;

        public AdminController(
            AerolineaMongoContext mongo,
            UserManager<IdentityUser> userManager,
            RoleManager<IdentityRole> roleManager)
        {
            _mongo = mongo;
            _userManager = userManager;
            _roleManager = roleManager;
        }

        // Dashboard operacional + accesos a módulos
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Index()
        {
            await _mongo.ExpirarReservasVencidasAsync();

            var emisor = await _mongo.DatosEmisor.Find(Builders<DatosEmisor>.Filter.Empty).FirstOrDefaultAsync()
                ?? new DatosEmisor
                {
                    nombreComercial = "Aerolínea VIP — ALTÉVIA",
                    identificacion = "PENDIENTE DE DEFINICIÓN",
                    direccion = "Quito, Ecuador",
                    leyendaComprobante = "Sistema operativo Aerolínea VIP."
                };

            var vuelos = await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.Empty).SortBy(v => v.fechaOperacion).ToListAsync();
            var aeronaves = await _mongo.Aeronaves.Find(Builders<Aeronave>.Filter.Empty).SortBy(a => a.matricula).ToListAsync();
            var reservas = await _mongo.Reservas.Find(Builders<Reserva>.Filter.Empty).SortByDescending(r => r.fechaCreacion).ToListAsync();
            var compras = await _mongo.Compras.Find(Builders<Compra>.Filter.Empty).SortByDescending(c => c.fechaCompra).ToListAsync();
            var asignaciones = await _mongo.Asignaciones.Find(Builders<Asignacion>.Filter.Empty).ToListAsync();
            var estadosOcupan = await _mongo.ObtenerEstadosOcupanInventarioAsync();
            var asignacionesOcupan = asignaciones.Where(a => estadosOcupan.Contains(a.estado)).ToList();

            Vuelo.CalcularOcupacion(vuelos, asignacionesOcupan);

            foreach (var aero in aeronaves)
            {
                aero.VuelosProximos = vuelos.Count(v =>
                    v.aeronave?.aeronaveId == aero._id &&
                    (v.estado == "PROGRAMADO" || v.estado == "CONFIRMADO"));
            }

            var vuelosConAeronave = vuelos.Where(v => v.TieneAeronave && v.estado != "CANCELADO").ToList();
            int capacidadTotal = vuelosConAeronave.Sum(v => v.Capacidad ?? 0);
            int ocupadosTotal = vuelosConAeronave.Sum(v => v.AsientosOcupados);
            double tasaOcupacion = capacidadTotal > 0 ? Math.Round(ocupadosTotal * 100.0 / capacidadTotal, 1) : 0;

            var comprasPagadas = compras.Where(c => c.estado == "PAGADA").ToList();
            var ingresos = comprasPagadas.Sum(c => c.importe);

            var totalPasajeros = (int)await _mongo.Pasajeros.CountDocumentsAsync(Builders<Pasajero>.Filter.Empty);
            var totalUsuarios = await _userManager.Users.CountAsync();
            var totalRoles = await _roleManager.Roles.CountAsync();

            var ultimasReservas = new List<Reserva>();
            foreach (var r in reservas.Take(5))
            {
                var asigRes = asignaciones.Where(a => a.reservaId == r._id).ToList();
                var compRes = compras.FirstOrDefault(c => c.reservaId == r._id);
                var vIds = asigRes.Select(a => a.vueloId).Distinct().ToList();
                var vuelosRes = vuelos.Where(v => vIds.Contains(v._id)).OrderBy(v => v.fechaOperacion).ToList();
                var user = await _userManager.FindByIdAsync(r.usuarioId);
                var total = compRes?.importe ?? asigRes.Sum(a => a.importeTramo);

                r.TitularNombre = user?.UserName ?? r.usuarioId;
                r.FechaViajeTexto = vuelosRes.FirstOrDefault()?.FechaTexto ?? "—";
                r.RutaResumen = vuelosRes.Count > 1
                    ? $"{vuelosRes.First().ruta.origen.codigoIATA} → {vuelosRes.Last().ruta.destino.codigoIATA} (escala)"
                    : vuelosRes.FirstOrDefault()?.RutaTexto ?? "—";
                r.CantidadPasajeros = asigRes.Select(a => a.pasajeroId).Distinct().Count();
                r.CompraAsociada = compRes;
                r.TotalEstimado = total;
                r.TotalTexto = $"$ {total:N2} USD";
                ultimasReservas.Add(r);
            }

            foreach (var c in compras.Take(5))
            {
                c.ReservaAsociada = reservas.FirstOrDefault(r => r._id == c.reservaId);
            }

            emisor.EsSuperUsuario = User.IsInRole(RolesUsuarios.RolSuperUsuario);
            emisor.TotalVuelos = vuelos.Count;
            emisor.VuelosProgramadosConfirmados = vuelos.Count(v => v.estado == "PROGRAMADO" || v.estado == "CONFIRMADO");
            emisor.VuelosSinAeronave = vuelos.Count(v => !v.TieneAeronave && v.estado != "CANCELADO");
            emisor.TotalAeronaves = aeronaves.Count;
            emisor.AeronavesDisponibles = aeronaves.Count(a => a.estado == "DISPONIBLE");
            emisor.ReservasActivas = reservas.Count(r => r.estado == "CONFIRMADA" || r.estado == "PENDIENTE");
            emisor.ReservasPendientes = reservas.Count(r => r.estado == "PENDIENTE");
            emisor.ReservasConfirmadas = reservas.Count(r => r.estado == "CONFIRMADA");
            emisor.ReservasCanceladasExpiradas = reservas.Count(r => r.estado == "CANCELADA" || r.estado == "EXPIRADA");
            emisor.ComprasPagadas = comprasPagadas.Count;
            emisor.IngresosSimuladosUsd = ingresos;
            emisor.IngresosSimuladosTexto = $"$ {ingresos:N2} USD";
            emisor.TasaOcupacionPorcentaje = tasaOcupacion;
            emisor.TotalPasajeros = totalPasajeros;
            emisor.TotalUsuariosIdentity = totalUsuarios;
            emisor.TotalRolesIdentity = totalRoles;
            emisor.Aeronaves = aeronaves;
            emisor.ProximosVuelos = vuelos.Where(v => v.estado == "PROGRAMADO" || v.estado == "CONFIRMADO").Take(6).ToList();
            emisor.UltimasReservas = ultimasReservas;
            emisor.UltimasCompras = compras.Take(5).ToList();

            return View(emisor);
        }

        // Gestión de usuarios, pasajeros y reservas
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Gestion(
            string tab = "pasajeros",
            string? buscar = null,
            string estado = "Todos",
            string? mensajeExito = null,
            string? mensajeError = null)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            var modelo = new Pasajero
            {
                TabActivo = string.IsNullOrWhiteSpace(tab) ? "pasajeros" : tab.ToLowerInvariant(),
                FiltroBuscar = buscar?.Trim(),
                FiltroEstado = string.IsNullOrWhiteSpace(estado) ? "Todos" : estado,
                EsSuperUsuario = User.IsInRole(RolesUsuarios.RolSuperUsuario),
                MensajeExito = mensajeExito,
                MensajeError = mensajeError
            };

            // Pestaña Pasajeros
            var pasajeros = await _mongo.Pasajeros.Find(Builders<Pasajero>.Filter.Empty).SortBy(p => p.apellidos).ToListAsync();
            if (!string.IsNullOrWhiteSpace(modelo.FiltroBuscar) && modelo.TabActivo == "pasajeros")
            {
                var q = modelo.FiltroBuscar.ToLowerInvariant();
                pasajeros = pasajeros.Where(p =>
                    p.numeroDocumento.ToLowerInvariant().Contains(q) ||
                    p.nombres.ToLowerInvariant().Contains(q) ||
                    p.apellidos.ToLowerInvariant().Contains(q)).ToList();
            }
            modelo.ListadoPasajeros = pasajeros;

            // Pestaña Reservas
            var reservas = await _mongo.Reservas.Find(Builders<Reserva>.Filter.Empty).SortByDescending(r => r.fechaCreacion).ToListAsync();
            var asignaciones = await _mongo.Asignaciones.Find(Builders<Asignacion>.Filter.Empty).ToListAsync();
            var compras = await _mongo.Compras.Find(Builders<Compra>.Filter.Empty).ToListAsync();
            var vuelos = await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.Empty).ToListAsync();

            var listaReservas = new List<Reserva>();
            foreach (var r in reservas)
            {
                if (modelo.TabActivo == "reservas" && modelo.FiltroEstado != "Todos" &&
                    !string.Equals(r.estado, modelo.FiltroEstado, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var user = await _userManager.FindByIdAsync(r.usuarioId);
                if (modelo.TabActivo == "reservas" && !string.IsNullOrWhiteSpace(modelo.FiltroBuscar))
                {
                    var q = modelo.FiltroBuscar.ToLowerInvariant();
                    if (!(r.CodigoTexto.ToLowerInvariant().Contains(q) ||
                          (user?.UserName?.ToLowerInvariant().Contains(q) ?? false)))
                    {
                        continue;
                    }
                }

                var asigRes = asignaciones.Where(a => a.reservaId == r._id).ToList();
                var compRes = compras.FirstOrDefault(c => c.reservaId == r._id);
                var vuelosRes = asigRes.Select(a => vuelos.FirstOrDefault(v => v._id == a.vueloId)).Where(v => v != null).Cast<Vuelo>().ToList();
                var total = compRes?.importe ?? asigRes.Sum(a => a.importeTramo);

                r.TitularNombre = user?.UserName ?? r.usuarioId;
                r.FechaViajeTexto = vuelosRes.FirstOrDefault()?.FechaTexto ?? "—";
                r.RutaResumen = vuelosRes.Count > 1
                    ? $"{vuelosRes.First().ruta.origen.codigoIATA} → {vuelosRes.Last().ruta.destino.codigoIATA} (escala)"
                    : vuelosRes.FirstOrDefault()?.RutaTexto ?? "—";
                r.CantidadPasajeros = asigRes.Select(a => a.pasajeroId).Distinct().Count();
                r.CompraAsociada = compRes;
                r.TotalEstimado = total;
                r.TotalTexto = $"$ {total:N2} USD";
                listaReservas.Add(r);
            }
            modelo.ListadoReservas = listaReservas;

            // Pestaña Usuarios (resumen conectado con SQL Server Identity)
            var usuariosIdentity = await _userManager.Users.OrderBy(u => u.UserName).ToListAsync();
            foreach (var u in usuariosIdentity)
            {
                if (modelo.TabActivo == "usuarios" && !string.IsNullOrWhiteSpace(modelo.FiltroBuscar))
                {
                    var q = modelo.FiltroBuscar.ToLowerInvariant();
                    if (!((u.UserName?.ToLowerInvariant().Contains(q) ?? false) ||
                          (u.Email?.ToLowerInvariant().Contains(q) ?? false)))
                    {
                        continue;
                    }
                }

                var roles = (await _userManager.GetRolesAsync(u)).ToList();
                modelo.ListadoUsuarios.Add(new UsuarioSistema
                {
                    Id = u.Id,
                    UserName = u.UserName ?? string.Empty,
                    Email = u.Email ?? string.Empty,
                    RolesAsignados = roles,
                    RolPrincipal = roles.FirstOrDefault() ?? RolesUsuarios.RolCliente,
                    Bloqueado = u.LockoutEnd.HasValue && u.LockoutEnd.Value > DateTimeOffset.UtcNow,
                    CantidadReservas = reservas.Count(r => r.usuarioId == u.Id)
                });
            }

            return View(modelo);
        }

        [HttpGet]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> CrearPasajero()
        {
            var form = new Pasajero { fechaRegistro = DateTime.UtcNow };
            await CargarTiposDocumentoAsync(form);
            return View(form);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> CrearPasajero(
            [Bind("tipoDocumentoCodigo,numeroDocumento,nombres,apellidos,fechaNacimiento,correo,telefono")] Pasajero form)
        {
            await CargarTiposDocumentoAsync(form);
            var (ok, err) = Pasajero.ValidarDatosBasicos(
                form.tipoDocumentoCodigo, form.numeroDocumento, form.nombres, form.apellidos,
                form.fechaNacimiento, form.correo, form.telefono);

            if (!ok && err != null)
            {
                ModelState.AddModelError(nameof(Pasajero.numeroDocumento), err);
            }

            var docNorm = (form.numeroDocumento ?? string.Empty).Trim().ToUpperInvariant();
            if (await _mongo.Pasajeros.Find(p => p.tipoDocumento.codigo == form.tipoDocumentoCodigo && p.numeroDocumento == docNorm).AnyAsync())
            {
                ModelState.AddModelError(nameof(Pasajero.numeroDocumento), "Ya existe un pasajero registrado con ese tipo y número de documento.");
            }

            if (!ModelState.IsValid)
            {
                return View(form);
            }

            try
            {
                var tipo = await _mongo.Catalogos.Find(c => c.tipo == "TipoDocumentoIdentidad" && c.codigo == form.tipoDocumentoCodigo).FirstOrDefaultAsync();
                var siguienteId = await _mongo.ObtenerSiguienteIdSqlAsync(_mongo.Pasajeros, p => p.idSql);

                var nuevo = new Pasajero
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    idSql = siguienteId,
                    tipoDocumento = new TipoDocumento
                    {
                        codigo = form.tipoDocumentoCodigo,
                        descripcion = tipo?.descripcion ?? form.tipoDocumentoCodigo
                    },
                    numeroDocumento = docNorm,
                    nombres = form.nombres.Trim(),
                    apellidos = form.apellidos.Trim(),
                    fechaNacimiento = form.fechaNacimiento.HasValue ? DateTime.SpecifyKind(form.fechaNacimiento.Value.Date, DateTimeKind.Utc) : null,
                    correo = string.IsNullOrWhiteSpace(form.correo) ? null : form.correo.Trim(),
                    telefono = string.IsNullOrWhiteSpace(form.telefono) ? null : form.telefono.Trim(),
                    fechaRegistro = DateTime.UtcNow
                };

                await _mongo.Pasajeros.InsertOneAsync(nuevo);
                return RedirectToAction(nameof(Gestion), new
                {
                    tab = "pasajeros",
                    mensajeExito = $"Pasajero {nuevo.NombreCompleto} creado correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongoPasajero(ex));
                return View(form);
            }
        }

        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> DetallePasajero(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();
            var pasajero = await _mongo.Pasajeros.Find(p => p._id == id).FirstOrDefaultAsync();
            if (pasajero == null) return NotFound();

            var asignaciones = await _mongo.Asignaciones.Find(a => a.pasajeroId == id).ToListAsync();
            var vIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = vIds.Count > 0
                ? await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, vIds)).ToListAsync()
                : new List<Vuelo>();
            pasajero.CalcularViajes(asignaciones, vuelos);

            return View(pasajero);
        }

        [HttpGet]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> EditarPasajero(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();
            var pasajero = await _mongo.Pasajeros.Find(p => p._id == id).FirstOrDefaultAsync();
            if (pasajero == null) return NotFound();

            pasajero.tipoDocumentoCodigo = pasajero.tipoDocumento.codigo;
            await CargarTiposDocumentoAsync(pasajero);

            var asignaciones = await _mongo.Asignaciones.Find(a => a.pasajeroId == id).ToListAsync();
            var vIds = asignaciones.Select(a => a.vueloId).Distinct().ToList();
            var vuelos = vIds.Count > 0
                ? await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.In(v => v._id, vIds)).ToListAsync()
                : new List<Vuelo>();
            pasajero.CalcularViajes(asignaciones, vuelos);

            return View(pasajero);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> EditarPasajero(
            string id,
            [Bind("_id,tipoDocumentoCodigo,numeroDocumento,nombres,apellidos,fechaNacimiento,correo,telefono")] Pasajero form)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _) || id != form._id) return NotFound();
            var original = await _mongo.Pasajeros.Find(p => p._id == id).FirstOrDefaultAsync();
            if (original == null) return NotFound();

            await CargarTiposDocumentoAsync(form);
            var (ok, err) = Pasajero.ValidarDatosBasicos(
                form.tipoDocumentoCodigo, form.numeroDocumento, form.nombres, form.apellidos,
                form.fechaNacimiento, form.correo, form.telefono);

            if (!ok && err != null)
            {
                ModelState.AddModelError(nameof(Pasajero.numeroDocumento), err);
            }

            var docNorm = (form.numeroDocumento ?? string.Empty).Trim().ToUpperInvariant();
            if (await _mongo.Pasajeros.Find(p => p._id != id && p.tipoDocumento.codigo == form.tipoDocumentoCodigo && p.numeroDocumento == docNorm).AnyAsync())
            {
                ModelState.AddModelError(nameof(Pasajero.numeroDocumento), "Otro pasajero ya posee ese número de documento.");
            }

            if (!ModelState.IsValid)
            {
                return View(form);
            }

            try
            {
                var tipo = await _mongo.Catalogos.Find(c => c.tipo == "TipoDocumentoIdentidad" && c.codigo == form.tipoDocumentoCodigo).FirstOrDefaultAsync();
                original.tipoDocumento = new TipoDocumento
                {
                    codigo = form.tipoDocumentoCodigo,
                    descripcion = tipo?.descripcion ?? form.tipoDocumentoCodigo
                };
                original.numeroDocumento = docNorm;
                original.nombres = form.nombres.Trim();
                original.apellidos = form.apellidos.Trim();
                original.fechaNacimiento = form.fechaNacimiento.HasValue ? DateTime.SpecifyKind(form.fechaNacimiento.Value.Date, DateTimeKind.Utc) : null;
                original.correo = string.IsNullOrWhiteSpace(form.correo) ? null : form.correo.Trim();
                original.telefono = string.IsNullOrWhiteSpace(form.telefono) ? null : form.telefono.Trim();

                await _mongo.Pasajeros.ReplaceOneAsync(p => p._id == id, original);
                return RedirectToAction(nameof(Gestion), new
                {
                    tab = "pasajeros",
                    mensajeExito = $"Pasajero {original.NombreCompleto} actualizado."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongoPasajero(ex));
                return View(form);
            }
        }

        [HttpGet]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> EliminarPasajero(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();
            var pasajero = await _mongo.Pasajeros.Find(p => p._id == id).FirstOrDefaultAsync();
            if (pasajero == null) return NotFound();

            return View(pasajero);
        }

        [HttpPost, ActionName("EliminarPasajero")]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> EliminarPasajeroConfirmado(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();
            var pasajero = await _mongo.Pasajeros.Find(p => p._id == id).FirstOrDefaultAsync();
            if (pasajero == null) return NotFound();

            if (await _mongo.Asignaciones.Find(a => a.pasajeroId == id).AnyAsync())
            {
                ModelState.AddModelError(string.Empty, "No se puede eliminar: el pasajero tiene reservas o vuelos asociados.");
                return View("EliminarPasajero", pasajero);
            }

            try
            {
                await _mongo.Pasajeros.DeleteOneAsync(p => p._id == id);
                return RedirectToAction(nameof(Gestion), new
                {
                    tab = "pasajeros",
                    mensajeExito = $"Pasajero {pasajero.NombreCompleto} eliminado correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongoPasajero(ex));
                return View("EliminarPasajero", pasajero);
            }
        }

        private static string MensajeMongoPasajero(MongoWriteException ex)
        {
            if (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
                return "MongoDB rechazó el pasajero: ya existe un registro con ese documento o idSql.";
            if (ex.WriteError?.Code == 121)
                return "MongoDB rechazó el pasajero: el documento no cumple el esquema de validación ($jsonSchema).";
            return "Error al guardar en MongoDB: " + ex.Message;
        }

        private async Task CargarTiposDocumentoAsync(Pasajero form)
        {
            var tipos = await _mongo.Catalogos.Find(c => c.tipo == "TipoDocumentoIdentidad").SortBy(c => c.descripcion).ToListAsync();
            form.ListaTiposDocumento = tipos.Count > 0
                ? tipos.Select(t => new SelectListItem(t.descripcion, t.codigo, t.codigo == form.tipoDocumentoCodigo)).ToList()
                : new List<SelectListItem> { new("Cédula de identidad", "CEDULA"), new("Pasaporte", "PASAPORTE") };
        }
    }
}
