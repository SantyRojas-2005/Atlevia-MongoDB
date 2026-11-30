using System.Globalization;
using System.Text;

namespace MoldeMVC_Core.Models
{
    /// <summary>
    /// Genera el PDF del comprobante académico (PDF 1.4 escrito a mano, sin librerías externas):
    /// encabezado de marca, datos del emisor y de la operación, tabla de tramos con paginación,
    /// bloque de totales y leyenda legal. Usa Helvetica con codificación WinAnsi (acentos y ñ correctos).
    /// </summary>
    public static class ComprobantePdfBuilder
    {
        private const double AnchoPagina = 595;
        private const double AltoPagina = 842;
        private const double MargenIzq = 40;
        private const double MargenDer = 555;
        private const double AnchoUtil = MargenDer - MargenIzq;
        private const double AlturaFila = 28;
        private const double LimiteInferior = 70;

        private static readonly double[] Azul = { 0.043, 0.106, 0.239 };
        private static readonly double[] Dorado = { 0.788, 0.663, 0.431 };
        private static readonly double[] Marfil = { 0.969, 0.957, 0.925 };
        private static readonly double[] Acero = { 0.235, 0.294, 0.431 };
        private static readonly double[] Gris = { 0.55, 0.58, 0.64 };
        private static readonly double[] LineaSuave = { 0.85, 0.83, 0.78 };
        private static readonly double[] Blanco = { 1, 1, 1 };
        private static readonly double[] Verde = { 0.098, 0.529, 0.329 };
        private static readonly double[] Rojo = { 0.78, 0.18, 0.24 };

        private enum Alineacion { Izquierda, Centro, Derecha }

        // Anchos de glifo de Helvetica y Helvetica-Bold (AFM) para los caracteres ASCII 32..126
        private static readonly int[] AnchoNormal =
        {
            278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
            556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
            1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
            667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
            333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
            556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584
        };

        private static readonly int[] AnchoNegrita =
        {
            278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278,
            556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 333, 333, 584, 584, 584, 611,
            975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778,
            667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556,
            333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611,
            611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280, 389, 584
        };

