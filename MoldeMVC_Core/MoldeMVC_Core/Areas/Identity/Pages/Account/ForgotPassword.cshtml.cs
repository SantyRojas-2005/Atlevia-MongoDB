#nullable disable
using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;

namespace MoldeMVC_Core.Areas.Identity.Pages.Account
{
    public class ForgotPasswordModel : PageModel
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly IEmailSender _emailSender;

        public ForgotPasswordModel(UserManager<IdentityUser> userManager, IEmailSender emailSender)
        {
            _userManager = userManager;
            _emailSender = emailSender;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public string MensajeResultado { get; set; }
        public string MensajeAdvertencia { get; set; }

        public class InputModel
        {
            [Required(ErrorMessage = "Ingrese su correo o nombre de usuario.")]
            [StringLength(256, ErrorMessage = "Máximo 256 caracteres.")]
            [Display(Name = "Correo o nombre de usuario")]
            public string Identificador { get; set; }
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid)
            {
                return Page();
            }

            // Control de solicitudes repetidas (1 por minuto en sesión)
            var ultimoTexto = HttpContext.Session.GetString("UltimaRecuperacionUtc");
            if (DateTime.TryParse(ultimoTexto, out var ultimaUtc) && (DateTime.UtcNow - ultimaUtc).TotalSeconds < 60)
            {
                MensajeAdvertencia = "Ya se envió una solicitud recientemente. Intente más tarde.";
                return Page();
            }

            HttpContext.Session.SetString("UltimaRecuperacionUtc", DateTime.UtcNow.ToString("O"));

            var valor = Input.Identificador.Trim();
            var user = await _userManager.FindByEmailAsync(valor)
                ?? await _userManager.FindByNameAsync(valor);

            if (user != null)
            {
                var code = await _userManager.GeneratePasswordResetTokenAsync(user);
                code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(code));
                var callbackUrl = Url.Page(
                    "/Account/ResetPassword",
                    pageHandler: null,
                    values: new { area = "Identity", code },
                    protocol: Request.Scheme);

                if (!string.IsNullOrEmpty(user.Email))
                {
                    await _emailSender.SendEmailAsync(
                        user.Email,
                        "Recuperación de acceso — ALTÉVIA",
                        $"Restablezca su contraseña haciendo clic <a href='{HtmlEncoder.Default.Encode(callbackUrl)}'>aquí</a>.");
                }
            }

            MensajeResultado = "Si los datos corresponden a una cuenta registrada, recibirá las instrucciones para recuperar el acceso.";
            return Page();
        }
    }
}
