using Aspose.Pdf;
using Aspose.Pdf.Devices;
using System.Drawing;
using System.Drawing.Imaging;

namespace Aspose.OCR;

/// <summary>
/// Provides the entry point for optical character recognition.
/// </summary>
public class AsposeOcr
{
    private const int PdfRenderingResolution = 150;

    /// <summary>
    /// Recognizes all files in the supplied input container.
    /// </summary>
    /// <param name="input">Images or PDF documents to recognize.</param>
    /// <returns>One result per image or PDF page, in source order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> is <see langword="null"/>.</exception>
    /// <exception cref="FileNotFoundException">An input file does not exist.</exception>
    /// <exception cref="NotSupportedException">The input type is not supported.</exception>
    public OcrOutput Recognize(OcrInput input)
    {
        if (input == null)
        {
            throw new ArgumentNullException(nameof(input));
        }

        if (input.InputType != InputType.SingleImage &&
            input.InputType != InputType.PDF)
        {
            throw new NotSupportedException(
                $"Input type '{input.InputType}' is not supported.");
        }

        foreach (string source in input.Sources)
        {
            if (!File.Exists(source))
            {
                throw new FileNotFoundException("The OCR input file was not found.", source);
            }
        }

        var output = new OcrOutput();
        if (input.Sources.Count == 0)
        {
            return output;
        }

        using var engine = new OcrEngine();

        foreach (string source in input.Sources)
        {
            switch (input.InputType)
            {
                case InputType.SingleImage:
                    output.Add(RecognizeImage(source, engine));
                    break;
                case InputType.PDF:
                    RecognizePdf(source, engine, output);
                    break;
                default:
                    throw new NotSupportedException(
                        $"Input type '{input.InputType}' is not supported.");
            }
        }

        return output;
    }

    private static RecognitionResult RecognizeImage(
        string source,
        OcrEngine engine)
    {
        using Bitmap image = LoadDetachedBitmap(source);
        return engine.Recognize(image);
    }

    private static void RecognizePdf(
        string source,
        OcrEngine engine,
        OcrOutput output)
    {
        var imageDevice = new PngDevice(new Resolution(PdfRenderingResolution));
        using Document document = Document.Open(source);

        for (int pageNumber = 1; pageNumber <= document.Pages.Count; pageNumber++)
        {
            // Aspose.PDF renders each page into a stream. The extra bitmap copy
            // detaches pixel data from that stream and normalizes it to 24-bit RGB.
            using var stream = new MemoryStream();
            imageDevice.Process(document.Pages[pageNumber], stream);
            stream.Position = 0;

            using var rendered = new Bitmap(stream);
            using var pageImage = CopyBitmap(rendered);
            output.Add(engine.Recognize(pageImage));
        }
    }

    private static Bitmap LoadDetachedBitmap(string path)
    {
        using var source = new Bitmap(path);
        return CopyBitmap(source);
    }

    private static Bitmap CopyBitmap(System.Drawing.Image source)
    {
        var copy = new Bitmap(source.Width, source.Height, PixelFormat.Format24bppRgb);
        using Graphics graphics = Graphics.FromImage(copy);
        graphics.Clear(System.Drawing.Color.White);
        graphics.DrawImage(
            source,
            new System.Drawing.Rectangle(0, 0, copy.Width, copy.Height),
            0,
            0,
            source.Width,
            source.Height,
            GraphicsUnit.Pixel);
        return copy;
    }
}