        public static byte[] GenerarPdf(ComprobanteResumen d)
        {
            var paginas = new List<StringBuilder>();
            double y = 0;

            StringBuilder NuevaPagina(bool primera)
            {
                var sb = new StringBuilder();
                paginas.Add(sb);
                if (primera)
                {
                    DibujarEncabezado(sb, d);
                    y = 690;
                }
                else
                {
                    Rect(sb, 0, AltoPagina - 38, AnchoPagina, 38, Azul);
                    Rect(sb, 0, AltoPagina - 41, AnchoPagina, 3, Dorado);
                    Texto(sb, MargenIzq, AltoPagina - 25, "ALTÉVIA", true, 12, Blanco, Alineacion.Izquierda, 2);
                    Texto(sb, MargenDer, AltoPagina - 25, d.Numero + " (continuación)", false, 9, Dorado, Alineacion.Derecha);
                    y = AltoPagina - 70;
                }
                return sb;
            }

            var pag = NuevaPagina(true);

            // ---- Título del documento y estado ----
            var tituloCompleto = d.TipoDescripcion ?? string.Empty;
            var posParentesis = tituloCompleto.IndexOf(" (", StringComparison.Ordinal);
            var titulo = posParentesis > 0 ? tituloCompleto.Substring(0, posParentesis) : tituloCompleto;
            var aclaracion = posParentesis > 0 ? tituloCompleto.Substring(posParentesis + 1).Trim('(', ')', ' ') : string.Empty;
            Texto(pag, MargenIzq, y, Ajustar(titulo, true, 15, 390), true, 15, Azul);
            Texto(pag, MargenIzq, y - 17, "Nº " + d.Numero + (aclaracion.Length > 0 ? "   ·   " + aclaracion : string.Empty), false, 9, Acero);
            var colorEstado = string.Equals(d.Estado, "EMITIDO", StringComparison.OrdinalIgnoreCase) ? Verde : Rojo;
            Rect(pag, MargenDer - 80, y - 6, 80, 20, colorEstado);
            Texto(pag, MargenDer - 40, y, (d.Estado ?? string.Empty).ToUpperInvariant(), true, 8, Blanco, Alineacion.Centro, 1);
            Linea(pag, MargenIzq, y - 28, MargenDer, y - 28, 0.8, Dorado);
            y -= 44;

            // ---- Datos del emisor y de la operación ----
            var izquierda = new List<(string Etiqueta, string Valor)> { ("Emisor", d.Emisor.nombreComercial) };
            if (!EsPendiente(d.Emisor.identificacion)) izquierda.Add(("RUC / Id", d.Emisor.identificacion));
            if (!EsPendiente(d.Emisor.direccion)) izquierda.Add(("Dirección", d.Emisor.direccion));
            if (!string.IsNullOrWhiteSpace(d.Emisor.telefono)) izquierda.Add(("Teléfono", d.Emisor.telefono!));
            if (!string.IsNullOrWhiteSpace(d.Emisor.correo)) izquierda.Add(("Correo", d.Emisor.correo!));

            var derecha = new List<(string Etiqueta, string Valor)>
            {
                ("Titular", d.ClienteNombre),
                ("Reserva", d.CodigoReserva),
                ("Emisión", d.FechaEmisionHoraTexto)
            };
            var partesPago = (d.PagoResumen ?? string.Empty).Split(" · ", 2, StringSplitOptions.RemoveEmptyEntries);
            if (partesPago.Length == 2)
            {
                derecha.Add(("Pago", partesPago[0]));
                derecha.Add(("Operación", partesPago[1]));
            }
            else
            {
                derecha.Add(("Pago", d.PagoResumen ?? "-"));
            }

            int filas = Math.Max(izquierda.Count, derecha.Count);
            double altoCaja = 34 + filas * 15;
            Rect(pag, MargenIzq, y - altoCaja, AnchoUtil, altoCaja, Marfil);
            Rect(pag, MargenIzq, y - altoCaja, 3, altoCaja, Dorado);
            Texto(pag, 54, y - 16, "EMISOR", true, 7.5, Dorado, Alineacion.Izquierda, 1.5);
            Texto(pag, 310, y - 16, "DATOS DE LA OPERACIÓN", true, 7.5, Dorado, Alineacion.Izquierda, 1.5);
            for (int i = 0; i < izquierda.Count; i++)
            {
                double fy = y - 33 - i * 15;
                Texto(pag, 54, fy, izquierda[i].Etiqueta, false, 8, Gris);
                Texto(pag, 112, fy, Ajustar(izquierda[i].Valor, i == 0, 9, 180), i == 0, 9, Azul);
            }
            for (int i = 0; i < derecha.Count; i++)
            {
                double fy = y - 33 - i * 15;
                Texto(pag, 310, fy, derecha[i].Etiqueta, false, 8, Gris);
                Texto(pag, 366, fy, Ajustar(derecha[i].Valor, false, 9, 185), false, 9, Azul);
            }
            y -= altoCaja + 26;

            // ---- Tabla de tramos ----
            Texto(pag, MargenIzq, y, "DETALLE DE TRAMOS, PASAJEROS Y ASIENTOS", true, 8, Dorado, Alineacion.Izquierda, 1.2);
            y -= 10;

            void EncabezadoTabla(StringBuilder sb)
            {
                y -= 20;
                Rect(sb, MargenIzq, y, AnchoUtil, 20, Azul);
                const double b = 7;
                Texto(sb, 46, y + b, "PASAJERO", true, 7, Blanco, Alineacion.Izquierda, 0.8);
                Texto(sb, 180, y + b, "VUELO", true, 7, Blanco, Alineacion.Izquierda, 0.8);
                Texto(sb, 234, y + b, "RUTA", true, 7, Blanco, Alineacion.Izquierda, 0.8);
                Texto(sb, 334, y + b, "FECHA Y HORARIO", true, 7, Blanco, Alineacion.Izquierda, 0.8);
                Texto(sb, 424, y + b, "ASIENTO", true, 7, Blanco, Alineacion.Izquierda, 0.8);
                Texto(sb, 549, y + b, "IMPORTE", true, 7, Blanco, Alineacion.Derecha, 0.8);
            }

            EncabezadoTabla(pag);

            int n = 0;
            foreach (var l in d.Lineas)
            {
                if (y - AlturaFila < LimiteInferior)
                {
                    pag = NuevaPagina(false);
                    EncabezadoTabla(pag);
                }

                y -= AlturaFila;
                if (n % 2 == 0) Rect(pag, MargenIzq, y, AnchoUtil, AlturaFila, Marfil);
                Linea(pag, MargenIzq, y, MargenDer, y, 0.4, LineaSuave);

                var pas = l.PasajeroAsociado;
                var vue = l.VueloAsociado;
                double arriba = y + AlturaFila - 12;
                double abajo = y + 6;

                Texto(pag, 46, arriba, Ajustar(pas?.NombreCompleto ?? "-", false, 8, 130), false, 8, Azul);
                if (pas != null && !string.IsNullOrWhiteSpace(pas.numeroDocumento))
                {
                    var doc = (pas.tipoDocumento?.codigo + " " + pas.numeroDocumento).Trim();
                    Texto(pag, 46, abajo, Ajustar(doc, false, 7, 120), false, 7, Gris);
                }

                Texto(pag, 180, arriba, vue?.CodigoVuelo ?? "-", true, 8.5, Azul);
                Texto(pag, 234, arriba, Ajustar(vue?.RutaLocalidadesTexto ?? "-", false, 8.5, 94), false, 8.5, Azul);
                if (vue?.ruta != null)
                {
                    Texto(pag, 234, abajo, vue.ruta.origen.codigoIATA + " > " + vue.ruta.destino.codigoIATA, false, 7, Gris);
                }

                Texto(pag, 334, arriba, vue?.FechaTexto ?? "-", false, 8.5, Azul);
                Texto(pag, 334, abajo, vue?.HorarioTexto ?? string.Empty, false, 7, Gris);
                Texto(pag, 424, arriba, l.CodigoAsiento, true, 8.5, Azul);
                Texto(pag, 549, arriba, l.ImporteTexto, false, 8.5, Azul, Alineacion.Derecha);
                n++;
            }

            // ---- Totales ----
            double espacioTotales = d.EsNotaCredito ? 150 : 120;
            if (y - espacioTotales < LimiteInferior)
            {
                pag = NuevaPagina(false);
            }

            y -= 18;
            const double xCaja = 305;
            const double anchoCaja = MargenDer - xCaja;
            if (d.EsNotaCredito)
            {
                FilaTotal(pag, ref y, xCaja, anchoCaja, "Importe original pagado", "$ " + d.ImporteBase.ToString("N2", CultureInfo.InvariantCulture) + " USD", Acero);
                FilaTotal(pag, ref y, xCaja, anchoCaja, "Retención por penalidad (20%)", "- " + d.PenalidadTexto, Rojo);
                y -= 30;
                Rect(pag, xCaja, y, anchoCaja, 30, Azul);
                Texto(pag, xCaja + 10, y + 11, "CRÉDITO NETO (80%)", true, 8, Blanco, Alineacion.Izquierda, 0.6);
                Texto(pag, MargenDer - 10, y + 10, d.NetoCreditoTexto, true, 12, Dorado, Alineacion.Derecha);
            }
            else
            {
                y -= 30;
                Rect(pag, xCaja, y, anchoCaja, 30, Azul);
                Texto(pag, xCaja + 10, y + 11, "TOTAL DE LA OPERACIÓN", true, 8, Blanco, Alineacion.Izquierda, 0.6);
                Texto(pag, MargenDer - 10, y + 10, d.ImporteTexto, true, 12, Dorado, Alineacion.Derecha);
            }

            // ---- Leyenda legal ----
            var leyenda = string.IsNullOrWhiteSpace(d.Emisor.leyendaComprobante)
                ? "Comprobante académico de una operación simulada. No constituye factura tributaria ni documento autorizado."
                : d.Emisor.leyendaComprobante;
            var lineasLeyenda = Envolver(leyenda, false, 8, AnchoUtil - 24);
            double altoLeyenda = 18 + lineasLeyenda.Count * 11;
            y -= 28;
            if (y - altoLeyenda < 50)
            {
                pag = NuevaPagina(false);
            }
            y -= altoLeyenda;
            Rect(pag, MargenIzq, y, AnchoUtil, altoLeyenda, Marfil);
            Rect(pag, MargenIzq, y, 3, altoLeyenda, Dorado);
            for (int i = 0; i < lineasLeyenda.Count; i++)
            {
                Texto(pag, 54, y + altoLeyenda - 15 - i * 11, lineasLeyenda[i], false, 8, Acero);
            }

            // ---- Pie de página en todas las páginas ----
            for (int i = 0; i < paginas.Count; i++)
            {
                var sb = paginas[i];
                Linea(sb, MargenIzq, 50, MargenDer, 50, 0.8, Dorado);
                Texto(sb, MargenIzq, 36, "ALTÉVIA · Aerolínea VIP · Comprobante académico " + d.Numero, false, 7, Gris);
                Texto(sb, MargenDer, 36, "Página " + (i + 1) + " de " + paginas.Count, false, 7, Gris, Alineacion.Derecha);
            }

            return EnsamblarPdf(paginas);
        }

