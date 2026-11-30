using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace MoldeMVC_Core.Models
{
    [ModelMetadataType(typeof(UsuarioSistemaMetadata))]
    public partial class UsuarioSistema
    {
        public bool EsEdicion => !string.IsNullOrEmpty(Id);

        [Display(Name = "Contraseña")]
        [DataType(DataType.Password)]
        [StringLength(100, MinimumLength = 8, ErrorMessage = "La contraseña debe tener al menos 8 caracteres.")]
        public string? Password { get; set; }

        [Display(Name = "Confirmar contraseña")]
        [DataType(DataType.Password)]
        [Compare("Password", ErrorMessage = "Las contraseñas no coinciden.")]
        public string? ConfirmPassword { get; set; }

        [Display(Name = "Rol funcional")]
        public string RolSeleccionado { get; set; } = "Cliente";

        [Display(Name = "Cuenta bloqueada / inactiva")]
        public bool BloquearCuenta { get; set; }

        [ValidateNever]
        public List<string> RolesAsignados { get; set; } = new();

        [ValidateNever]
        public int CantidadReservas { get; set; }

        [ValidateNever]
        public bool EsUsuarioActual { get; set; }

        [ValidateNever]
        public bool EsSuperUsuario { get; set; }

        [ValidateNever]
        public string EstadoTexto => Bloqueado ? "Inactivo / Bloqueado" : "Activo";

        [ValidateNever]
        public string EstadoBadge => Bloqueado ? "bg-danger" : "bg-success";

        // Propiedades de gestión para el módulo GESTIÓN DE USUARIOS Y PERMISOS
        [ValidateNever]
        public string TabActivo { get; set; } = "usuarios";

        [ValidateNever]
        public string? FiltroBuscar { get; set; }

        [ValidateNever]
        public string FiltroRol { get; set; } = "Todos";

        [ValidateNever]
        public string? NuevoRolNombre { get; set; }

        [ValidateNever]
        public List<SelectListItem> RolesFiltroLista { get; set; } = new();

        [ValidateNever]
        public List<SelectListItem> RolesDisponibles { get; set; } = new();

        [ValidateNever]
        public List<UsuarioSistema> ListadoUsuarios { get; set; } = new();

        [ValidateNever]
        public List<RolSistema> ListadoRoles { get; set; } = new();

        [ValidateNever]
        public List<string> PermisosDisponibles { get; set; } = new();

        [ValidateNever]
        public string? MensajeExito { get; set; }

        [ValidateNever]
        public string? MensajeError { get; set; }
    }

    public class UsuarioSistemaMetadata
    {
        [ValidateNever]
        public string? Id { get; set; }

        [Display(Name = "Nombre de usuario")]
        [Required(ErrorMessage = "El nombre de usuario es obligatorio.")]
        [StringLength(50, MinimumLength = 4, ErrorMessage = "Debe tener entre 4 y 50 caracteres.")]
        [RegularExpression(@"^[a-zA-Z0-9._-]+$", ErrorMessage = "Solo letras, números, punto, guion y guion bajo.")]
        public string UserName { get; set; } = string.Empty;

        [Display(Name = "Correo electrónico")]
        [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
        [EmailAddress(ErrorMessage = "El formato del correo electrónico no es válido.")]
        [StringLength(256)]
        public string Email { get; set; } = string.Empty;

        [Display(Name = "Teléfono (opcional)")]
        [StringLength(20)]
        public string? PhoneNumber { get; set; }
    }
}
