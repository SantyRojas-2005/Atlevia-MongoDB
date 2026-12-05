using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using MoldeMVC_Core.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    public partial class ReservasController
    {
        // Evita que dos confirmaciones simultáneas ocupen el mismo asiento (sección crítica de Confirmar)
        private static readonly SemaphoreSlim BloqueoConfirmacionAsientos = new(1, 1);

        // Selección de vuelo y asiento
        [HttpGet]
        public async Task<IActionResult> SeleccionAsiento(
            string id,
            string? itinerarioId,
            string? tramo2Id,
            int pasajeros = 1,
            string? mensajeError = null)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            if (string.IsNullOrWhiteSpace(id) || !ObjectId.TryParse(id, out _))
            {
                return RedirectToAction("Buscar", "Vuelos", new { mensaje = "Vuelo inválido para reserva." });
            }

            pasajeros = Math.Clamp(pasajeros, 1, 7);
            var (tramos, errorTramos) = await CargarTramosParaReservaAsync(id, itinerarioId, tramo2Id);
            if (!string.IsNullOrWhiteSpace(errorTramos) || tramos.Count == 0)
            {
                return RedirectToAction("Buscar", "Vuelos", new { mensaje = errorTramos ?? "No se encontró el vuelo seleccionado." });
            }

            if (tramos.Any(t => t.EsPasado))
            {
                return RedirectToAction("Buscar", "Vuelos", new { mensaje = "No se puede ingresar a un vuelo cuya fecha y hora de salida ya pasaron." });
            }

            var reservaModelo = await ArmarSeleccionAsientoReservaAsync(tramos, id, itinerarioId, pasajeros);
            if (!string.IsNullOrWhiteSpace(mensajeError))
            {
                reservaModelo.MensajeError = mensajeError;
            }
            return View(reservaModelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SeleccionAsiento(
            string vueloPrincipalId,
            string? itinerarioId,
            string? tramo2Id,
            int pasajerosCount,
            List<string> seleccionKeys,
            List<int> seleccionAsientos)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            if (string.IsNullOrWhiteSpace(vueloPrincipalId) || !ObjectId.TryParse(vueloPrincipalId, out _))
            {
                return RedirectToAction("Buscar", "Vuelos");
            }

            pasajerosCount = Math.Clamp(pasajerosCount, 1, 7);
            var (tramos, errorTramos) = await CargarTramosParaReservaAsync(vueloPrincipalId, itinerarioId, tramo2Id);
            if (!string.IsNullOrWhiteSpace(errorTramos) || tramos.Count == 0)
            {
                return RedirectToAction("Buscar", "Vuelos", new { mensaje = errorTramos ?? "No se encontró el vuelo seleccionado." });
            }

            if (tramos.Any(t => t.EsPasado))
            {
                return RedirectToAction("Buscar", "Vuelos", new { mensaje = "No se puede reservar un vuelo cuya fecha y hora de salida ya pasaron." });
            }

            var mapaSeleccion = new Dictionary<string, int>();
            for (int i = 0; i < Math.Min(seleccionKeys?.Count ?? 0, seleccionAsientos?.Count ?? 0); i++)
            {
                if (!string.IsNullOrWhiteSpace(seleccionKeys![i]) && seleccionAsientos![i] >= 1 && seleccionAsientos[i] <= 7)
                {
                    mapaSeleccion[seleccionKeys[i]] = seleccionAsientos[i];
                }
            }

            var (valido, error) = await ValidarSeleccionAsientosAsync(tramos, pasajerosCount, mapaSeleccion);
            if (!valido)
            {
                var reservaError = await ArmarSeleccionAsientoReservaAsync(tramos, vueloPrincipalId, itinerarioId, pasajerosCount);
                reservaError.MensajeError = error;
                return View(reservaError);
            }

            var sesion = new ReservaEnCursoSession
            {
                VueloPrincipalId = vueloPrincipalId,
                ItinerarioId = itinerarioId,
                EsEscala = tramos.Count > 1,
                TramoVueloIds = tramos.Select(t => t._id).ToList(),
                PasajerosCount = pasajerosCount,
                AsientosPorPasajeroTramo = mapaSeleccion
            };

            GuardarSesionReserva(sesion);
            return RedirectToAction(nameof(Pasajeros));
        }

        // Registro de datos del pasajero
        [HttpGet]
        public async Task<IActionResult> Pasajeros()
        {
            var sesion = LeerSesionReserva();
            if (sesion == null || sesion.TramoVueloIds.Count == 0)
            {
                return RedirectToAction("Buscar", "Vuelos", new { mensaje = "Seleccione primero un vuelo y sus asientos." });
            }

            var reservaModelo = await ArmarPasajerosReservaAsync(sesion);
            if (reservaModelo.Tramos.Any(t => t.EsPasado))
            {
                LimpiarSesionReserva();
                return RedirectToAction("Buscar", "Vuelos", new { mensaje = "El vuelo seleccionado ya pasó su fecha u hora de salida." });
            }

            return View(reservaModelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Pasajeros(Reserva form)
        {
            var sesion = LeerSesionReserva();
            if (sesion == null || sesion.TramoVueloIds.Count == 0)
            {
                return RedirectToAction("Buscar", "Vuelos", new { mensaje = "Su selección temporal expiró. Seleccione el vuelo nuevamente." });
            }

            var tramos = await _mongo.Vuelos
                .Find(Builders<Vuelo>.Filter.In(v => v._id, sesion.TramoVueloIds))
                .ToListAsync();
            tramos = sesion.TramoVueloIds.Select(id => tramos.First(v => v._id == id)).ToList();

            if (tramos.Any(t => t.EsPasado))
            {
                LimpiarSesionReserva();
                return RedirectToAction("Buscar", "Vuelos", new { mensaje = "El vuelo seleccionado ya pasó su fecha u hora de salida." });
            }

            var errores = await ValidarPasajerosEnServidorAsync(form.PasajerosFormulario, sesion.TramoVueloIds);
            if (errores.Count > 0)
            {
                foreach (var err in errores)
                {
                    ModelState.AddModelError(err.Key, err.Value);
                }
            }

            if (!ModelState.IsValid)
            {
                var reservaErr = await ArmarPasajerosReservaAsync(sesion, form.PasajerosFormulario);
                reservaErr.MensajeError = "Revise los campos marcados antes de continuar.";
                return View(reservaErr);
            }

            for (int i = 0; i < form.PasajerosFormulario.Count; i++)
            {
                var p = form.PasajerosFormulario[i];
                p.AsientosResumen = ConstruirResumenAsientosPasajero(sesion, i, tramos);
                p.tipoDocumento = new TipoDocumento
                {
                    codigo = p.tipoDocumentoCodigo,
                    descripcion = p.tipoDocumentoCodigo == "PASAPORTE" ? "Pasaporte" : "Cédula de identidad"
                };
            }
            sesion.Pasajeros = form.PasajerosFormulario;
            GuardarSesionReserva(sesion);

            return RedirectToAction(nameof(Confirmar));
        }

        // Resumen y confirmación de reserva
        [HttpGet]
        public async Task<IActionResult> Confirmar()
        {
            var sesion = LeerSesionReserva();
            if (sesion == null || sesion.Pasajeros.Count != sesion.PasajerosCount)
            {
                return RedirectToAction("Buscar", "Vuelos", new { mensaje = "Complete primero la selección de asientos y pasajeros." });
            }

            var reservaModelo = await ArmarConfirmarReservaAsync(sesion);
            if (reservaModelo.Tramos.Any(t => t.EsPasado))
            {
                LimpiarSesionReserva();
                return RedirectToAction("Buscar", "Vuelos", new { mensaje = "El vuelo seleccionado ya pasó su fecha u hora de salida." });
            }

            return View(reservaModelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Confirmar(Reserva form)
        {
            await _mongo.ExpirarReservasVencidasAsync();

            var sesion = LeerSesionReserva();
            if (sesion == null || sesion.Pasajeros.Count != sesion.PasajerosCount)
            {
                return RedirectToAction("Buscar", "Vuelos", new { mensaje = "Su sesión de reserva expiró. Inicie nuevamente." });
            }

            if (!form.AceptaCondiciones)
            {
                ModelState.AddModelError(nameof(Reserva.AceptaCondiciones),
                    "Debe aceptar las condiciones de la reserva.");
                var reservaCond = await ArmarConfirmarReservaAsync(sesion);
                reservaCond.MensajeError = "Debe aceptar las condiciones de la reserva para continuar.";
                return View(reservaCond);
            }

            var tramos = await _mongo.Vuelos
                .Find(Builders<Vuelo>.Filter.In(v => v._id, sesion.TramoVueloIds))
                .ToListAsync();
            tramos = sesion.TramoVueloIds.Select(id => tramos.First(v => v._id == id)).ToList();

            // Sección crítica: se serializan las confirmaciones para que dos usuarios no reserven el mismo asiento a la vez
            // (la BD no define índice único para vuelo + asiento, por lo que el control se hace aquí).
            await BloqueoConfirmacionAsientos.WaitAsync();
            try
            {
                // Revalidación final atómica contra MongoDB antes de registrar
                var (okAsientos, msgAsientos) = await ValidarSeleccionAsientosAsync(tramos, sesion.PasajerosCount, sesion.AsientosPorPasajeroTramo);
                if (!okAsientos)
                {
                    return RedirectToAction(nameof(SeleccionAsiento), new
                    {
                        id = sesion.VueloPrincipalId,
                        itinerarioId = sesion.ItinerarioId,
                        pasajeros = sesion.PasajerosCount,
                        mensajeError = msgAsientos
                    });
                }

                var userId = _userManager.GetUserId(User);
                if (string.IsNullOrEmpty(userId))
                {
                    return Challenge();
                }

                // 1. Upsert de pasajeros en MongoDB
                var catalogosDoc = await _mongo.Catalogos
                    .Find(c => c.tipo == "TipoDocumentoIdentidad")
                    .ToListAsync();

                var pasajerosDb = new List<Pasajero>();
                var siguientePasId = await _mongo.ObtenerSiguienteIdSqlAsync(_mongo.Pasajeros, p => p.idSql);

                foreach (var pItem in sesion.Pasajeros)
                {
                    var docNormalizado = pItem.numeroDocumento.Trim().ToUpperInvariant();
                    var tipoCod = string.IsNullOrWhiteSpace(pItem.tipoDocumentoCodigo)
                        ? pItem.tipoDocumento?.codigo ?? "CEDULA"
                        : pItem.tipoDocumentoCodigo;

                    var existente = await _mongo.Pasajeros
                        .Find(p => p.tipoDocumento.codigo == tipoCod && p.numeroDocumento == docNormalizado)
                        .FirstOrDefaultAsync();

                    if (existente != null)
                    {
                        existente.nombres = pItem.nombres.Trim();
                        existente.apellidos = pItem.apellidos.Trim();
                        existente.fechaNacimiento = pItem.fechaNacimiento.HasValue
                            ? DateTime.SpecifyKind(pItem.fechaNacimiento.Value.Date, DateTimeKind.Utc)
                            : existente.fechaNacimiento;
                        existente.correo = string.IsNullOrWhiteSpace(pItem.correo) ? existente.correo : pItem.correo.Trim();
                        existente.telefono = string.IsNullOrWhiteSpace(pItem.telefono) ? existente.telefono : pItem.telefono.Trim();
                        await _mongo.Pasajeros.ReplaceOneAsync(p => p._id == existente._id, existente);
                        pasajerosDb.Add(existente);
                    }
                    else
                    {
                        var descDoc = catalogosDoc.FirstOrDefault(c => c.codigo == tipoCod)?.descripcion
                            ?? (tipoCod == "PASAPORTE" ? "Pasaporte" : "Cédula de identidad");

                        var nuevo = new Pasajero
                        {
                            _id = ObjectId.GenerateNewId().ToString(),
                            idSql = siguientePasId++,
                            tipoDocumento = new TipoDocumento
                            {
                                codigo = tipoCod,
                                descripcion = descDoc
                            },
                            numeroDocumento = docNormalizado,
                            nombres = pItem.nombres.Trim(),
                            apellidos = pItem.apellidos.Trim(),
                            fechaNacimiento = pItem.fechaNacimiento.HasValue
                                ? DateTime.SpecifyKind(pItem.fechaNacimiento.Value.Date, DateTimeKind.Utc)
                                : null,
                            correo = string.IsNullOrWhiteSpace(pItem.correo) ? null : pItem.correo.Trim(),
                            telefono = string.IsNullOrWhiteSpace(pItem.telefono) ? null : pItem.telefono.Trim(),
                            fechaRegistro = DateTime.UtcNow
                        };
                        await _mongo.Pasajeros.InsertOneAsync(nuevo);
                        pasajerosDb.Add(nuevo);
                    }
                }

                // 2. Insertar Reserva (PENDIENTE, 2 horas de retención — DP-07)
                var siguienteResId = await _mongo.ObtenerSiguienteIdSqlAsync(_mongo.Reservas, r => r.idSql);
                var reserva = new Reserva
                {
                    _id = ObjectId.GenerateNewId().ToString(),
                    idSql = siguienteResId,
                    codigoReserva = $"RV{siguienteResId:D8}",
                    usuarioId = userId,
                    fechaCreacion = DateTime.UtcNow,
                    fechaExpiracion = DateTime.UtcNow.AddHours(2),
                    estado = "PENDIENTE"
                };
                await _mongo.Reservas.InsertOneAsync(reserva);

                // 3. Insertar Asignaciones (PENDIENTE) con compensación ante fallo
                var siguienteAsigId = await _mongo.ObtenerSiguienteIdSqlAsync(_mongo.Asignaciones, a => a.idSql);
                var nuevasAsignaciones = new List<Asignacion>();

                for (int pIdx = 0; pIdx < pasajerosDb.Count; pIdx++)
                {
                    for (int tIdx = 0; tIdx < tramos.Count; tIdx++)
                    {
                        var key = $"{pIdx}_{tIdx}";
                        var numAsiento = sesion.AsientosPorPasajeroTramo[key];
                        nuevasAsignaciones.Add(new Asignacion
                        {
                            _id = ObjectId.GenerateNewId().ToString(),
                            idSql = siguienteAsigId++,
                            reservaId = reserva._id,
                            pasajeroId = pasajerosDb[pIdx]._id,
                            vueloId = tramos[tIdx]._id,
                            numeroAsiento = numAsiento,
                            importeTramo = tramos[tIdx].Precio,
                            estado = "PENDIENTE",
                            fechaAsignacion = DateTime.UtcNow,
                            checkIn = null
                        });
                    }
                }

                try
                {
                    await _mongo.Asignaciones.InsertManyAsync(nuevasAsignaciones);
                }
                catch (Exception)
                {
                    // Compensación: revertir reserva y asignaciones parciales si ocurrió algún fallo
                    await _mongo.Asignaciones.DeleteManyAsync(a => a.reservaId == reserva._id);
                    await _mongo.Reservas.DeleteOneAsync(r => r._id == reserva._id);

                    return RedirectToAction(nameof(SeleccionAsiento), new
                    {
                        id = sesion.VueloPrincipalId,
                        itinerarioId = sesion.ItinerarioId,
                        pasajeros = sesion.PasajerosCount,
                        mensajeError = "Uno de los asientos seleccionados acaba de ser ocupado por otro usuario. Seleccione otro asiento."
                    });
                }

                LimpiarSesionReserva();

                if (string.Equals(form.AccionConfirmacion, "pagar", StringComparison.OrdinalIgnoreCase))
                {
                    return RedirectToAction("Pagar", "Compras", new { id = reserva._id });
                }

                return RedirectToAction("Confirmacion", "Compras", new { id = reserva._id });
            }
            finally
            {
                BloqueoConfirmacionAsientos.Release();
            }
        }

        private void GuardarSesionReserva(ReservaEnCursoSession sesion)
        {
            LimpiarSesionReserva();

            var s = HttpContext.Session;
            s.SetString($"{SessionKeyReserva}:VueloPrincipalId", sesion.VueloPrincipalId ?? string.Empty);
            s.SetString($"{SessionKeyReserva}:ItinerarioId", sesion.ItinerarioId ?? string.Empty);
            s.SetInt32($"{SessionKeyReserva}:EsEscala", sesion.EsEscala ? 1 : 0);
            s.SetInt32($"{SessionKeyReserva}:PasajerosCount", sesion.PasajerosCount);

            s.SetInt32($"{SessionKeyReserva}:TramosCount", sesion.TramoVueloIds.Count);
            for (int i = 0; i < sesion.TramoVueloIds.Count; i++)
            {
                s.SetString($"{SessionKeyReserva}:Tramo:{i}", sesion.TramoVueloIds[i]);
            }

            int idxAsiento = 0;
            foreach (var par in sesion.AsientosPorPasajeroTramo)
            {
                s.SetString($"{SessionKeyReserva}:AsientoKey:{idxAsiento}", par.Key);
                s.SetInt32($"{SessionKeyReserva}:AsientoVal:{idxAsiento}", par.Value);
                idxAsiento++;
            }
            s.SetInt32($"{SessionKeyReserva}:AsientosCount", idxAsiento);

            s.SetInt32($"{SessionKeyReserva}:PasajerosDatosCount", sesion.Pasajeros.Count);
            for (int i = 0; i < sesion.Pasajeros.Count; i++)
            {
                var p = sesion.Pasajeros[i];
                var tipoCod = !string.IsNullOrWhiteSpace(p.tipoDocumentoCodigo)
                    ? p.tipoDocumentoCodigo
                    : p.tipoDocumento?.codigo ?? "CEDULA";
                var tipoDesc = p.tipoDocumento?.descripcion
                    ?? (tipoCod == "PASAPORTE" ? "Pasaporte" : "Cédula de identidad");

                s.SetString($"{SessionKeyReserva}:Pas:{i}:TipoDocCodigo", tipoCod);
                s.SetString($"{SessionKeyReserva}:Pas:{i}:TipoDocDesc", tipoDesc);
                s.SetString($"{SessionKeyReserva}:Pas:{i}:NumeroDocumento", p.numeroDocumento ?? string.Empty);
                s.SetString($"{SessionKeyReserva}:Pas:{i}:Nombres", p.nombres ?? string.Empty);
                s.SetString($"{SessionKeyReserva}:Pas:{i}:Apellidos", p.apellidos ?? string.Empty);
                s.SetString($"{SessionKeyReserva}:Pas:{i}:FechaNacimiento",
                    p.fechaNacimiento.HasValue
                        ? p.fechaNacimiento.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                        : string.Empty);
                s.SetString($"{SessionKeyReserva}:Pas:{i}:Correo", p.correo ?? string.Empty);
                s.SetString($"{SessionKeyReserva}:Pas:{i}:Telefono", p.telefono ?? string.Empty);
                s.SetString($"{SessionKeyReserva}:Pas:{i}:AsientosResumen", p.AsientosResumen ?? string.Empty);
            }
        }

        private ReservaEnCursoSession? LeerSesionReserva()
        {
            var s = HttpContext.Session;
            var vueloPrincipalId = s.GetString($"{SessionKeyReserva}:VueloPrincipalId");
            if (string.IsNullOrEmpty(vueloPrincipalId))
            {
                return null;
            }

            var itinerarioId = s.GetString($"{SessionKeyReserva}:ItinerarioId");
            var sesion = new ReservaEnCursoSession
            {
                VueloPrincipalId = vueloPrincipalId,
                ItinerarioId = string.IsNullOrWhiteSpace(itinerarioId) ? null : itinerarioId,
                EsEscala = (s.GetInt32($"{SessionKeyReserva}:EsEscala") ?? 0) == 1,
                PasajerosCount = s.GetInt32($"{SessionKeyReserva}:PasajerosCount") ?? 1
            };

            int tramosCount = s.GetInt32($"{SessionKeyReserva}:TramosCount") ?? 0;
            for (int i = 0; i < tramosCount; i++)
            {
                var tid = s.GetString($"{SessionKeyReserva}:Tramo:{i}");
                if (!string.IsNullOrWhiteSpace(tid))
                {
                    sesion.TramoVueloIds.Add(tid);
                }
            }

            int asientosCount = s.GetInt32($"{SessionKeyReserva}:AsientosCount") ?? 0;
            for (int i = 0; i < asientosCount; i++)
            {
                var key = s.GetString($"{SessionKeyReserva}:AsientoKey:{i}");
                var val = s.GetInt32($"{SessionKeyReserva}:AsientoVal:{i}");
                if (!string.IsNullOrWhiteSpace(key) && val.HasValue)
                {
                    sesion.AsientosPorPasajeroTramo[key] = val.Value;
                }
            }

            int pasajerosDatosCount = s.GetInt32($"{SessionKeyReserva}:PasajerosDatosCount") ?? 0;
            for (int i = 0; i < pasajerosDatosCount; i++)
            {
                var tipoCod = s.GetString($"{SessionKeyReserva}:Pas:{i}:TipoDocCodigo") ?? "CEDULA";
                var tipoDesc = s.GetString($"{SessionKeyReserva}:Pas:{i}:TipoDocDesc")
                    ?? (tipoCod == "PASAPORTE" ? "Pasaporte" : "Cédula de identidad");
                var fechaTexto = s.GetString($"{SessionKeyReserva}:Pas:{i}:FechaNacimiento");
                DateTime? fechaNac = DateTime.TryParseExact(
                    fechaTexto,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var fParsed)
                    ? fParsed
                    : null;

                var correo = s.GetString($"{SessionKeyReserva}:Pas:{i}:Correo");
                var telefono = s.GetString($"{SessionKeyReserva}:Pas:{i}:Telefono");

                sesion.Pasajeros.Add(new Pasajero
                {
                    tipoDocumentoCodigo = tipoCod,
                    tipoDocumento = new TipoDocumento
                    {
                        codigo = tipoCod,
                        descripcion = tipoDesc
                    },
                    numeroDocumento = s.GetString($"{SessionKeyReserva}:Pas:{i}:NumeroDocumento") ?? string.Empty,
                    nombres = s.GetString($"{SessionKeyReserva}:Pas:{i}:Nombres") ?? string.Empty,
                    apellidos = s.GetString($"{SessionKeyReserva}:Pas:{i}:Apellidos") ?? string.Empty,
                    fechaNacimiento = fechaNac,
                    correo = string.IsNullOrWhiteSpace(correo) ? null : correo,
                    telefono = string.IsNullOrWhiteSpace(telefono) ? null : telefono,
                    AsientosResumen = s.GetString($"{SessionKeyReserva}:Pas:{i}:AsientosResumen") ?? string.Empty
                });
            }

            return sesion;
        }

        private void LimpiarSesionReserva()
        {
            var s = HttpContext.Session;
            var prefijo = $"{SessionKeyReserva}:";
            var claves = s.Keys
                .Where(k => k == SessionKeyReserva || k.StartsWith(prefijo, StringComparison.Ordinal))
                .ToList();
            foreach (var clave in claves)
            {
                s.Remove(clave);
            }
        }
    }
}
