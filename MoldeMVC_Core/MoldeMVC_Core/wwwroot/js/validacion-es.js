/*
 * Mensajes de validación en español.
 *  1) Burbujas de validación del navegador (campos required, min, max, email, etc.), que de otro modo
 *     aparecen en el idioma del navegador (por ejemplo "Value must be less than or equal to 7.").
 *  2) Mensajes por defecto de jQuery Validate (por ejemplo "Please enter no more than 14 characters.").
 *  3) Regla "debeaceptar" para casillas que deben estar marcadas (atributo DebeAceptar), p. ej. el aviso de privacidad.
 * Se carga en el layout (parte 1) y otra vez después de jquery.validate (partes 2 y 3). Es seguro cargarlo dos veces.
 */
(function () {
    "use strict";

    // ---------- 1) Validación nativa del navegador ----------
    if (!window.__validacionNativaEs) {
        window.__validacionNativaEs = true;

        var formatearFecha = function (iso) {
            var m = /^(\d{4})-(\d{2})-(\d{2})/.exec(iso || "");
            return m ? m[3] + "/" + m[2] + "/" + m[1] : iso;
        };
        var esTipoFecha = function (tipo) {
            return tipo === "date" || tipo === "datetime-local" || tipo === "month" || tipo === "week" || tipo === "time";
        };
        var formatearLimite = function (el, valor) {
            return (el.type === "date" || el.type === "datetime-local") ? formatearFecha(valor) : valor;
        };

        var mensajeNativo = function (el) {
            var v = el.validity;
            if (!v || v.valid) return "";
            var tipo = (el.type || "").toLowerCase();
            var etiqueta = (el.tagName || "").toLowerCase();

            if (v.valueMissing) {
                if (etiqueta === "select") return "Seleccione una opción de la lista.";
                if (tipo === "checkbox") return "Marque esta casilla para continuar.";
                if (tipo === "radio") return "Seleccione una de las opciones.";
                if (tipo === "file") return "Seleccione un archivo.";
                return "Complete este campo.";
            }
            if (v.typeMismatch) {
                if (tipo === "email") return "Ingrese un correo electrónico válido (por ejemplo, nombre@dominio.com).";
                if (tipo === "url") return "Ingrese una dirección web válida (por ejemplo, https://sitio.com).";
                return "El valor ingresado no tiene el formato correcto.";
            }
            if (v.patternMismatch) return el.title ? el.title : "El valor ingresado no tiene el formato solicitado.";
            if (v.tooLong) return "Ingrese como máximo " + el.maxLength + " caracteres.";
            if (v.tooShort) return "Ingrese al menos " + el.minLength + " caracteres.";
            if (v.rangeUnderflow || v.rangeOverflow) {
                var tieneMin = el.min !== "" && el.min != null;
                var tieneMax = el.max !== "" && el.max != null;
                if (esTipoFecha(tipo)) {
                    if (v.rangeUnderflow) return "Seleccione una fecha igual o posterior al " + formatearLimite(el, el.min) + ".";
                    return "Seleccione una fecha igual o anterior al " + formatearLimite(el, el.max) + ".";
                }
                if (tieneMin && tieneMax) return "Ingrese un valor entre " + el.min + " y " + el.max + ".";
                if (v.rangeUnderflow) return "Ingrese un valor mayor o igual a " + el.min + ".";
                return "Ingrese un valor menor o igual a " + el.max + ".";
            }
            if (v.stepMismatch) {
                return el.step && el.step !== "any" ? "Ingrese un valor válido (múltiplo de " + el.step + ")." : "Ingrese un valor válido.";
            }
            if (v.badInput) {
                if (tipo === "number") return "Ingrese un número válido.";
                if (esTipoFecha(tipo)) return "Ingrese una fecha válida.";
                return "El valor ingresado no es válido.";
            }
            return "";
        };

        // Al fallar la validación nativa se reemplaza el texto de la burbuja por uno en español
        document.addEventListener("invalid", function (e) {
            var el = e.target;
            if (!el || typeof el.setCustomValidity !== "function") return;
            el.setCustomValidity("");
            var msg = mensajeNativo(el);
            if (msg) el.setCustomValidity(msg);
        }, true);

        // Cuando la persona corrige el campo se limpia el mensaje propio para que se vuelva a evaluar
        ["input", "change"].forEach(function (nombre) {
            document.addEventListener(nombre, function (e) {
                var el = e.target;
                if (el && typeof el.setCustomValidity === "function") el.setCustomValidity("");
            }, true);
        });
    }

    // ---------- 2) Mensajes por defecto de jQuery Validate ----------
    var $ = window.jQuery;
    if ($ && $.validator && !$.validator.__mensajesEs) {
        $.validator.__mensajesEs = true;
        $.extend($.validator.messages, {
            required: "Este campo es obligatorio.",
            remote: "Corrija este campo.",
            email: "Ingrese un correo electrónico válido.",
            url: "Ingrese una dirección web válida.",
            date: "Ingrese una fecha válida.",
            dateISO: "Ingrese una fecha válida (AAAA-MM-DD).",
            number: "Ingrese un número válido.",
            digits: "Ingrese solo dígitos.",
            equalTo: "Los valores ingresados no coinciden.",
            creditcard: "Ingrese un número de tarjeta válido.",
            maxlength: $.validator.format("Ingrese como máximo {0} caracteres."),
            minlength: $.validator.format("Ingrese al menos {0} caracteres."),
            rangelength: $.validator.format("Ingrese un valor de entre {0} y {1} caracteres."),
            range: $.validator.format("Ingrese un valor entre {0} y {1}."),
            max: $.validator.format("Ingrese un valor menor o igual a {0}."),
            min: $.validator.format("Ingrese un valor mayor o igual a {0}."),
            step: $.validator.format("Ingrese un múltiplo de {0}.")
        });
    }

    // ---------- 3) Casillas que deben estar marcadas (data-val-debeaceptar) ----------
    if ($ && $.validator && $.validator.unobtrusive && !$.validator.methods.debeaceptar) {
        $.validator.addMethod("debeaceptar", function (valor, elemento) {
            return !!elemento.checked;
        });
        $.validator.unobtrusive.adapters.addBool("debeaceptar");
    }
})();