        private static void DibujarEncabezado(StringBuilder sb, ComprobanteResumen d)
        {
            Rect(sb, 0, AltoPagina - 118, AnchoPagina, 118, Azul);
            Rect(sb, 0, AltoPagina - 121, AnchoPagina, 3, Dorado);
            Texto(sb, MargenIzq, AltoPagina - 58, "ALTÉVIA", true, 28, Blanco, Alineacion.Izquierda, 5);
            Texto(sb, MargenIzq, AltoPagina - 78, "AEROLÍNEA VIP  ·  BEYOND THE HORIZON", false, 8, Dorado, Alineacion.Izquierda, 1.8);
            Texto(sb, MargenDer, AltoPagina - 50, "COMPROBANTE ACADÉMICO", true, 11, Blanco, Alineacion.Derecha, 1);
            Texto(sb, MargenDer, AltoPagina - 68, d.Numero, true, 12, Dorado, Alineacion.Derecha);
            Texto(sb, MargenDer, AltoPagina - 86, "Emitido el " + d.FechaEmisionHoraTexto, false, 8, Blanco, Alineacion.Derecha);
        }

        private static void FilaTotal(StringBuilder sb, ref double y, double x, double ancho, string etiqueta, string valor, double[] color)
        {
            y -= 20;
            Rect(sb, x, y, ancho, 20, Marfil);
            Linea(sb, x, y, x + ancho, y, 0.4, LineaSuave);
            Texto(sb, x + 10, y + 7, etiqueta, false, 8.5, color);
            Texto(sb, x + ancho - 10, y + 7, valor, true, 8.5, color, Alineacion.Derecha);
        }

