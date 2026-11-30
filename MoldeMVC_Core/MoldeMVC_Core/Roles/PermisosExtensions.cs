using System.Security.Claims;

namespace MoldeMVC_Core.Roles
{
    /// <summary>
    /// Evalúa los permisos CRUD (RoleClaims "PermisoCRUD") en las vistas para mostrar u ocultar botones.
    /// Misma regla que las políticas PermisoView/Create/Edit/Delete de Program.cs
    /// (SuperUsuario tiene acceso total; el resto depende del claim de su rol).
    /// </summary>
    public static class PermisosExtensions
    {
        public static bool TienePermiso(this ClaimsPrincipal usuario, string permiso)
        {
            return usuario.IsInRole(RolesUsuarios.RolSuperUsuario)
                || usuario.HasClaim(RolesUsuarios.TipoClaimPermiso, permiso);
        }
    }
}
