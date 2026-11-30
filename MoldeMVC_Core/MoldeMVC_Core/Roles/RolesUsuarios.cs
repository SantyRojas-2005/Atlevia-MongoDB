using System.Security.Claims;
using Microsoft.AspNetCore.Identity;

namespace MoldeMVC_Core.Roles
{
    public class RolesUsuarios
    {
        public const string RolSuperUsuario = "SuperUsuario";
        public const string RolAdministrador = "Administrador";
        public const string RolCounter = "Counter";
        public const string RolCliente = "Cliente";

        public static readonly string[] RolesFuncionales =
        {
            RolSuperUsuario,
            RolAdministrador,
            RolCounter,
            RolCliente
        };

        public const string TipoClaimPermiso = "PermisoCRUD";
        public const string PermisoView = "View";
        public const string PermisoCreate = "Create";
        public const string PermisoEdit = "Edit";
        public const string PermisoDelete = "Delete";

        public static readonly string[] PermisosDisponibles =
        {
            PermisoView,
            PermisoCreate,
            PermisoEdit,
            PermisoDelete
        };

        private static readonly Dictionary<string, string[]> PermisosPorDefecto = new()
        {
            [RolSuperUsuario] = new[] { PermisoView, PermisoCreate, PermisoEdit, PermisoDelete },
            [RolAdministrador] = new[] { PermisoView, PermisoCreate, PermisoEdit, PermisoDelete },
            [RolCounter] = new[] { PermisoView, PermisoCreate, PermisoEdit },
            [RolCliente] = new[] { PermisoView }
        };

        public static async Task InitializeRolesAsync(IServiceProvider serviceProvider)
        {
            var roleManager = serviceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var userManager = serviceProvider.GetRequiredService<UserManager<IdentityUser>>();

            foreach (var roleName in RolesFuncionales)
            {
                var role = await roleManager.FindByNameAsync(roleName);
                if (role == null)
                {
                    role = new IdentityRole(roleName);
                    var createRoleResult = await roleManager.CreateAsync(role);
                    if (!createRoleResult.Succeeded)
                    {
                        continue;
                    }
                }

                var existingClaims = await roleManager.GetClaimsAsync(role);
                var existingPermisos = existingClaims
                    .Where(c => c.Type == TipoClaimPermiso)
                    .Select(c => c.Value)
                    .ToHashSet();

                if (existingPermisos.Count == 0 && PermisosPorDefecto.TryGetValue(roleName, out var defaults))
                {
                    foreach (var permiso in defaults)
                    {
                        await roleManager.AddClaimAsync(role, new Claim(TipoClaimPermiso, permiso));
                    }
                }
            }

            var usuariosSistema = new[]
            {
                new { Id = (string?)null, Username = "superusuario", Email = "superusuario@altevia.com", Password = "SuperVip#2026", Roles = new[] { RolSuperUsuario } },
                new { Id = (string?)null, Username = "administrador", Email = "administrador@altevia.com", Password = "AdminVip#2026", Roles = new[] { RolAdministrador } },
                new { Id = (string?)null, Username = "counter01", Email = "counter@altevia.com", Password = "CounterVip#2026", Roles = new[] { RolCounter } },
                new { Id = (string?)null, Username = "cliente01", Email = "cliente@altevia.com", Password = "ClienteVip#2026", Roles = new[] { RolCliente } },
                // Clientes semilla vinculados con reservas.usuarioId en 02_Datos_AerolineaVIP_Mongo.js
                new { Id = (string?)"7c1e4a20-0001-4b6e-9a01-000000000001", Username = "mariana.cevallos", Email = "mariana.cevallos@ejemplo.com", Password = "ClienteVip#2026", Roles = new[] { RolCliente } },
                new { Id = (string?)"7c1e4a20-0002-4b6e-9a01-000000000002", Username = "carlos.andrade", Email = "carlos.andrade@ejemplo.com", Password = "ClienteVip#2026", Roles = new[] { RolCliente } },
                new { Id = (string?)"7c1e4a20-0003-4b6e-9a01-000000000003", Username = "diego.zambrano", Email = "diego.zambrano@ejemplo.com", Password = "ClienteVip#2026", Roles = new[] { RolCliente } },
                new { Id = (string?)"7c1e4a20-0004-4b6e-9a01-000000000004", Username = "gabriela.herrera", Email = "gabriela.herrera@ejemplo.com", Password = "ClienteVip#2026", Roles = new[] { RolCliente } },
                new { Id = (string?)"7c1e4a20-0005-4b6e-9a01-000000000005", Username = "luis.mendoza", Email = "luis.mendoza@ejemplo.com", Password = "ClienteVip#2026", Roles = new[] { RolCliente } }
            };

            foreach (var userInfo in usuariosSistema)
            {
                IdentityUser? user = null;
                if (!string.IsNullOrEmpty(userInfo.Id))
                {
                    user = await userManager.FindByIdAsync(userInfo.Id);
                }
                user ??= await userManager.FindByNameAsync(userInfo.Username);
                user ??= await userManager.FindByEmailAsync(userInfo.Email);

                if (user == null)
                {
                    user = new IdentityUser
                    {
                        UserName = userInfo.Username,
                        Email = userInfo.Email,
                        EmailConfirmed = true
                    };

                    if (!string.IsNullOrEmpty(userInfo.Id))
                    {
                        user.Id = userInfo.Id;
                    }

                    var result = await userManager.CreateAsync(user, userInfo.Password);
                    if (result.Succeeded)
                    {
                        foreach (var role in userInfo.Roles)
                        {
                            await userManager.AddToRoleAsync(user, role);
                        }
                    }
                }
                else
                {
                    foreach (var role in userInfo.Roles)
                    {
                        if (!await userManager.IsInRoleAsync(user, role))
                        {
                            await userManager.AddToRoleAsync(user, role);
                        }
                    }
                }
            }
        }
    }
}