        private static byte[] EnsamblarPdf(List<StringBuilder> paginas)
        {
            var objetos = new List<string>
            {
                "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"
            };

            var kids = new StringBuilder();
            for (int i = 0; i < paginas.Count; i++)
            {
                kids.Append(5 + 2 * i).Append(" 0 R ");
            }
            objetos.Add("2 0 obj\n<< /Type /Pages /Kids [" + kids.ToString().TrimEnd() + "] /Count " + paginas.Count + " >>\nendobj\n");
            objetos.Add("3 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n");
            objetos.Add("4 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>\nendobj\n");

            for (int i = 0; i < paginas.Count; i++)
            {
                int objPagina = 5 + 2 * i;
                int objContenido = 6 + 2 * i;
                var contenido = paginas[i].ToString();
                objetos.Add(objPagina + " 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents " + objContenido +
                            " 0 R /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> >>\nendobj\n");
                objetos.Add(objContenido + " 0 obj\n<< /Length " + Encoding.ASCII.GetByteCount(contenido) + " >>\nstream\n" + contenido + "endstream\nendobj\n");
            }

            var pdf = new StringBuilder();
            pdf.Append("%PDF-1.4\n");
            var offsets = new List<int> { 0 };
            foreach (var obj in objetos)
            {
                offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
                pdf.Append(obj);
            }

            var xrefOffset = Encoding.ASCII.GetByteCount(pdf.ToString());
            pdf.Append("xref\n0 " + offsets.Count + "\n");
            pdf.Append("0000000000 65535 f \n");
            for (int i = 1; i < offsets.Count; i++)
            {
                pdf.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            }

            pdf.Append("trailer\n<< /Size " + offsets.Count + " /Root 1 0 R >>\nstartxref\n" + xrefOffset + "\n%%EOF");
            return Encoding.ASCII.GetBytes(pdf.ToString());
        }

        // ------------------------- Primitivas de dibujo -------------------------

        private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        private static string Col(double[] c) => Num(c[0]) + " " + Num(c[1]) + " " + Num(c[2]);

        private static void Rect(StringBuilder sb, double x, double y, double w, double h, double[] color)
        {
            sb.Append(Col(color)).Append(" rg ")
              .Append(Num(x)).Append(' ').Append(Num(y)).Append(' ').Append(Num(w)).Append(' ').Append(Num(h))
              .Append(" re f\n");
        }

