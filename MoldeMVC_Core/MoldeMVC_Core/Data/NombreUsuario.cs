using System.Security.Claims;
using Microsoft.AspNetCore.Identity;

namespace MoldeMVC_Core.Data
{
    /// <summary>
    /// Guarda y lee los nombres y apellidos de una cuenta sin modificar el esquema de la base de datos:
    /// se almacenan como claims estándar (GivenName / Surname) en la tabla AspNetUserClaims que Identity ya tiene.
    /// </summary>
    public static class NombreUsuario
    {
        private const int LongitudMaxima = 100;

        /// <summary>Guarda (o reemplaza) los nombres y apellidos de la cuenta. Los valores vacíos se ignoran.</summary>
        public static async Task GuardarAsync(UserManager<IdentityUser> userManager, IdentityUser usuario, string? nombres, string? apellidos)
        {
            await ReemplazarClaimAsync(userManager, usuario, ClaimTypes.GivenName, nombres);
            await ReemplazarClaimAsync(userManager, usuario, ClaimTypes.Surname, apellidos);
        }

        /// <summary>Nombre completo de la sesión actual, o null si la cuenta no tiene nombres guardados.</summary>
        public static string? NombreCompleto(ClaimsPrincipal? principal)
        {
            if (principal == null) return null;

            var nombres = principal.FindFirst(ClaimTypes.GivenName)?.Value;
            var apellidos = principal.FindFirst(ClaimTypes.Surname)?.Value;
            var completo = $"{nombres} {apellidos}".Trim();
            return completo.Length > 0 ? completo : null;
        }

        private static async Task ReemplazarClaimAsync(UserManager<IdentityUser> userManager, IdentityUser usuario, string tipo, string? valor)
        {
            var limpio = Normalizar(valor);
            if (limpio == null) return;

            var existentes = (await userManager.GetClaimsAsync(usuario)).Where(c => c.Type == tipo).ToList();
            if (existentes.Count == 1 && existentes[0].Value == limpio) return;

            if (existentes.Count > 0)
            {
                await userManager.RemoveClaimsAsync(usuario, existentes);
            }

            await userManager.AddClaimAsync(usuario, new Claim(tipo, limpio));
        }

        // Quita espacios repetidos y limita la longitud
        private static string? Normalizar(string? valor)
        {
            if (string.IsNullOrWhiteSpace(valor)) return null;

            var limpio = string.Join(' ', valor.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            return limpio.Length > LongitudMaxima ? limpio[..LongitudMaxima] : limpio;
        }
    }
}
