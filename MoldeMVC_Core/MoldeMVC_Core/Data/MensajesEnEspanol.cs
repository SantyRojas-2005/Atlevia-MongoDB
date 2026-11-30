using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace MoldeMVC_Core.Data
{
    /// <summary>
    /// Deja en español los mensajes que genera el propio framework (validación de modelos,
    /// conversión de valores y errores de Identity), para que el usuario nunca vea textos en inglés
    /// ni mensajes mezclados en dos idiomas. Los mensajes propios de cada modelo (ErrorMessage) no se tocan.
    /// </summary>
    public static class MensajesEnEspanol
    {
        /// <summary>Se registra en AddControllersWithViews (aplica también a las páginas de Identity).</summary>
        public static void ConfigurarMvc(MvcOptions options)
        {
            options.ModelMetadataDetailsProviders.Add(new MensajesValidacionEspanol());

            var m = options.ModelBindingMessageProvider;
            m.SetValueMustNotBeNullAccessor(_ => "Este campo es obligatorio.");
            m.SetMissingBindRequiredValueAccessor(campo => $"Falta un valor para {campo}.");
            m.SetMissingKeyOrValueAccessor(() => "Este campo es obligatorio.");
            m.SetMissingRequestBodyRequiredValueAccessor(() => "Se requiere el contenido de la solicitud.");
            m.SetAttemptedValueIsInvalidAccessor((valor, campo) => $"El valor '{valor}' no es válido para {campo}.");
            m.SetUnknownValueIsInvalidAccessor(campo => $"El valor ingresado no es válido para {campo}.");
            m.SetValueIsInvalidAccessor(valor => $"El valor '{valor}' no es válido.");
            m.SetValueMustBeANumberAccessor(campo => $"El campo {campo} debe ser un número.");
            m.SetNonPropertyAttemptedValueIsInvalidAccessor(valor => $"El valor '{valor}' no es válido.");
            m.SetNonPropertyUnknownValueIsInvalidAccessor(() => "El valor ingresado no es válido.");
            m.SetNonPropertyValueMustBeANumberAccessor(() => "El valor debe ser un número.");
        }
    }

    /// <summary>
    /// Reemplaza los mensajes por defecto (en inglés) de los atributos de DataAnnotations por mensajes en español.
    /// Solo actúa sobre atributos que no definieron su propio ErrorMessage.
    /// </summary>
    public class MensajesValidacionEspanol : IValidationMetadataProvider
    {
        public void CreateValidationMetadata(ValidationMetadataProviderContext context)
        {
            foreach (var item in context.ValidationMetadata.ValidatorMetadata)
            {
                if (item is not ValidationAttribute atributo) continue;
                if (!UsaMensajePorDefecto(atributo)) continue;

                var mensaje = atributo switch
                {
                    RequiredAttribute => "El campo {0} es obligatorio.",
                    StringLengthAttribute s => s.MinimumLength > 0
                        ? "El campo {0} debe tener entre {2} y {1} caracteres."
                        : "El campo {0} debe tener como máximo {1} caracteres.",
                    MaxLengthAttribute => "El campo {0} debe tener como máximo {1} caracteres.",
                    MinLengthAttribute => "El campo {0} debe tener al menos {1} caracteres.",
                    RangeAttribute => "El campo {0} debe estar entre {1} y {2}.",
                    EmailAddressAttribute => "El campo {0} no es un correo electrónico válido.",
                    PhoneAttribute => "El campo {0} no es un número de teléfono válido.",
                    UrlAttribute => "El campo {0} no es una dirección web válida.",
                    CreditCardAttribute => "El campo {0} no es un número de tarjeta válido.",
                    CompareAttribute => "El campo {0} y el campo {1} no coinciden.",
                    RegularExpressionAttribute => "El campo {0} no tiene el formato esperado.",
                    FileExtensionsAttribute => "El campo {0} solo admite archivos con estas extensiones: {1}.",
                    DataTypeAttribute => "El campo {0} no es válido.",
                    _ => null
                };

                if (mensaje != null) atributo.ErrorMessage = mensaje;
            }
        }

        // ErrorMessage devuelve el texto por defecto (en inglés) cuando el desarrollador no definió uno propio:
        // esos textos empiezan con "The ..." y contienen {0}, salvo Compare ("'{0}' and '{1}' do not match.").
        private static bool UsaMensajePorDefecto(ValidationAttribute atributo)
        {
            if (!string.IsNullOrEmpty(atributo.ErrorMessageResourceName) || atributo.ErrorMessageResourceType != null)
                return false;

            var texto = atributo.ErrorMessage;
            if (string.IsNullOrEmpty(texto)) return true;
            return (texto.StartsWith("The ", StringComparison.Ordinal) && texto.Contains("{0}"))
                || texto.StartsWith("'{0}'", StringComparison.Ordinal);
        }
    }

    /// <summary>Mensajes de Identity (contraseñas, usuarios, roles) en español.</summary>
    public class IdentityErrorDescriberEs : IdentityErrorDescriber
    {
        public override IdentityError DefaultError() =>
            new() { Code = nameof(DefaultError), Description = "Ocurrió un error desconocido." };

        public override IdentityError ConcurrencyFailure() =>
            new() { Code = nameof(ConcurrencyFailure), Description = "El registro fue modificado por otra persona. Actualice la página e intente de nuevo." };

        public override IdentityError PasswordMismatch() =>
            new() { Code = nameof(PasswordMismatch), Description = "La contraseña actual es incorrecta." };

        public override IdentityError InvalidToken() =>
            new() { Code = nameof(InvalidToken), Description = "El código de verificación no es válido o ya venció." };

        public override IdentityError RecoveryCodeRedemptionFailed() =>
            new() { Code = nameof(RecoveryCodeRedemptionFailed), Description = "No se pudo usar el código de recuperación." };

        public override IdentityError LoginAlreadyAssociated() =>
            new() { Code = nameof(LoginAlreadyAssociated), Description = "Ya existe un usuario con este inicio de sesión." };

        public override IdentityError InvalidUserName(string? userName) =>
            new() { Code = nameof(InvalidUserName), Description = $"El nombre de usuario '{userName}' no es válido: solo puede contener letras, números y los símbolos permitidos." };

        public override IdentityError InvalidEmail(string? email) =>
            new() { Code = nameof(InvalidEmail), Description = $"El correo electrónico '{email}' no es válido." };

        public override IdentityError DuplicateUserName(string userName) =>
            new() { Code = nameof(DuplicateUserName), Description = $"El nombre de usuario '{userName}' ya está en uso." };

        public override IdentityError DuplicateEmail(string email) =>
            new() { Code = nameof(DuplicateEmail), Description = $"El correo electrónico '{email}' ya está registrado." };

        public override IdentityError InvalidRoleName(string? role) =>
            new() { Code = nameof(InvalidRoleName), Description = $"El nombre de rol '{role}' no es válido." };

        public override IdentityError DuplicateRoleName(string role) =>
            new() { Code = nameof(DuplicateRoleName), Description = $"El rol '{role}' ya existe." };

        public override IdentityError UserAlreadyHasPassword() =>
            new() { Code = nameof(UserAlreadyHasPassword), Description = "El usuario ya tiene una contraseña establecida." };

        public override IdentityError UserLockoutNotEnabled() =>
            new() { Code = nameof(UserLockoutNotEnabled), Description = "El bloqueo de cuenta no está habilitado para este usuario." };

        public override IdentityError UserAlreadyInRole(string role) =>
            new() { Code = nameof(UserAlreadyInRole), Description = $"El usuario ya tiene el rol '{role}'." };

        public override IdentityError UserNotInRole(string role) =>
            new() { Code = nameof(UserNotInRole), Description = $"El usuario no tiene el rol '{role}'." };

        public override IdentityError PasswordTooShort(int length) =>
            new() { Code = nameof(PasswordTooShort), Description = $"La contraseña debe tener al menos {length} caracteres." };

        public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) =>
            new() { Code = nameof(PasswordRequiresUniqueChars), Description = $"La contraseña debe tener al menos {uniqueChars} caracteres distintos." };

        public override IdentityError PasswordRequiresNonAlphanumeric() =>
            new() { Code = nameof(PasswordRequiresNonAlphanumeric), Description = "La contraseña debe tener al menos un carácter especial (por ejemplo: ! @ # $ %)." };

        public override IdentityError PasswordRequiresDigit() =>
            new() { Code = nameof(PasswordRequiresDigit), Description = "La contraseña debe tener al menos un número (0-9)." };

        public override IdentityError PasswordRequiresLower() =>
            new() { Code = nameof(PasswordRequiresLower), Description = "La contraseña debe tener al menos una letra minúscula (a-z)." };

        public override IdentityError PasswordRequiresUpper() =>
            new() { Code = nameof(PasswordRequiresUpper), Description = "La contraseña debe tener al menos una letra mayúscula (A-Z)." };
    }
}
