using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CapturaTela.Services
{
    /// <summary>Passo do PDF. Seções são títulos sem print e sem número.</summary>
    public sealed record ProcedureStep(
        BitmapSource? Image,
        string Description,
        string Note,
        bool IsSection);


    /// <summary>Procedimento pronto para virar PDF.</summary>
    public sealed record ProcedureDocument(
        string Title,
        string Introduction,
        IReadOnlyList<ProcedureStep> Steps,
        DateTime Created);


    /*
     * Gera o PDF do procedimento (A4), sem bibliotecas externas.
     *
     * - Fontes padrão do PDF (Helvetica) com acentuação (WinAnsi)
     * - Prints embutidos como JPEG
     * - Quebra de linha e de página automáticas
     * - Rodapé com "Página X de Y"
     *
     * As medidas do texto usam a Arial, que tem as mesmas larguras
     * da Helvetica.
     */
    public static class ProcedurePdfExporter
    {
        private const double PageW = 595.28;
        private const double PageH = 841.89;
        private const double Margin = 50;
        private const double FooterSpace = 28;
        private const double ContentW = PageW - 2 * Margin;
        // Altura máxima do print: cabem dois passos por página A4
        private const double MaxImageH = 285;

        private static readonly Encoding WinAnsi;

        static ProcedurePdfExporter()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            WinAnsi = Encoding.GetEncoding(1252);
        }


        public static void Export(
            ProcedureDocument document,
            string path)
        {
            PdfBuilder pdf = new PdfBuilder(document.Title);

            Layout layout = new Layout(pdf);

            // ---------------- Cabeçalho ----------------
            layout.Text("PROCEDIMENTO", Font.Bold, 9, Accent);
            layout.Gap(4);

            string title =
                string.IsNullOrWhiteSpace(document.Title) ? "Procedimento" : document.Title.Trim();

            layout.Paragraph(title, Font.Bold, 20, Dark, 24);
            layout.Gap(4);

            int count = document.Steps.Count(s => !s.IsSection);

            layout.Paragraph(
                $"Gerado em {document.Created:dd/MM/yyyy} às {document.Created:HH:mm}  •  {count} {(count == 1 ? "passo" : "passos")}",
                Font.Regular, 10, Gray, 14);

            if (!string.IsNullOrWhiteSpace(document.Introduction))
            {
                layout.Gap(10);
                layout.Paragraph(document.Introduction.Trim(), Font.Regular, 11, Dark, 15);
            }

            layout.Gap(12);
            layout.Separator();
            layout.Gap(16);

            // ---------------- Passos ----------------
            int number = 0;

            foreach (ProcedureStep step in document.Steps)
            {
                if (step.IsSection || step.Image == null)
                {
                    layout.Section(
                        string.IsNullOrWhiteSpace(step.Description) ? "Seção" : step.Description.Trim(),
                        step.Note?.Trim() ?? "");

                    continue;
                }

                number++;

                layout.Step(
                    number,
                    string.IsNullOrWhiteSpace(step.Description) ? $"Passo {number}" : step.Description.Trim(),
                    step.Note?.Trim() ?? "",
                    step.Image);
            }

            // ---------------- Rodapé ----------------
            for (int p = 0; p < pdf.Pages.Count; p++)
            {
                StringBuilder content = pdf.Pages[p].Content;

                content.Append(Line(Margin, PageH - (PageH - FooterSpace + 6), PageW - Margin, PageH - (PageH - FooterSpace + 6), LightGray));

                string left = "Gerado pelo CapturaTela";
                string right = $"Página {p + 1} de {pdf.Pages.Count}";

                content.Append(TextOp(left, Font.Regular, 8, Gray, Margin, FooterSpace - 16));
                content.Append(TextOp(right, Font.Regular, 8, Gray, PageW - Margin - Measure(right, Font.Regular, 8), FooterSpace - 16));
            }

            File.WriteAllBytes(path, pdf.Build());
        }


        // =====================================================
        // DIAGRAMAÇÃO
        // =====================================================

        private sealed class Layout
        {
            private readonly PdfBuilder _pdf;
            private double _y;   // distância do topo da página

            public Layout(PdfBuilder pdf)
            {
                _pdf = pdf;
                NewPage();
            }

            private PdfPage Page => _pdf.Pages[^1];

            private double Bottom => PageH - Margin - FooterSpace;

            private void NewPage()
            {
                _pdf.AddPage();
                _y = Margin;
            }

            private void Ensure(double height)
            {
                if (_y + height > Bottom && _y > Margin)
                    NewPage();
            }

            public void Gap(double height) =>
                _y += height;

            public void Text(string text, Font font, double size, (double, double, double) color)
            {
                Ensure(size + 4);
                Page.Content.Append(TextOp(text, font, size, color, Margin, PageH - _y - size));
                _y += size + 2;
            }

            public void Paragraph(string text, Font font, double size, (double, double, double) color, double lineHeight)
            {
                foreach (string line in Wrap(text, font, size, ContentW))
                {
                    Ensure(lineHeight);
                    Page.Content.Append(TextOp(line, font, size, color, Margin, PageH - _y - size));
                    _y += lineHeight;
                }
            }

            public void Separator()
            {
                Page.Content.Append(Line(Margin, PageH - _y, PageW - Margin, PageH - _y, LightGray));
            }

            public void Section(string title, string text)
            {
                List<string> titleLines = Wrap(title, Font.Bold, 14, ContentW);
                List<string> textLines = string.IsNullOrEmpty(text) ? new() : Wrap(text, Font.Regular, 11, ContentW);

                // Título junto com o começo do próximo passo
                Ensure(titleLines.Count * 18 + textLines.Count * 15 + 120);

                _y += 4;

                foreach (string line in titleLines)
                {
                    Page.Content.Append(TextOp(line, Font.Bold, 14, Accent, Margin, PageH - _y - 14));
                    _y += 18;
                }

                Page.Content.Append(Line(Margin, PageH - _y - 2, PageW - Margin, PageH - _y - 2, LightGray));
                _y += 10;

                foreach (string line in textLines)
                {
                    Page.Content.Append(TextOp(line, Font.Regular, 11, Dark, Margin, PageH - _y - 11));
                    _y += 15;
                }

                _y += 12;
            }


            public void Step(int number, string description, string note, BitmapSource image)
            {
                List<string> descLines = Wrap(description, Font.Regular, 11, ContentW - 34);
                List<string> noteLines = string.IsNullOrEmpty(note) ? new() : Wrap("Obs.: " + note, Font.Italic, 10, ContentW - 34);

                // Tamanho do print no papel (96 dpi -> pontos, limitado à página)
                double imgW = Math.Min(ContentW, image.PixelWidth * 0.75);
                double imgH = imgW * image.PixelHeight / image.PixelWidth;

                if (imgH > MaxImageH)
                {
                    imgH = MaxImageH;
                    imgW = imgH * image.PixelWidth / image.PixelHeight;
                }

                double textH = Math.Max(24, descLines.Count * 15 + noteLines.Count * 14 + 6);
                double blockH = textH + 8 + imgH + 26;

                // O passo inteiro na mesma página, sempre que couber
                double fullPage = Bottom - Margin;

                if (blockH > fullPage)
                {
                    double shrink = (fullPage - textH - 34) / imgH;
                    imgW *= shrink;
                    imgH *= shrink;
                    blockH = textH + 8 + imgH + 26;
                }

                Ensure(blockH);

                // Número em círculo
                double cx = Margin + 11, cy = PageH - _y - 11;
                Page.Content.Append(Circle(cx, cy, 11, Accent));

                string n = number.ToString(CultureInfo.InvariantCulture);
                double nw = Measure(n, Font.Bold, 10);
                Page.Content.Append(TextOp(n, Font.Bold, 10, (1, 1, 1), cx - nw / 2, cy - 3.6));

                // Descrição e observação
                double textY = _y + 3;

                foreach (string line in descLines)
                {
                    Page.Content.Append(TextOp(line, Font.Regular, 11, Dark, Margin + 34, PageH - textY - 11));
                    textY += 15;
                }

                foreach (string line in noteLines)
                {
                    Page.Content.Append(TextOp(line, Font.Italic, 10, Gray, Margin + 34, PageH - textY - 10));
                    textY += 14;
                }

                _y += textH + 8;

                // Print com borda fina
                string name = _pdf.AddImage(image);
                Page.Images.Add(name);

                double x = Margin + (ContentW - imgW) / 2;
                double pdfY = PageH - _y - imgH;

                Page.Content.Append(FormattableString.Invariant(
                    $"q {imgW:0.##} 0 0 {imgH:0.##} {x:0.##} {pdfY:0.##} cm /{name} Do Q\n"));

                Page.Content.Append(FormattableString.Invariant(
                    $"0.82 0.84 0.88 RG 0.6 w {x:0.##} {pdfY:0.##} {imgW:0.##} {imgH:0.##} re S\n"));

                _y += imgH + 26;
            }
        }


        // =====================================================
        // TEXTO
        // =====================================================

        private enum Font { Regular, Bold, Italic }

        private static readonly (double, double, double) Dark = (0.09, 0.11, 0.16);
        private static readonly (double, double, double) Gray = (0.42, 0.45, 0.50);
        private static readonly (double, double, double) LightGray = (0.85, 0.87, 0.90);
        private static readonly (double, double, double) Accent = (0.15, 0.39, 0.92);


        private static string FontName(Font font) =>
            font switch { Font.Bold => "F2", Font.Italic => "F3", _ => "F1" };


        private static double Measure(string text, Font font, double size)
        {
            Typeface typeface =
                new Typeface(
                    new FontFamily("Arial"),
                    font == Font.Italic ? FontStyles.Italic : FontStyles.Normal,
                    font == Font.Bold ? FontWeights.Bold : FontWeights.Normal,
                    FontStretches.Normal);

            FormattedText formatted =
                new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, Brushes.Black, 1.0);

            return formatted.WidthIncludingTrailingWhitespace;
        }


        private static List<string> Wrap(string text, Font font, double size, double width)
        {
            List<string> lines = new();

            foreach (string paragraph in text.Replace("\r", "").Split('\n'))
            {
                string current = "";

                foreach (string word in paragraph.Split(' '))
                {
                    string candidate = current.Length == 0 ? word : current + " " + word;

                    if (Measure(candidate, font, size) <= width)
                    {
                        current = candidate;
                        continue;
                    }

                    if (current.Length > 0)
                        lines.Add(current);

                    // Palavra maior que a linha: quebra por caracteres
                    current = word;

                    while (Measure(current, font, size) > width && current.Length > 1)
                    {
                        int cut = current.Length - 1;
                        while (cut > 1 && Measure(current[..cut], font, size) > width)
                            cut--;

                        lines.Add(current[..cut]);
                        current = current[cut..];
                    }
                }

                lines.Add(current);
            }

            return lines;
        }


        private static string TextOp(string text, Font font, double size, (double R, double G, double B) color, double x, double y)
        {
            return FormattableString.Invariant(
                $"BT /{FontName(font)} {size:0.##} Tf {color.R:0.###} {color.G:0.###} {color.B:0.###} rg {x:0.##} {y:0.##} Td ({Escape(text)}) Tj ET\n");
        }


        private static string Line(double x1, double y1, double x2, double y2, (double R, double G, double B) color)
        {
            return FormattableString.Invariant(
                $"{color.R:0.###} {color.G:0.###} {color.B:0.###} RG 0.8 w {x1:0.##} {y1:0.##} m {x2:0.##} {y2:0.##} l S\n");
        }


        private static string Circle(double cx, double cy, double r, (double R, double G, double B) color)
        {
            const double k = 0.5523;
            double c = r * k;

            return
                FormattableString.Invariant($"{color.R:0.###} {color.G:0.###} {color.B:0.###} rg ") +
                FormattableString.Invariant($"{cx + r:0.##} {cy:0.##} m ") +
                FormattableString.Invariant($"{cx + r:0.##} {cy + c:0.##} {cx + c:0.##} {cy + r:0.##} {cx:0.##} {cy + r:0.##} c ") +
                FormattableString.Invariant($"{cx - c:0.##} {cy + r:0.##} {cx - r:0.##} {cy + c:0.##} {cx - r:0.##} {cy:0.##} c ") +
                FormattableString.Invariant($"{cx - r:0.##} {cy - c:0.##} {cx - c:0.##} {cy - r:0.##} {cx:0.##} {cy - r:0.##} c ") +
                FormattableString.Invariant(
                $"{cx + c:0.##} {cy - r:0.##} {cx + r:0.##} {cy - c:0.##} {cx + r:0.##} {cy:0.##} c f\n");
        }


        // Texto em WinAnsi (acentos) com escapes do PDF
        private static string Escape(string text)
        {
            byte[] bytes = WinAnsi.GetBytes(text);
            StringBuilder builder = new(bytes.Length + 8);

            foreach (byte b in bytes)
            {
                if (b is (byte)'(' or (byte)')' or (byte)'\\')
                    builder.Append('\\').Append((char)b);
                else if (b < 32 || b > 126)
                    builder.Append('\\').Append(Convert.ToString(b, 8).PadLeft(3, '0'));
                else
                    builder.Append((char)b);
            }

            return builder.ToString();
        }


        // =====================================================
        // ESTRUTURA DO PDF
        // =====================================================

        private sealed class PdfPage
        {
            public StringBuilder Content { get; } = new();
            public List<string> Images { get; } = new();
        }


        private sealed class PdfBuilder
        {
            private readonly string _title;
            private readonly List<(string Name, byte[] Jpeg, int W, int H)> _images = new();

            public List<PdfPage> Pages { get; } = new();

            public PdfBuilder(string title) => _title = title;

            public void AddPage() => Pages.Add(new PdfPage());

            public string AddImage(BitmapSource image)
            {
                // Prints muito grandes são reduzidos (PDF mais leve)
                BitmapSource source = image;

                if (source.PixelWidth > 1600)
                {
                    double scale = 1600.0 / source.PixelWidth;
                    source = new TransformedBitmap(source, new ScaleTransform(scale, scale));
                }

                FormatConvertedBitmap rgb =
                    new FormatConvertedBitmap(source, PixelFormats.Bgr24, null, 0);

                JpegBitmapEncoder encoder = new() { QualityLevel = 88 };
                encoder.Frames.Add(BitmapFrame.Create(rgb));

                using MemoryStream stream = new();
                encoder.Save(stream);

                string name = $"Im{_images.Count + 1}";
                _images.Add((name, stream.ToArray(), rgb.PixelWidth, rgb.PixelHeight));

                return name;
            }

            public byte[] Build()
            {
                // Numeração: 1 catálogo, 2 páginas, 3-5 fontes, 6 info,
                // depois imagens, depois (conteúdo, página) de cada página
                int firstImage = 7;
                int firstPage = firstImage + _images.Count;

                List<byte[]> objects = new();

                objects.Add(Ascii("<< /Type /Catalog /Pages 2 0 R >>"));

                string kids = string.Join(" ", Enumerable.Range(0, Pages.Count).Select(i => $"{firstPage + i * 2 + 1} 0 R"));
                objects.Add(Ascii($"<< /Type /Pages /Kids [{kids}] /Count {Pages.Count} >>"));

                objects.Add(Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"));
                objects.Add(Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"));
                objects.Add(Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Oblique /Encoding /WinAnsiEncoding >>"));

                objects.Add(Ascii(
                    $"<< /Title ({Escape(_title)}) /Producer (CapturaTela) /Creator (CapturaTela - Gravador de passos) " +
                    $"/CreationDate (D:{DateTime.Now:yyyyMMddHHmmss}) >>"));

                foreach (var (_, jpeg, w, h) in _images)
                {
                    objects.Add(Concat(
                        Ascii($"<< /Type /XObject /Subtype /Image /Width {w} /Height {h} /ColorSpace /DeviceRGB " +
                              $"/BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>\nstream\n"),
                        jpeg,
                        Ascii("\nendstream")));
                }

                for (int i = 0; i < Pages.Count; i++)
                {
                    byte[] compressed = Deflate(Ascii(Pages[i].Content.ToString()));

                    objects.Add(Concat(
                        Ascii($"<< /Length {compressed.Length} /Filter /FlateDecode >>\nstream\n"),
                        compressed,
                        Ascii("\nendstream")));

                    string images = string.Join(" ",
                        Pages[i].Images.Distinct().Select(n => $"/{n} {firstImage + _images.FindIndex(x => x.Name == n)} 0 R"));

                    objects.Add(Ascii(
                        FormattableString.Invariant($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageW:0.##} {PageH:0.##}] ") +
                        $"/Resources << /Font << /F1 3 0 R /F2 4 0 R /F3 5 0 R >> /XObject << {images} >> >> " +
                        $"/Contents {firstPage + i * 2} 0 R >>"));
                }

                using MemoryStream output = new();

                void Write(byte[] data) => output.Write(data, 0, data.Length);

                Write(Ascii("%PDF-1.4\n"));
                Write(new byte[] { (byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n' });

                List<long> offsets = new();

                for (int i = 0; i < objects.Count; i++)
                {
                    offsets.Add(output.Position);
                    Write(Ascii($"{i + 1} 0 obj\n"));
                    Write(objects[i]);
                    Write(Ascii("\nendobj\n"));
                }

                long xref = output.Position;

                StringBuilder table = new();
                table.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");

                foreach (long offset in offsets)
                    table.Append($"{offset:0000000000} 00000 n \n");

                table.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R /Info 6 0 R >>\nstartxref\n{xref}\n%%EOF\n");

                Write(Ascii(table.ToString()));

                return output.ToArray();
            }

            private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

            private static byte[] Concat(params byte[][] parts)
            {
                byte[] result = new byte[parts.Sum(p => p.Length)];
                int position = 0;

                foreach (byte[] part in parts)
                {
                    Buffer.BlockCopy(part, 0, result, position, part.Length);
                    position += part.Length;
                }

                return result;
            }

            private static byte[] Deflate(byte[] data)
            {
                using MemoryStream output = new();

                using (ZLibStream zlib = new(output, CompressionLevel.Optimal, leaveOpen: true))
                    zlib.Write(data, 0, data.Length);

                return output.ToArray();
            }
        }
    }
}
