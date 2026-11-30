using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using MoldeMVC_Core.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    public partial class AdminController
    {
        private static readonly string[] DiasSemana = { "", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo" };

        // Administración de vuelos e itinerarios
        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> Vuelos(
            string tab = "vuelos",
            DateTime? fechaDesde = null,
            DateTime? fechaHasta = null,
            string? rutaFiltroId = null,
            string? estadoFiltro = "Todos",
            string? mensajeExito = null,
            string? mensajeError = null)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            var desde = (fechaDesde ?? DateTime.Today.AddDays(-7)).Date;
            var hasta = (fechaHasta ?? DateTime.Today.AddDays(30)).Date;

            var rutas = await _mongo.Rutas.Find(Builders<Ruta>.Filter.Empty).SortBy(r => r.idSql).ToListAsync();
            var aeronaves = await _mongo.Aeronaves.Find(Builders<Aeronave>.Filter.Empty).SortBy(a => a.matricula).ToListAsync();
            var estados = await _mongo.Catalogos.Find(c => c.tipo == "EstadoVuelo").SortBy(c => c.descripcion).ToListAsync();

            var desdeUtc = DateTime.SpecifyKind(desde, DateTimeKind.Utc);
            var hastaUtc = DateTime.SpecifyKind(hasta.AddDays(1), DateTimeKind.Utc);

            var vuelos = await _mongo.Vuelos
                .Find(v => v.fechaOperacion >= desdeUtc && v.fechaOperacion < hastaUtc)
                .SortBy(v => v.fechaOperacion)
                .ThenBy(v => v.frecuencia.horaSalida)
                .ToListAsync();

            if (!string.IsNullOrWhiteSpace(rutaFiltroId) && ObjectId.TryParse(rutaFiltroId, out _))
            {
                vuelos = vuelos.Where(v => v.ruta.rutaId == rutaFiltroId).ToList();
            }

            if (!string.IsNullOrWhiteSpace(estadoFiltro) && estadoFiltro != "Todos")
            {
                vuelos = vuelos.Where(v => v.estado == estadoFiltro).ToList();
            }

            var asignaciones = await _mongo.ObtenerAsignacionesQueOcupanAsync(Builders<Asignacion>.Filter.Empty);
            Vuelo.CalcularOcupacion(vuelos, asignaciones);

            var itinerarios = await _mongo.Itinerarios.Find(Builders<Itinerario>.Filter.Empty).SortByDescending(i => i.idSql).ToListAsync();
            var todosVuelos = await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.Empty).ToListAsync();
            foreach (var it in itinerarios)
            {
                it.TramosResueltos = it.tramos
                    .OrderBy(t => t.orden)
                    .Select(t => todosVuelos.FirstOrDefault(v => v._id == t.vueloId))
                    .Where(v => v != null)
                    .Cast<Vuelo>()
                    .ToList();
            }

            var conflictos = DetectarConflictosAeronaves(todosVuelos);

            var rutasLista = new List<SelectListItem> { new("Todas", "") };
            rutasLista.AddRange(rutas.Select(r => new SelectListItem($"{r.origen.codigoIATA} → {r.destino.codigoIATA}", r._id)));

            var estadosLista = new List<SelectListItem> { new("Todos", "Todos") };
            estadosLista.AddRange(estados.Select(e => new SelectListItem(e.descripcion, e.codigo)));

            var modelo = new Vuelo
            {
                TabActivo = string.IsNullOrWhiteSpace(tab) ? "vuelos" : tab.ToLowerInvariant(),
                FiltroFechaDesde = desde,
                FiltroFechaHasta = hasta,
                FiltroRutaId = rutaFiltroId ?? string.Empty,
                FiltroEstado = string.IsNullOrWhiteSpace(estadoFiltro) ? "Todos" : estadoFiltro,
                GenerarDesde = DateTime.Today,
                GenerarHasta = DateTime.Today.AddDays(30),
                ListaRutas = rutasLista,
                ListaEstados = estadosLista,
                ListaAeronaves = aeronaves.Select(a => new SelectListItem($"{a.matricula} ({a.EstadoTexto})", a._id)).ToList(),
                ListadoVuelos = vuelos,
                ListadoRutas = rutas,
                ListadoItinerarios = itinerarios,
                ListaVuelosParaItinerario = todosVuelos
                    .Where(v => !v.EsPasado && v.estado != "CANCELADO")
                    .OrderBy(v => v.fechaOperacion)
                    .ThenBy(v => v.frecuencia.horaSalida)
                    .Take(60)
                    .Select(v => new SelectListItem($"{v.CodigoVuelo} · {v.FechaTexto} {v.HoraSalidaCorta} · {v.RutaTexto}", v._id))
                    .ToList(),
                ConflictosDetectados = conflictos,
                MensajeExito = mensajeExito,
                MensajeError = mensajeError
            };

            return View(modelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> GenerarVuelos(DateTime generarDesde, DateTime generarHasta)
        {
            var desde = generarDesde.Date;
            var hasta = generarHasta.Date;
            if (desde < DateTime.Today)
            {
                return RedirectToAction(nameof(Vuelos), new
                {
                    mensajeError = "No se pueden generar vuelos para fechas que ya pasaron."
                });
            }
            if (hasta < desde || (hasta - desde).TotalDays > 366)
            {
                return RedirectToAction(nameof(Vuelos), new
                {
                    mensajeError = "El rango de fechas para generar vuelos debe ser válido y no mayor a 366 días."
                });
            }

            var rutasActivas = await _mongo.Rutas.Find(r => r.activa).ToListAsync();
            var vuelosExistentes = await _mongo.Vuelos.Find(Builders<Vuelo>.Filter.Empty).ToListAsync();
            var existentesSet = vuelosExistentes
                .Select(v => (v.frecuencia.idSql, v.fechaOperacion.Date))
                .ToHashSet();

            var aeronavesDisponibles = await _mongo.Aeronaves.Find(a => a.estado == "DISPONIBLE").SortBy(a => a.matricula).ToListAsync();
            int nextIdSql = await _mongo.ObtenerSiguienteIdSqlAsync(_mongo.Vuelos, v => v.idSql);
            int generados = 0;

            for (var fecha = desde; fecha <= hasta; fecha = fecha.AddDays(1))
            {
                int dia = ((int)fecha.DayOfWeek + 6) % 7 + 1;
                var fechaUtc = DateTime.SpecifyKind(fecha, DateTimeKind.Utc);

                foreach (var ruta in rutasActivas)
                {
                    foreach (var freq in ruta.frecuencias.Where(f => f.activa && f.diaSemana == dia).OrderBy(f => f.horaSalida))
                    {
                        if (existentesSet.Contains((freq.idSql, fecha))) continue;

                        Aeronave? aeroLibre = null;
                        var sal = TimeSpan.Parse(freq.horaSalida);
                        var lle = TimeSpan.Parse(freq.horaLlegada);

                        // DP-10: Si es continuación de escala fija 1h en GYE, priorizar la misma aeronave del tramo previo
                        if (ruta.origen.codigoIATA == "GYE" && (ruta.destino.codigoIATA == "GPS" || ruta.destino.codigoIATA == "UIO"))
                        {
                            var previoMismoBloque = vuelosExistentes.FirstOrDefault(o =>
                                o.fechaOperacion.Date == fecha &&
                                o.estado != "CANCELADO" &&
                                o.aeronave != null &&
                                EsContinuacionEscalaGYE(
                                    o.ruta.origen.codigoIATA, o.ruta.destino.codigoIATA, TimeSpan.Parse(o.frecuencia.horaLlegada),
                                    ruta.origen.codigoIATA, ruta.destino.codigoIATA, sal));

                            if (previoMismoBloque != null)
                            {
                                aeroLibre = aeronavesDisponibles.FirstOrDefault(a => a._id == previoMismoBloque.aeronave!.aeronaveId);
                            }
                        }

                        if (aeroLibre == null)
                        {
                            foreach (var aero in aeronavesDisponibles)
                            {
                                bool cruzado = vuelosExistentes.Any(o =>
                                    o.aeronave?.aeronaveId == aero._id &&
                                    o.fechaOperacion.Date == fecha &&
                                    o.estado != "CANCELADO" &&
                                    TienenConflictoTurnaroundDP03(
                                        o.ruta.origen.codigoIATA, o.ruta.destino.codigoIATA,
                                        TimeSpan.Parse(o.frecuencia.horaSalida), TimeSpan.Parse(o.frecuencia.horaLlegada),
                                        ruta.origen.codigoIATA, ruta.destino.codigoIATA, sal, lle));

                                if (!cruzado)
                                {
                                    aeroLibre = aero;
                                    break;
                                }
                            }
                        }

                        var nuevo = new Vuelo
                        {
                            _id = ObjectId.GenerateNewId().ToString(),
                            idSql = nextIdSql++,
                            fechaOperacion = fechaUtc,
                            estado = "PROGRAMADO",
                            ruta = new RutaVuelo
                            {
                                rutaId = ruta._id,
                                tarifaReferencial = ruta.tarifaReferencial,
                                origen = ruta.origen,
                                destino = ruta.destino
                            },
                            frecuencia = new FrecuenciaVuelo
                            {
                                idSql = freq.idSql,
                                diaSemana = freq.diaSemana,
                                horaSalida = freq.horaSalida,
                                horaLlegada = freq.horaLlegada
                            },
                            aeronave = aeroLibre == null ? null : new AeronaveVuelo
                            {
                                aeronaveId = aeroLibre._id,
                                matricula = aeroLibre.matricula,
                                modelo = aeroLibre.modelo.nombre,
                                fabricante = aeroLibre.modelo.fabricante,
                                capacidadAsientos = aeroLibre.modelo.capacidadAsientos
                            }
                        };

                        await _mongo.Vuelos.InsertOneAsync(nuevo);
                        vuelosExistentes.Add(nuevo);
                        existentesSet.Add((freq.idSql, fecha));
                        generados++;
                    }
                }
            }

            var mensajeExito = generados > 0
                ? $"Se generaron {generados} vuelos respetando los días de operación de las frecuencias."
                : "No había nuevos vuelos por generar en el rango indicado.";

            return RedirectToAction(nameof(Vuelos), new
            {
                fechaDesde = desde.ToString("yyyy-MM-dd"),
                fechaHasta = hasta.ToString("yyyy-MM-dd"),
                mensajeExito
            });
        }

        [HttpGet]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> CrearVuelo()
        {
            var form = new Vuelo { fechaOperacion = DateTime.Today, estado = "PROGRAMADO" };
            await CargarListasVueloAsync(form);
            return View(form);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoCreate")]
        public async Task<IActionResult> CrearVuelo([Bind("frecuenciaIdSql,fechaOperacion,aeronaveId,estado")] Vuelo form)
        {
            Vuelo? vuelo = null;
            if (ModelState.IsValid)
            {
                vuelo = await ArmarVueloValidadoAsync(form, null);
            }

            if (!ModelState.IsValid || vuelo == null)
            {
                await CargarListasVueloAsync(form);
                return View(form);
            }

            try
            {
                vuelo.idSql = await _mongo.ObtenerSiguienteIdSqlAsync(_mongo.Vuelos, v => v.idSql);
                await _mongo.Vuelos.InsertOneAsync(vuelo);
                return RedirectToAction(nameof(Vuelos), new
                {
                    mensajeExito = $"Vuelo {vuelo.CodigoVuelo} creado correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongoVuelo(ex));
                await CargarListasVueloAsync(form);
                return View(form);
            }
        }

        [HttpGet]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> EditarVuelo(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();
            var vuelo = await _mongo.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null) return NotFound();

            vuelo.frecuenciaIdSql = vuelo.frecuencia.idSql;
            vuelo.aeronaveId = vuelo.aeronave?.aeronaveId;
            vuelo.fechaOperacion = vuelo.fechaOperacion.Date;

            await CargarListasVueloAsync(vuelo);
            return View(vuelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoEdit")]
        public async Task<IActionResult> EditarVuelo(string id, [Bind("_id,frecuenciaIdSql,fechaOperacion,aeronaveId,estado")] Vuelo form)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _) || id != form._id) return NotFound();
            var original = await _mongo.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (original == null) return NotFound();

            if (original.estado == "COMPLETADO")
            {
                ModelState.AddModelError(string.Empty, "No se pueden modificar vuelos en estado COMPLETADO.");
                await CargarListasVueloAsync(form);
                return View(form);
            }

            Vuelo? vuelo = null;
            if (ModelState.IsValid)
            {
                vuelo = await ArmarVueloValidadoAsync(form, original);
            }

            if (!ModelState.IsValid || vuelo == null)
            {
                await CargarListasVueloAsync(form);
                return View(form);
            }

            try
            {
                await _mongo.Vuelos.ReplaceOneAsync(v => v._id == id, vuelo);
                return RedirectToAction(nameof(Vuelos), new
                {
                    mensajeExito = $"Vuelo {vuelo.CodigoVuelo} actualizado correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongoVuelo(ex));
                await CargarListasVueloAsync(form);
                return View(form);
            }
        }

        [HttpGet]
        [Authorize(Policy = "PermisoView")]
        public async Task<IActionResult> DetalleVuelo(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var vuelo = await _mongo.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null) return NotFound();

            var asignaciones = await _mongo.ObtenerAsignacionesQueOcupanAsync(
                Builders<Asignacion>.Filter.Eq(a => a.vueloId, id));

            Aeronave? aeronave = null;
            if (vuelo.aeronave != null)
            {
                aeronave = await _mongo.Aeronaves.Find(a => a._id == vuelo.aeronave.aeronaveId).FirstOrDefaultAsync();
            }

            vuelo.CalcularAsientos(aeronave, asignaciones);
            return View(vuelo);
        }

        [HttpGet]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> EliminarVuelo(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var vuelo = await _mongo.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null) return NotFound();

            return View(vuelo);
        }

        [HttpPost, ActionName("EliminarVuelo")]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "PermisoDelete")]
        public async Task<IActionResult> EliminarVueloConfirmado(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _)) return NotFound();

            var vuelo = await _mongo.Vuelos.Find(v => v._id == id).FirstOrDefaultAsync();
            if (vuelo == null) return NotFound();

            var tieneAsignaciones = await _mongo.Asignaciones.Find(a => a.vueloId == id).AnyAsync();
            var enItinerario = await _mongo.Itinerarios
                .Find(Builders<Itinerario>.Filter.ElemMatch(i => i.tramos, t => t.vueloId == id))
                .AnyAsync();

            if (tieneAsignaciones || enItinerario)
            {
                ModelState.AddModelError(string.Empty, "No se puede eliminar: el vuelo tiene asientos asignados o forma parte de un itinerario.");
                return View("EliminarVuelo", vuelo);
            }

            try
            {
                await _mongo.Vuelos.DeleteOneAsync(v => v._id == id);
                return RedirectToAction(nameof(Vuelos), new
                {
                    mensajeExito = $"Vuelo {vuelo.CodigoVuelo} eliminado correctamente."
                });
            }
            catch (MongoWriteException ex)
            {
                ModelState.AddModelError(string.Empty, MensajeMongoVuelo(ex));
                return View("EliminarVuelo", vuelo);
            }
        }

        private async Task CargarListasVueloAsync(Vuelo form)
        {
            var rutas = await _mongo.Rutas.Find(Builders<Ruta>.Filter.Empty).ToListAsync();
            var frecuencias = rutas
                .SelectMany(r => r.frecuencias.Select(f => new { r, f }))
                .OrderBy(x => x.f.diaSemana).ThenBy(x => x.f.horaSalida)
                .Select(x => new SelectListItem
                {
                    Value = x.f.idSql.ToString(),
                    Text = $"{x.r.origen.codigoIATA} → {x.r.destino.codigoIATA} · {DiasSemana[x.f.diaSemana]} · {x.f.horaSalida[..5]} - {x.f.horaLlegada[..5]}"
                           + (x.f.activa && x.r.activa ? "" : " (inactiva)"),
                    Selected = form.frecuenciaIdSql == x.f.idSql
                })
                .ToList();
            form.ListaFrecuencias = frecuencias;

            var aeronaves = await _mongo.Aeronaves.Find(Builders<Aeronave>.Filter.Empty).SortBy(a => a.matricula).ToListAsync();
            var listaAeronaves = new List<SelectListItem> { new("Sin asignar", "") };
            listaAeronaves.AddRange(aeronaves.Select(a => new SelectListItem
            {
                Value = a._id,
                Text = $"{a.matricula} · {a.modelo.fabricante} {a.modelo.nombre}" + (a.estado == "DISPONIBLE" ? "" : " (no disponible)"),
                Selected = form.aeronaveId == a._id
            }));
            form.ListaAeronaves = listaAeronaves;

            var estados = await _mongo.Catalogos.Find(c => c.tipo == "EstadoVuelo").SortBy(c => c.descripcion).ToListAsync();
            form.ListaEstados = estados.Select(e => new SelectListItem(e.descripcion, e.codigo, e.codigo == form.estado)).ToList();
        }

        private async Task<Vuelo?> ArmarVueloValidadoAsync(Vuelo form, Vuelo? original)
        {
            var ruta = await _mongo.Rutas
                .Find(Builders<Ruta>.Filter.ElemMatch(r => r.frecuencias, f => f.idSql == form.frecuenciaIdSql))
                .FirstOrDefaultAsync();

            if (ruta == null)
            {
                ModelState.AddModelError(nameof(Vuelo.frecuenciaIdSql), "Seleccione una frecuencia válida.");
                return null;
            }

            var frecuencia = ruta.frecuencias.First(f => f.idSql == form.frecuenciaIdSql);
            var fecha = DateTime.SpecifyKind(form.fechaOperacion.Date, DateTimeKind.Utc);

            if (original == null && fecha.Date < DateTime.Today)
            {
                ModelState.AddModelError(nameof(Vuelo.fechaOperacion),
                    "No se pueden programar nuevos vuelos en fechas que ya pasaron.");
            }

            int dia = ((int)fecha.DayOfWeek + 6) % 7 + 1;
            if (dia != frecuencia.diaSemana)
            {
                ModelState.AddModelError(nameof(Vuelo.fechaOperacion),
                    $"La fecha cae {DiasSemana[dia]}, pero esta frecuencia opera los {DiasSemana[frecuencia.diaSemana]}.");
            }

            if (original == null && (!frecuencia.activa || !ruta.activa))
            {
                ModelState.AddModelError(nameof(Vuelo.frecuenciaIdSql), "La ruta o la frecuencia está inactiva.");
            }

            var estadoValido = await _mongo.Catalogos.Find(c => c.tipo == "EstadoVuelo" && c.codigo == form.estado).AnyAsync();
            if (!estadoValido)
            {
                ModelState.AddModelError(nameof(Vuelo.estado), "Seleccione un estado válido.");
            }

            var filtroDuplicado = Builders<Vuelo>.Filter.Eq(v => v.frecuencia.idSql, frecuencia.idSql)
                                & Builders<Vuelo>.Filter.Eq(v => v.fechaOperacion, fecha);
            if (original != null) filtroDuplicado &= Builders<Vuelo>.Filter.Ne(v => v._id, original._id);
            if (await _mongo.Vuelos.Find(filtroDuplicado).AnyAsync())
            {
                ModelState.AddModelError(nameof(Vuelo.fechaOperacion), "Ya existe un vuelo de esta frecuencia en esa fecha.");
            }

            Aeronave? aeronave = null;
            if (!string.IsNullOrEmpty(form.aeronaveId))
            {
                if (ObjectId.TryParse(form.aeronaveId, out _))
                {
                    aeronave = await _mongo.Aeronaves.Find(a => a._id == form.aeronaveId).FirstOrDefaultAsync();
                }

                if (aeronave == null)
                {
                    ModelState.AddModelError(nameof(Vuelo.aeronaveId), "Seleccione una aeronave válida.");
                }
                else
                {
                    bool cambiaAeronave = original?.aeronave?.aeronaveId != aeronave._id;
                    if (cambiaAeronave && aeronave.estado != "DISPONIBLE")
                    {
                        ModelState.AddModelError(nameof(Vuelo.aeronaveId), "La aeronave seleccionada no está disponible.");
                    }

                    if (form.estado != "CANCELADO")
                    {
                        var filtroMismoDia = Builders<Vuelo>.Filter.Eq(v => v.aeronave!.aeronaveId, aeronave._id)
                                           & Builders<Vuelo>.Filter.Eq(v => v.fechaOperacion, fecha)
                                           & Builders<Vuelo>.Filter.Ne(v => v.estado, "CANCELADO");
                        if (original != null) filtroMismoDia &= Builders<Vuelo>.Filter.Ne(v => v._id, original._id);

                        var mismoDia = await _mongo.Vuelos.Find(filtroMismoDia).ToListAsync();
                        var salida = TimeSpan.Parse(frecuencia.horaSalida);
                        var llegada = TimeSpan.Parse(frecuencia.horaLlegada);

                        var cruce = mismoDia.FirstOrDefault(o =>
                            TienenConflictoTurnaroundDP03(
                                o.ruta.origen.codigoIATA, o.ruta.destino.codigoIATA,
                                TimeSpan.Parse(o.frecuencia.horaSalida), TimeSpan.Parse(o.frecuencia.horaLlegada),
                                ruta.origen.codigoIATA, ruta.destino.codigoIATA, salida, llegada));

                        if (cruce != null)
                        {
                            ModelState.AddModelError(nameof(Vuelo.aeronaveId),
                                $"Conflicto operativo (mínimo 2 h entre vuelos): {aeronave.matricula} ya tiene el vuelo {cruce.RutaTexto} ({cruce.HorarioTexto}) ese día.");
                        }
                    }
                }
            }

            if (original != null)
            {
                bool cambiaProgramacion = original.frecuencia.idSql != frecuencia.idSql || original.fechaOperacion.Date != fecha.Date;
                bool quitaAeronave = original.aeronave != null && aeronave == null;

                if ((cambiaProgramacion || quitaAeronave) && await _mongo.Asignaciones.Find(a => a.vueloId == original._id).AnyAsync())
                {
                    ModelState.AddModelError(string.Empty,
                        "El vuelo tiene asientos asignados: no se puede cambiar su frecuencia o fecha, ni quitarle la aeronave.");
                }
            }

            if (!ModelState.IsValid) return null;

            return new Vuelo
            {
                _id = original?._id ?? ObjectId.GenerateNewId().ToString(),
                idSql = original?.idSql ?? 0,
                fechaOperacion = fecha,
                estado = form.estado,
                ruta = new RutaVuelo
                {
                    rutaId = ruta._id,
                    tarifaReferencial = ruta.tarifaReferencial,
                    origen = ruta.origen,
                    destino = ruta.destino
                },
                frecuencia = new FrecuenciaVuelo
                {
                    idSql = frecuencia.idSql,
                    diaSemana = frecuencia.diaSemana,
                    horaSalida = frecuencia.horaSalida,
                    horaLlegada = frecuencia.horaLlegada
                },
                aeronave = aeronave == null ? null : new AeronaveVuelo
                {
                    aeronaveId = aeronave._id,
                    matricula = aeronave.matricula,
                    modelo = aeronave.modelo.nombre,
                    fabricante = aeronave.modelo.fabricante,
                    capacidadAsientos = aeronave.modelo.capacidadAsientos
                }
            };
        }

        private static bool EsContinuacionEscalaGYE(
            string origA, string destA, TimeSpan lleA,
            string origB, string destB, TimeSpan salB)
        {
            bool esContinuacion =
                (origA == "UIO" && destA == "GYE" && origB == "GYE" && destB == "GPS") ||
                (origA == "GPS" && destA == "GYE" && origB == "GYE" && destB == "UIO");
            return esContinuacion && salB - lleA == TimeSpan.FromHours(1);
        }

        private static bool TienenConflictoTurnaroundDP03(
            string origA, string destA, TimeSpan salA, TimeSpan lleA,
            string origB, string destB, TimeSpan salB, TimeSpan lleB)
        {
            if (salA < lleB && salB < lleA) return true;

            if (lleA <= salB)
            {
                if (EsContinuacionEscalaGYE(origA, destA, lleA, origB, destB, salB)) return false;
                return (salB - lleA) < TimeSpan.FromHours(2);
            }

            if (lleB <= salA)
            {
                if (EsContinuacionEscalaGYE(origB, destB, lleB, origA, destA, salA)) return false;
                return (salA - lleB) < TimeSpan.FromHours(2);
            }

            return true;
        }

        private static List<string> DetectarConflictosAeronaves(List<Vuelo> vuelos)
        {
            var conflictos = new List<string>();
            var activos = vuelos.Where(v => v.aeronave != null && v.estado != "CANCELADO").ToList();
            var grupos = activos.GroupBy(v => new { v.aeronave!.aeronaveId, Fecha = v.fechaOperacion.Date });

            foreach (var g in grupos)
            {
                var lista = g.OrderBy(v => v.frecuencia.horaSalida).ToList();
                for (int i = 0; i < lista.Count - 1; i++)
                {
                    var a = lista[i];
                    var b = lista[i + 1];
                    if (TienenConflictoTurnaroundDP03(
                        a.ruta.origen.codigoIATA, a.ruta.destino.codigoIATA,
                        TimeSpan.Parse(a.frecuencia.horaSalida), TimeSpan.Parse(a.frecuencia.horaLlegada),
                        b.ruta.origen.codigoIATA, b.ruta.destino.codigoIATA,
                        TimeSpan.Parse(b.frecuencia.horaSalida), TimeSpan.Parse(b.frecuencia.horaLlegada)))
                    {
                        conflictos.Add($"{a.aeronave!.matricula} el {a.FechaTexto}: {a.CodigoVuelo} ({a.HorarioTexto}) incumple solape o ventana mínima de 2h con {b.CodigoVuelo} ({b.HorarioTexto}).");
                    }
                }
            }
            return conflictos;
        }

        private static string MensajeMongoVuelo(MongoWriteException ex)
        {
            if (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
                return "MongoDB rechazó el vuelo: ya existe un documento con la misma clave única.";
            if (ex.WriteError?.Code == 121)
                return "MongoDB rechazó el vuelo: el documento no cumple el esquema de validación ($jsonSchema).";
            return "Error al guardar en MongoDB: " + ex.Message;
        }
    }
}
