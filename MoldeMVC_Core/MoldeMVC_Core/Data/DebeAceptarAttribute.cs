using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace MoldeMVC_Core.Data
{
    /// <summary>
    /// Exige que una casilla (bool) esté marcada, por ejemplo "Acepto el aviso de privacidad".
    /// Valida en el servidor y también en el navegador (regla "debeaceptar" de validacion-es.js).
    /// </summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false)]
    public sealed class DebeAceptarAttribute : ValidationAttribute, IClientModelValidator
    {
        public DebeAceptarAttribute() : base("Debe aceptar para continuar.")
        {
        }

        public override bool IsValid(object? value)
        {
            return value is bool aceptado && aceptado;
        }

        public void AddValidation(ClientModelValidationContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            var mensaje = FormatErrorMessage(context.ModelMetadata.GetDisplayName());
            AgregarAtributo(context.Attributes, "data-val", "true");
            AgregarAtributo(context.Attributes, "data-val-debeaceptar", mensaje);
            // Reemplaza el mensaje implícito en inglés que MVC añade a los bool no anulables ("The ... field is required.").
            context.Attributes["data-val-required"] = mensaje;
        }

        private static void AgregarAtributo(IDictionary<string, string> atributos, string clave, string valor)
        {
            if (!atributos.ContainsKey(clave))
            {
                atributos.Add(clave, valor);
            }
        }
    }
}
