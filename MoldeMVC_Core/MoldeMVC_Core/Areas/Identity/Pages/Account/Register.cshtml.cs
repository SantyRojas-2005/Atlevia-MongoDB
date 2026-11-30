#nullable disable
using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.WebUtilities;
using MoldeMVC_Core.Data;
using MoldeMVC_Core.Roles;

namespace MoldeMVC_Core.Areas.Identity.Pages.Account
{
    public class RegisterModel : PageModel
    {
        private readonly SignInManager<IdentityUser> _signInManager;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly IUserStore<IdentityUser> _userStore;
        private readonly IUserEmailStore<IdentityUser> _emailStore;
        private readonly ILogger<RegisterModel> _logger;
        private readonly IEmailSender _emailSender;

        public RegisterModel(
            UserManager<IdentityUser> userManager,
            IUserStore<IdentityUser> userStore,
            SignInManager<IdentityUser> signInManager,
            ILogger<RegisterModel> logger,
            IEmailSender emailSender)
        {
            _userManager = userManager;
            _userStore = userStore;
            _emailStore = GetEmailStore();
            _signInManager = signInManager;
            _logger = logger;
            _emailSender = emailSender;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public string ReturnUrl { get; set; }

        public IList<AuthenticationScheme> ExternalLogins { get; set; }

        public List<SelectListItem> RolesDisponibles { get; set; } = new();

        public bool EsSuperUsuario => User.Identity?.IsAuthenticated == true && User.IsInRole(RolesUsuarios.RolSuperUsuario);

        public class InputModel
        {
            [Required(ErrorMessage = "Los nombres son obligatorios.")]
            [RegularExpression(@"^[a-zA-ZÁÉÍÓÚáéíóúÑñÜü\s]{2,100}$", ErrorMessage = "Solo letras y espacios (2 a 100 caracteres).")]
            [Display(Name = "Nombres")]
            public string Nombres { get; set; }

            [Required(ErrorMessage = "Los apellidos son obligatorios.")]
            [RegularExpression(@"^[a-zA-ZÁÉÍÓÚáéíóúÑñÜü\s]{2,100}$", ErrorMessage = "Solo letras y espacios (2 a 100 caracteres).")]
            [Display(Name = "Apellidos")]
            public string Apellidos { get; set; }

            [Required(ErrorMessage = "El nombre de usuario es obligatorio.")]
            [StringLength(50, MinimumLength = 4, ErrorMessage = "El usuario debe tener entre 4 y 50 caracteres.")]
            [RegularExpression(@"^[a-zA-Z0-9._]+$", ErrorMessage = "Solo letras, números, punto o guion bajo.")]
            [Display(Name = "Nombre de usuario")]
            public string UserName { get; set; }

            [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
            [EmailAddress(ErrorMessage = "El correo no tiene un formato válido.")]
            [StringLength(256)]
            [Display(Name = "Correo electrónico")]
            public string Email { get; set; }

            [Required(ErrorMessage = "La contraseña es obligatoria.")]
            [StringLength(100, ErrorMessage = "La contraseña debe tener al menos {2} caracteres.", MinimumLength = 8)]
            [DataType(DataType.Password)]
            [Display(Name = "Contraseña")]
            public string Password { get; set; }

            [Required(ErrorMessage = "Confirme su contraseña.")]
            [DataType(DataType.Password)]
            [Display(Name = "Confirmar contraseña")]
            [Compare("Password", ErrorMessage = "Las contraseñas no coinciden.")]
            public string ConfirmPassword { get; set; }

            [Required(ErrorMessage = "Seleccione un rol.")]
            [Display(Name = "Rol")]
            public string RolSeleccionado { get; set; } = RolesUsuarios.RolCliente;

            [DebeAceptar(ErrorMessage = "Debe aceptar el aviso de privacidad y las condiciones.")]
            [Display(Name = "Acepto el aviso de privacidad y las condiciones")]
            public bool AceptoCondiciones { get; set; }
        }

        public async Task OnGetAsync(string returnUrl = null)
        {
            ReturnUrl = returnUrl;
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
            CargarRolesDisponibles();
        }

        public async Task<IActionResult> OnPostAsync(string returnUrl = null)
        {
            returnUrl ??= Url.Content("~/");
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
            CargarRolesDisponibles();

            // Seguridad del registro: el visitante público SOLO puede obtener el rol Cliente.
            string rolFinal = RolesUsuarios.RolCliente;
            if (EsSuperUsuario)
            {
                if (!RolesUsuarios.RolesFuncionales.Contains(Input?.RolSeleccionado))
                {
                    ModelState.AddModelError("Input.RolSeleccionado", "El rol seleccionado no es válido.");
                }
                else
                {
                    rolFinal = Input.RolSeleccionado;
                }
            }
            else if (Input != null && !string.IsNullOrEmpty(Input.RolSeleccionado) && Input.RolSeleccionado != RolesUsuarios.RolCliente)
            {
                // Ignorar o rechazar intento de escalamiento de privilegios
                ModelState.AddModelError("Input.RolSeleccionado", "El registro público únicamente permite crear cuentas con rol Cliente.");
            }

            if (ModelState.IsValid)
            {
                var existeUsuario = await _userManager.FindByNameAsync(Input.UserName.Trim());
                if (existeUsuario != null)
                {
                    ModelState.AddModelError("Input.UserName", "El nombre de usuario ya está registrado.");
                    return Page();
                }

                var existeCorreo = await _userManager.FindByEmailAsync(Input.Email.Trim());
                if (existeCorreo != null)
                {
                    ModelState.AddModelError("Input.Email", "El correo electrónico ya está registrado.");
                    return Page();
                }

                var user = CreateUser();
                await _userStore.SetUserNameAsync(user, Input.UserName.Trim(), CancellationToken.None);
                await _emailStore.SetEmailAsync(user, Input.Email.Trim(), CancellationToken.None);

                var result = await _userManager.CreateAsync(user, Input.Password);
                if (result.Succeeded)
                {
                    var roleResult = await _userManager.AddToRoleAsync(user, rolFinal);
                    if (!roleResult.Succeeded)
                    {
                        foreach (var err in roleResult.Errors)
                        {
                            ModelState.AddModelError(string.Empty, err.Description);
                        }
                        await _userManager.DeleteAsync(user);
                        return Page();
                    }

                    // Nombres y apellidos: se guardan como claims de Identity (sin cambiar el esquema de la BD)
                    await NombreUsuario.GuardarAsync(_userManager, user, Input.Nombres, Input.Apellidos);

                    _logger.LogInformation("Cuenta creada con rol {Rol}.", rolFinal);

                    var userId = await _userManager.GetUserIdAsync(user);
                    var code = await _userManager.GenerateEmailConfirmationTokenAsync(user);
                    code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(code));
                    var callbackUrl = Url.Page(
                        "/Account/ConfirmEmail",
                        pageHandler: null,
                        values: new { area = "Identity", userId, code, returnUrl },
                        protocol: Request.Scheme);

                    await _emailSender.SendEmailAsync(Input.Email, "Confirmación de cuenta",
                        $"Confirme su cuenta haciendo clic <a href='{HtmlEncoder.Default.Encode(callbackUrl)}'>aquí</a>.");

                    if (EsSuperUsuario)
                    {
                        return RedirectToAction("Index", "GestionUsuariosPermisos");
                    }

                    if (_userManager.Options.SignIn.RequireConfirmedAccount)
                    {
                        return RedirectToPage("RegisterConfirmation", new { email = Input.Email, returnUrl });
                    }

                    await _signInManager.SignInAsync(user, isPersistent: false);
                    HttpContext.Session.SetString("UsuarioActivo", user.UserName ?? string.Empty);
                    return LocalRedirect(returnUrl);
                }

                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }
            }

            return Page();
        }

        private void CargarRolesDisponibles()
        {
            if (EsSuperUsuario)
            {
                RolesDisponibles = RolesUsuarios.RolesFuncionales
                    .Select(r => new SelectListItem { Value = r, Text = r })
                    .ToList();
            }
            else
            {
                RolesDisponibles = new List<SelectListItem>
                {
                    new SelectListItem { Value = RolesUsuarios.RolCliente, Text = "Cliente", Selected = true }
                };
            }
        }

        private IdentityUser CreateUser()
        {
            try
            {
                return Activator.CreateInstance<IdentityUser>();
            }
            catch
            {
                throw new InvalidOperationException($"No se pudo crear una instancia de '{nameof(IdentityUser)}'.");
            }
        }

        private IUserEmailStore<IdentityUser> GetEmailStore()
        {
            if (!_userManager.SupportsUserEmail)
            {
                throw new NotSupportedException("La tienda de usuarios requiere soporte de correo.");
            }
            return (IUserEmailStore<IdentityUser>)_userStore;
        }
    }
}