        private static void Linea(StringBuilder sb, double x1, double y1, double x2, double y2, double grosor, double[] color)
        {
            sb.Append(Col(color)).Append(" RG ").Append(Num(grosor)).Append(" w ")
              .Append(Num(x1)).Append(' ').Append(Num(y1)).Append(" m ")
              .Append(Num(x2)).Append(' ').Append(Num(y2)).Append(" l S\n");
        }

        private static void Texto(StringBuilder sb, double x, double y, string? texto, bool negrita, double tamano, double[] color,
            Alineacion alineacion = Alineacion.Izquierda, double espaciado = 0)
        {
            if (string.IsNullOrEmpty(texto)) return;

            double ancho = Ancho(texto, negrita, tamano) + espaciado * texto.Length;
            double px = alineacion == Alineacion.Derecha ? x - ancho
                      : alineacion == Alineacion.Centro ? x - ancho / 2
                      : x;
            var fuente = negrita ? "F2" : "F1";

            sb.Append("BT /").Append(fuente).Append(' ').Append(Num(tamano)).Append(" Tf ")
              .Append(Num(espaciado)).Append(" Tc ")
              .Append(Col(color)).Append(" rg ")
              .Append(Num(px)).Append(' ').Append(Num(y)).Append(" Td (")
              .Append(Escapar(texto)).Append(") Tj ET\n");
        }

        // ------------------------- Utilidades de texto -------------------------

        private static bool EsPendiente(string? valor) =>
            string.IsNullOrWhiteSpace(valor) || valor.Contains("PENDIENTE", StringComparison.OrdinalIgnoreCase);

        private static string Limpiar(string? texto)
        {
            if (string.IsNullOrEmpty(texto)) return string.Empty;

            var sb = new StringBuilder();
            foreach (var ch in texto.Normalize(NormalizationForm.FormC))
            {
                switch (ch)
                {
                    case '→': sb.Append('>'); break;
                    case '–':
                    case '—': sb.Append('-'); break;
                    case '“':
                    case '”': sb.Append('"'); break;
                    case '‘':
                    case '’': sb.Append('\''); break;
                    case '…': sb.Append("..."); break;
                    default:
                        if (ch < 32 || (ch >= 127 && ch < 160)) sb.Append(' ');
                        else if (ch > 255) sb.Append('?');
                        else sb.Append(ch);
                        break;
                }
            }
            return sb.ToString();
        }

        private static string Escapar(string texto)
        {
            var sb = new StringBuilder();
            foreach (var ch in Limpiar(texto))
            {
                if (ch == '\\' || ch == '(' || ch == ')')
                {
                    sb.Append('\\').Append(ch);
                }
                else if (ch < 127)
                {
                    sb.Append(ch);
                }
                else
                {
                    sb.Append('\\').Append(Convert.ToString((int)ch, 8).PadLeft(3, '0'));
                }
            }
            return sb.ToString();
        }

        private static double Ancho(string texto, bool negrita, double tamano)
        {
            var tabla = negrita ? AnchoNegrita : AnchoNormal;
            double total = 0;
            foreach (var ch in Limpiar(texto).Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                int idx = ch - 32;
                total += idx >= 0 && idx < tabla.Length ? tabla[idx] : (ch == '·' ? 278 : 556);
            }
            return total * tamano / 1000.0;
        }

        private static string Ajustar(string? texto, bool negrita, double tamano, double anchoMax)
        {
            var t = Limpiar(texto);
            if (Ancho(t, negrita, tamano) <= anchoMax) return t;
            while (t.Length > 1 && Ancho(t + "...", negrita, tamano) > anchoMax)
            {
                t = t.Substring(0, t.Length - 1);
            }
            return t.TrimEnd() + "...";
        }

        private static List<string> Envolver(string texto, bool negrita, double tamano, double anchoMax)
        {
            var lineas = new List<string>();
            var actual = string.Empty;
            foreach (var palabra in Limpiar(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidata = actual.Length == 0 ? palabra : actual + " " + palabra;
                if (actual.Length > 0 && Ancho(candidata, negrita, tamano) > anchoMax)
                {
                    lineas.Add(actual);
                    actual = palabra;
                }
                else
                {
                    actual = candidata;
                }
            }
            if (actual.Length > 0) lineas.Add(actual);
            return lineas;
        }
    }
}
