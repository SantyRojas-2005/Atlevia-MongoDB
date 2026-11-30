using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Models;
using MoldeMVC_Core.Roles;
using MongoDB.Driver;

namespace MoldeMVC_Core.Controllers
{
    [Authorize(Policy = "SoloAdministrativos")]
    public partial class GestionUsuariosPermisosController : Controller
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly AerolineaMongoContext _mongo;

        public GestionUsuariosPermisosController(
            UserManager<IdentityUser> userManager,
            RoleManager<IdentityRole> roleManager,
            AerolineaMongoContext mongo)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _mongo = mongo;
        }

        // Apartado obligatorio: GESTIÓN DE USUARIOS Y PERMISOS
        [HttpGet]
        public async Task<IActionResult> Index(
            string tab = "usuarios",
            string? buscar = null,
            string rolFiltro = "Todos",
            string? mensajeExito = null,
            string? mensajeError = null)
        {
            var esSuper = User.IsInRole(RolesUsuarios.RolSuperUsuario);
            var usuarioActualId = _userManager.GetUserId(User);

            var usuariosIdentity = await _userManager.Users.OrderBy(u => u.UserName).ToListAsync();
            var rolesIdentity = await _roleManager.Roles.OrderBy(r => r.Name).ToListAsync();
            var reservas = await _mongo.Reservas.Find(Builders<Reserva>.Filter.Empty).ToListAsync();

            var usuariosItems = new List<UsuarioSistema>();
            foreach (var u in usuariosIdentity)
            {
                var rolesU = (await _userManager.GetRolesAsync(u)).ToList();

                if (!string.IsNullOrWhiteSpace(buscar))
                {
                    var q = buscar.Trim().ToLowerInvariant();
                    if (!((u.UserName?.ToLowerInvariant().Contains(q) ?? false) ||
                          (u.Email?.ToLowerInvariant().Contains(q) ?? false)))
                    {
                        continue;
                    }
                }

                if (!string.IsNullOrWhiteSpace(rolFiltro) && rolFiltro != "Todos" &&
                    !rolesU.Contains(rolFiltro))
                {
                    continue;
                }

                usuariosItems.Add(new UsuarioSistema
                {
                    Id = u.Id,
                    UserName = u.UserName ?? string.Empty,
                    Email = u.Email ?? string.Empty,
                    PhoneNumber = u.PhoneNumber,
                    RolesAsignados = rolesU,
                    RolPrincipal = rolesU.FirstOrDefault() ?? RolesUsuarios.RolCliente,
                    Bloqueado = u.LockoutEnd.HasValue && u.LockoutEnd.Value > DateTimeOffset.UtcNow,
                    CantidadReservas = reservas.Count(r => r.usuarioId == u.Id),
                    EsUsuarioActual = u.Id == usuarioActualId
                });
            }

            var rolesItems = new List<RolSistema>();
            foreach (var r in rolesIdentity)
            {
                var claims = await _roleManager.GetClaimsAsync(r);
                var permisos = claims
                    .Where(c => c.Type == RolesUsuarios.TipoClaimPermiso)
                    .Select(c => c.Value)
                    .ToList();
                var enRol = await _userManager.GetUsersInRoleAsync(r.Name!);

                rolesItems.Add(new RolSistema
                {
                    Id = r.Id,
                    Nombre = r.Name!,
                    EsRolSistema = RolesUsuarios.RolesFuncionales.Contains(r.Name!),
                    UsuariosAsignados = enRol.Count,
                    Permisos = permisos
                });
            }

            var filtroLista = new List<SelectListItem> { new("Todos", "Todos") };
            filtroLista.AddRange(rolesIdentity.Select(r => new SelectListItem(r.Name!, r.Name!)));

            var modelo = new UsuarioSistema
            {
                TabActivo = string.IsNullOrWhiteSpace(tab) ? "usuarios" : tab.ToLowerInvariant(),
                FiltroBuscar = buscar,
                FiltroRol = rolFiltro,
                EsSuperUsuario = esSuper,
                RolesFiltroLista = filtroLista,
                ListadoUsuarios = usuariosItems,
                ListadoRoles = rolesItems,
                PermisosDisponibles = RolesUsuarios.PermisosDisponibles.ToList(),
                MensajeExito = mensajeExito,
                MensajeError = mensajeError
            };

            return View(modelo);
        }

        [HttpGet]
        public async Task<IActionResult> CrearUsuario()
        {
            var esSuper = User.IsInRole(RolesUsuarios.RolSuperUsuario);
            var modelo = new UsuarioSistema
            {
                RolSeleccionado = RolesUsuarios.RolCliente,
                EsSuperUsuario = esSuper,
                RolesDisponibles = await ObtenerRolesPermitidosAsync(esSuper)
            };
            return View(modelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CrearUsuario(UsuarioSistema form)
        {
            var esSuper = User.IsInRole(RolesUsuarios.RolSuperUsuario);
            form.EsSuperUsuario = esSuper;
            form.RolesDisponibles = await ObtenerRolesPermitidosAsync(esSuper);

            if (string.IsNullOrWhiteSpace(form.Password))
            {
                ModelState.AddModelError(nameof(form.Password), "La contraseña es obligatoria al crear un usuario.");
            }

            if (!PuedeGestionarRol(esSuper, form.RolSeleccionado))
            {
                ModelState.AddModelError(nameof(form.RolSeleccionado),
                    "Un Administrador únicamente puede asignar los roles Counter o Cliente. Solo el SuperUsuario puede asignar roles elevados.");
            }

            if (!ModelState.IsValid)
            {
                return View(form);
            }

            if (await _userManager.FindByNameAsync(form.UserName.Trim()) != null)
            {
                ModelState.AddModelError(nameof(form.UserName), "El nombre de usuario ya está registrado.");
                return View(form);
            }

            if (await _userManager.FindByEmailAsync(form.Email.Trim()) != null)
            {
                ModelState.AddModelError(nameof(form.Email), "El correo electrónico ya está registrado.");
                return View(form);
            }

            var user = new IdentityUser
            {
                UserName = form.UserName.Trim(),
                Email = form.Email.Trim(),
                PhoneNumber = string.IsNullOrWhiteSpace(form.PhoneNumber) ? null : form.PhoneNumber.Trim(),
                EmailConfirmed = true,
                LockoutEnabled = true
            };

            var createResult = await _userManager.CreateAsync(user, form.Password!);
            if (!createResult.Succeeded)
            {
                foreach (var err in createResult.Errors)
                {
                    ModelState.AddModelError(string.Empty, err.Description);
                }
                return View(form);
            }

            await _userManager.AddToRoleAsync(user, form.RolSeleccionado);
            if (form.BloquearCuenta)
            {
                await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddYears(100));
            }

            return RedirectToAction(nameof(Index), new
            {
                mensajeExito = $"Usuario '{user.UserName}' creado con rol '{form.RolSeleccionado}'."
            });
        }

        [HttpGet]
        public async Task<IActionResult> EditarUsuario(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var user = await _userManager.FindByIdAsync(id);
            if (user == null) return NotFound();

            var esSuper = User.IsInRole(RolesUsuarios.RolSuperUsuario);
            var rolesU = await _userManager.GetRolesAsync(user);
            var rolActual = rolesU.FirstOrDefault() ?? RolesUsuarios.RolCliente;

            if (!esSuper && (rolActual == RolesUsuarios.RolSuperUsuario || rolActual == RolesUsuarios.RolAdministrador))
            {
                return RedirectToAction(nameof(Index), new
                {
                    mensajeError = "Solo el SuperUsuario puede modificar cuentas con rol Administrador o SuperUsuario."
                });
            }

            var modelo = new UsuarioSistema
            {
                Id = user.Id,
                UserName = user.UserName ?? string.Empty,
                Email = user.Email ?? string.Empty,
                PhoneNumber = user.PhoneNumber,
                RolSeleccionado = rolActual,
                RolPrincipal = rolActual,
                BloquearCuenta = user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow,
                EsSuperUsuario = esSuper,
                EsUsuarioActual = user.Id == _userManager.GetUserId(User),
                RolesDisponibles = await ObtenerRolesPermitidosAsync(esSuper)
            };

            return View(modelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditarUsuario(string id, UsuarioSistema form)
        {
            if (string.IsNullOrWhiteSpace(id) || id != form.Id) return NotFound();

            var user = await _userManager.FindByIdAsync(id);
            if (user == null) return NotFound();

            var esSuper = User.IsInRole(RolesUsuarios.RolSuperUsuario);
            var esActual = user.Id == _userManager.GetUserId(User);
            var rolesActuales = await _userManager.GetRolesAsync(user);
            var rolPrevio = rolesActuales.FirstOrDefault() ?? RolesUsuarios.RolCliente;

            form.EsSuperUsuario = esSuper;
            form.EsUsuarioActual = esActual;
            form.RolesDisponibles = await ObtenerRolesPermitidosAsync(esSuper);

            if (!esSuper && (rolPrevio == RolesUsuarios.RolSuperUsuario || rolPrevio == RolesUsuarios.RolAdministrador))
            {
                return RedirectToAction(nameof(Index), new
                {
                    mensajeError = "Solo el SuperUsuario puede editar cuentas administrativas."
                });
            }

            if (!esActual && !PuedeGestionarRol(esSuper, form.RolSeleccionado))
            {
                ModelState.AddModelError(nameof(form.RolSeleccionado), "No tiene permisos para asignar el rol seleccionado.");
            }

            if (esActual && form.BloquearCuenta)
            {
                ModelState.AddModelError(nameof(form.BloquearCuenta), "No puede bloquear su propia cuenta activa.");
            }

            if (!ModelState.IsValid)
            {
                return View(form);
            }

            user.UserName = form.UserName.Trim();
            user.Email = form.Email.Trim();
            user.PhoneNumber = string.IsNullOrWhiteSpace(form.PhoneNumber) ? null : form.PhoneNumber.Trim();

            var updResult = await _userManager.UpdateAsync(user);
            if (!updResult.Succeeded)
            {
                foreach (var err in updResult.Errors)
                {
                    ModelState.AddModelError(string.Empty, err.Description);
                }
                return View(form);
            }

            if (!string.IsNullOrWhiteSpace(form.Password))
            {
                var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
                var passResult = await _userManager.ResetPasswordAsync(user, resetToken, form.Password);
                if (!passResult.Succeeded)
                {
                    foreach (var err in passResult.Errors)
                    {
                        ModelState.AddModelError(string.Empty, err.Description);
                    }
                    return View(form);
                }
            }

            if (!esActual && !string.Equals(rolPrevio, form.RolSeleccionado, StringComparison.Ordinal))
            {
                if (rolesActuales.Count > 0)
                {
                    await _userManager.RemoveFromRolesAsync(user, rolesActuales);
                }
                await _userManager.AddToRoleAsync(user, form.RolSeleccionado);
            }

            if (!esActual)
            {
                await _userManager.SetLockoutEndDateAsync(user,
                    form.BloquearCuenta ? DateTimeOffset.UtcNow.AddYears(100) : null);
            }

            return RedirectToAction(nameof(Index), new
            {
                mensajeExito = $"Usuario '{user.UserName}' actualizado correctamente."
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EliminarUsuario(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            if (id == _userManager.GetUserId(User))
            {
                return RedirectToAction(nameof(Index), new
                {
                    mensajeError = "No puede eliminar su propia cuenta."
                });
            }

            var user = await _userManager.FindByIdAsync(id);
            if (user == null) return NotFound();

            var esSuper = User.IsInRole(RolesUsuarios.RolSuperUsuario);
            var rolesU = await _userManager.GetRolesAsync(user);
            if (!esSuper && (rolesU.Contains(RolesUsuarios.RolSuperUsuario) || rolesU.Contains(RolesUsuarios.RolAdministrador)))
            {
                return RedirectToAction(nameof(Index), new
                {
                    mensajeError = "Solo el SuperUsuario puede eliminar cuentas administrativas."
                });
            }

            // Preservar trazabilidad políglota: si tiene reservas en MongoDB no se elimina físicamente
            if (await _mongo.Reservas.Find(r => r.usuarioId == id).AnyAsync())
            {
                return RedirectToAction(nameof(Index), new
                {
                    mensajeError = "No se puede eliminar: el usuario posee reservas registradas en MongoDB. Puede bloquear la cuenta desde Editar."
                });
            }

            await _userManager.DeleteAsync(user);
            return RedirectToAction(nameof(Index), new
            {
                mensajeExito = $"Usuario '{user.UserName}' eliminado correctamente."
            });
        }
    }
}
