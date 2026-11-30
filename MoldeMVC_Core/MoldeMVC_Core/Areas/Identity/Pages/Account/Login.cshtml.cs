#nullable disable
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MoldeMVC_Core.Roles;

namespace MoldeMVC_Core.Areas.Identity.Pages.Account
{
    public class LoginModel : PageModel
    {
        private readonly SignInManager<IdentityUser> _signInManager;
        private readonly ILogger<LoginModel> _logger;

        public LoginModel(SignInManager<IdentityUser> signInManager, ILogger<LoginModel> logger)
        {
            _signInManager = signInManager;
            _logger = logger;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public IList<AuthenticationScheme> ExternalLogins { get; set; }

        public string ReturnUrl { get; set; }

        [BindProperty(SupportsGet = true)]
        public string ErrorMessage { get; set; }

        public class InputModel
        {
            [Required(ErrorMessage = "Ingrese su nombre de usuario o correo.")]
            [StringLength(256, ErrorMessage = "Máximo 256 caracteres.")]
            [Display(Name = "Nombre de usuario o correo")]
            public string UserName { get; set; }

            [Required(ErrorMessage = "Ingrese su contraseña.")]
            [DataType(DataType.Password)]
            [Display(Name = "Contraseña")]
            public string Password { get; set; }

            [Display(Name = "Recordarme")]
            public bool RememberMe { get; set; }
        }

        public async Task<IActionResult> OnGetAsync(string returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return await RedirigirPorRolAsync(returnUrl);
            }

            if (!string.IsNullOrEmpty(ErrorMessage))
            {
                ModelState.AddModelError(string.Empty, ErrorMessage);
            }

            returnUrl ??= Url.Content("~/");

            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
            ReturnUrl = returnUrl;
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(string returnUrl = null)
        {
            returnUrl ??= Url.Content("~/");
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

            if (ModelState.IsValid)
            {
                var identificador = Input.UserName.Trim();
                var user = await _signInManager.UserManager.FindByNameAsync(identificador)
                    ?? await _signInManager.UserManager.FindByEmailAsync(identificador);

                if (user != null)
                {
                    var result = await _signInManager.PasswordSignInAsync(
                        user.UserName,
                        Input.Password,
                        Input.RememberMe,
                        lockoutOnFailure: true);

                    if (result.Succeeded)
                    {
                        _logger.LogInformation("Usuario autenticado correctamente.");
                        HttpContext.Session.SetString("UsuarioActivo", user.UserName ?? string.Empty);

                        if (!string.IsNullOrEmpty(returnUrl) && returnUrl != Url.Content("~/") && Url.IsLocalUrl(returnUrl))
                        {
                            return LocalRedirect(returnUrl);
                        }

                        var roles = await _signInManager.UserManager.GetRolesAsync(user);
                        if (roles.Contains(RolesUsuarios.RolSuperUsuario) || roles.Contains(RolesUsuarios.RolAdministrador))
                        {
                            return RedirectToAction("Index", "Admin");
                        }
                        if (roles.Contains(RolesUsuarios.RolCounter))
                        {
                            return RedirectToAction("Index", "Counter");
                        }
                        return RedirectToAction("MisReservas", "Reservas");
                    }

                    if (result.RequiresTwoFactor)
                    {
                        return RedirectToPage("./LoginWith2fa", new { ReturnUrl = returnUrl, RememberMe = Input.RememberMe });
                    }

                    if (result.IsLockedOut)
                    {
                        _logger.LogWarning("Cuenta bloqueada por intentos fallidos o desactivación administrativa.");
                        return RedirectToPage("./Lockout");
                    }
                }

                ModelState.AddModelError(string.Empty, "Usuario o contraseña incorrectos.");
            }

            ReturnUrl = returnUrl;
            return Page();
        }

        private async Task<IActionResult> RedirigirPorRolAsync(string returnUrl)
        {
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) && returnUrl != Url.Content("~/"))
            {
                return LocalRedirect(returnUrl);
            }

            var currentUser = await _signInManager.UserManager.GetUserAsync(User);
            if (currentUser != null)
            {
                var roles = await _signInManager.UserManager.GetRolesAsync(currentUser);
                if (roles.Contains(RolesUsuarios.RolSuperUsuario) || roles.Contains(RolesUsuarios.RolAdministrador))
                    return RedirectToAction("Index", "Admin");
                if (roles.Contains(RolesUsuarios.RolCounter))
                    return RedirectToAction("Index", "Counter");
            }
            return RedirectToAction("MisReservas", "Reservas");
        }
    }
}
