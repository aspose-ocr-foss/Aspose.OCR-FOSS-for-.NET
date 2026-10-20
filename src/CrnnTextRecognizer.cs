using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;

namespace Aspose.OCR;

/// <summary>
/// Crops detected text lines, prepares fixed-size model input, and runs the CRNN
/// text-recognition model.
/// </summary>
internal sealed class CrnnTextRecognizer : IDisposable
{
    private const int InputWidth = 1200;
    private const int InputHeight = 32;
    private const int CropPadding = 2;
    private const string InputName = "input_1";
    private const string OutputName = "dense";

    private readonly InferenceSession _session;

    internal CrnnTextRecognizer()
    {
        using var options = new SessionOptions
        {
            ExecutionMode = ExecutionMode.ORT_PARALLEL,
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            IntraOpNumThreads = 8,
            InterOpNumThreads = 0,
            EnableCpuMemArena = true,
            EnableMemoryPattern = true
        };

        _session = new InferenceSession(
            ReadModel(ModelResourceNames.TextRecognition),
            options);
    }

    internal string Recognize(Bitmap image, Rectangle region)
    {
        // A small padding keeps edge characters from being clipped by a detector
        // rectangle that lies exactly on the visible glyph boundary.
        Rectangle cropBounds = InflateAndClip(region, image.Size);
        using Bitmap line = image.Clone(cropBounds, PixelFormat.Format24bppRgb);
        using Bitmap inputImage = CreateInputImage(line);
        DenseTensor<float> input = BitmapTensorFactory.CreateCrnnInput(inputImage);

        using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> output =
            _session.Run(new[]
            {
                NamedOnnxValue.CreateFromTensor(InputName, input)
            });

        Tensor<float> prediction = output
            .Single(value => value.Name == OutputName)
            .AsTensor<float>();
        return CrnnDecoder.Decode(prediction);
    }

    public void Dispose()
    {
        _session.Dispose();
    }

    private static Bitmap CreateInputImage(Bitmap line)
    {
        var result = new Bitmap(InputWidth, InputHeight, PixelFormat.Format24bppRgb);
        using Graphics graphics = Graphics.FromImage(result);
        graphics.Clear(Color.White);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // Preserve the line aspect ratio and leave the unused model width white.
        int resizedWidth = CalculateResizedWidth(line.Size);
        graphics.DrawImage(
            line,
            new Rectangle(0, 0, resizedWidth, InputHeight),
            0,
            0,
            line.Width,
            line.Height,
            GraphicsUnit.Pixel);
        return result;
    }

    private static int CalculateResizedWidth(Size size)
    {
        double inputRatio = size.Width / (double)size.Height;
        double modelRatio = InputWidth / (double)InputHeight;
        return inputRatio > modelRatio
            ? InputWidth
            : Math.Max(1, (int)Math.Round(InputHeight * inputRatio));
    }

    private static Rectangle InflateAndClip(Rectangle region, Size imageSize)
    {
        region.Inflate(CropPadding, CropPadding);
        return Rectangle.Intersect(
            region,
            new Rectangle(Point.Empty, imageSize));
    }

    private static byte[] ReadModel(string resourceName)
    {
        using Stream stream = typeof(CrnnTextRecognizer).Assembly
            .GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"Embedded OCR model '{resourceName}' was not found.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}

internal static class CrnnDecoder
{
    private const char IgnoredCharacter = '\u010A';

    private const string Latin =
        " !\"#$%&'()*+,-./0123456789:;<=>?@[\\]_`{|}~ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    private const string Diacritics =
        "ÀÁÂÃÄÅÆĀĂĄÇĆĈĊČÐĎĐÈÉÊËĒĖĘĚƏàáâãäåæāăąçćĉċčðďđèéêëēėęěə" +
        "ĜĞĠĢĤĦÌÍÎÏĪĮİĲĴĶĻŁÑŃŅŇĝğġģĥħìíîïīįıĳĵķļłñńņň" +
        "ÒÓÔÕÖØŐŒƠŔŘẞŚŜŞȘŠÞŢŤÙÚÛÜŪŬŮŰŲƯŴÝŶŸŹŻŽ" +
        "òóôõöøőœơŕřßśŝşșšþţťùúûüūŭůűųưŵýŷÿźżž";

    // Character order must exactly match the class order used during training.
    private static readonly char[] Alphabet =
        (Latin + Diacritics + IgnoredCharacter).ToCharArray();

    internal static string Decode(Tensor<float> prediction)
    {
        int timeSteps = prediction.Dimensions[1];
        int classCount = prediction.Dimensions[2];

        // The last output class is the CTC blank token and has no character.
        int blankClass = classCount - 1;
        int previousClass = -1;
        var result = new StringBuilder();

        for (int timeStep = 0; timeStep < timeSteps; timeStep++)
        {
            int currentClass = FindMostLikelyClass(prediction, timeStep, classCount);

            // CTC decoding collapses repeated classes and removes the blank class.
            if (currentClass != previousClass &&
                currentClass != blankClass &&
                currentClass < Alphabet.Length)
            {
                char character = Alphabet[currentClass];
                if (character != IgnoredCharacter)
                {
                    result.Append(character);
                }
            }

            previousClass = currentClass;
        }

        return result.ToString().Trim();
    }

    private static int FindMostLikelyClass(
        Tensor<float> prediction,
        int timeStep,
        int classCount)
    {
        int result = 0;
        float maximumScore = float.MinValue;

        for (int classIndex = 0; classIndex < classCount; classIndex++)
        {
            float score = prediction[0, timeStep, classIndex];
            if (score > maximumScore)
            {
                maximumScore = score;
                result = classIndex;
            }
        }

        return result;
    }
}
