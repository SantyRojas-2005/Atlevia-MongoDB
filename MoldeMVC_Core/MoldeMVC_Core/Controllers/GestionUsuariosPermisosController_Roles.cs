using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using MoldeMVC_Core.Roles;

namespace MoldeMVC_Core.Controllers
{
    public partial class GestionUsuariosPermisosController
    {
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "SoloSuperUsuario")]
        public async Task<IActionResult> AsignarRolRapido(string userId, string nuevoRol)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(nuevoRol))
            {
                return RedirectToAction(nameof(Index));
            }

            if (userId == _userManager.GetUserId(User))
            {
                return RedirectToAction(nameof(Index), new
                {
                    mensajeError = "No puede cambiar su propio rol mientras está en sesión."
                });
            }

            if (!await _roleManager.RoleExistsAsync(nuevoRol))
            {
                return RedirectToAction(nameof(Index), new
                {
                    mensajeError = "El rol seleccionado no existe."
                });
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return NotFound();

            var actuales = await _userManager.GetRolesAsync(user);
            if (actuales.Count > 0)
            {
                await _userManager.RemoveFromRolesAsync(user, actuales);
            }
            await _userManager.AddToRoleAsync(user, nuevoRol);

            return RedirectToAction(nameof(Index), new
            {
                mensajeExito = $"Rol de '{user.UserName}' actualizado a '{nuevoRol}'."
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "SoloSuperUsuario")]
        public async Task<IActionResult> CrearRol(string nuevoRolNombre)
        {
            var nombre = (nuevoRolNombre ?? string.Empty).Trim();
            if (nombre.Length < 3 || nombre.Length > 40)
            {
                return RedirectToAction(nameof(Index), new
                {
                    tab = "roles",
                    mensajeError = "El nombre del rol debe tener entre 3 y 40 caracteres."
                });
            }

            if (await _roleManager.RoleExistsAsync(nombre))
            {
                return RedirectToAction(nameof(Index), new
                {
                    tab = "roles",
                    mensajeError = $"El rol '{nombre}' ya existe."
                });
            }

            var res = await _roleManager.CreateAsync(new IdentityRole(nombre));
            if (res.Succeeded)
            {
                var rol = await _roleManager.FindByNameAsync(nombre);
                if (rol != null)
                {
                    await _roleManager.AddClaimAsync(rol, new Claim(RolesUsuarios.TipoClaimPermiso, RolesUsuarios.PermisoView));
                }
                return RedirectToAction(nameof(Index), new
                {
                    tab = "roles",
                    mensajeExito = $"Rol '{nombre}' creado correctamente con permiso base View."
                });
            }

            return RedirectToAction(nameof(Index), new
            {
                tab = "roles",
                mensajeError = string.Join(" ", res.Errors.Select(e => e.Description))
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "SoloSuperUsuario")]
        public async Task<IActionResult> ActualizarPermisosRol(string roleId, List<string> permisos)
        {
            var role = await _roleManager.FindByIdAsync(roleId);
            if (role == null) return NotFound();

            var claimsActuales = await _roleManager.GetClaimsAsync(role);
            foreach (var c in claimsActuales.Where(c => c.Type == RolesUsuarios.TipoClaimPermiso))
            {
                await _roleManager.RemoveClaimAsync(role, c);
            }

            var validos = (permisos ?? new List<string>())
                .Where(p => RolesUsuarios.PermisosDisponibles.Contains(p))
                .Distinct()
                .ToList();

            foreach (var p in validos)
            {
                await _roleManager.AddClaimAsync(role, new Claim(RolesUsuarios.TipoClaimPermiso, p));
            }

            return RedirectToAction(nameof(Index), new
            {
                tab = "roles",
                mensajeExito = $"Permisos CRUD del rol '{role.Name}' actualizados ({string.Join(", ", validos)})."
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = "SoloSuperUsuario")]
        public async Task<IActionResult> EliminarRol(string roleId)
        {
            var role = await _roleManager.FindByIdAsync(roleId);
            if (role == null) return NotFound();

            if (RolesUsuarios.RolesFuncionales.Contains(role.Name!))
            {
                return RedirectToAction(nameof(Index), new
                {
                    tab = "roles",
                    mensajeError = $"El rol funcional base '{role.Name}' no puede eliminarse."
                });
            }

            var usuariosEnRol = await _userManager.GetUsersInRoleAsync(role.Name!);
            if (usuariosEnRol.Count > 0)
            {
                return RedirectToAction(nameof(Index), new
                {
                    tab = "roles",
                    mensajeError = $"No se puede eliminar el rol '{role.Name}' porque tiene {usuariosEnRol.Count} usuario(s) asignado(s)."
                });
            }

            await _roleManager.DeleteAsync(role);
            return RedirectToAction(nameof(Index), new
            {
                tab = "roles",
                mensajeExito = $"Rol '{role.Name}' eliminado correctamente."
            });
        }

        private async Task<List<SelectListItem>> ObtenerRolesPermitidosAsync(bool esSuperUsuario)
        {
            var roles = await _roleManager.Roles.OrderBy(r => r.Name).ToListAsync();
            if (!esSuperUsuario)
            {
                roles = roles.Where(r => r.Name == RolesUsuarios.RolCounter || r.Name == RolesUsuarios.RolCliente).ToList();
            }
            return roles.Select(r => new SelectListItem(r.Name!, r.Name!)).ToList();
        }

        private static bool PuedeGestionarRol(bool esSuperUsuario, string rol) =>
            esSuperUsuario || rol == RolesUsuarios.RolCounter || rol == RolesUsuarios.RolCliente;
    }
}
