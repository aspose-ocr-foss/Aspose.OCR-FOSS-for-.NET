using Microsoft.ML.OnnxRuntime.Tensors;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Aspose.OCR;

/// <summary>
/// Converts bitmap pixels into the tensor layouts and value ranges expected by
/// the embedded detection and recognition models.
/// </summary>
internal static class BitmapTensorFactory
{
    private const float ByteToUnit = 1f / byte.MaxValue;
    private const float OneThird = 1f / 3f;

    private const float RedMean = 0.485f;
    private const float GreenMean = 0.456f;
    private const float BlueMean = 0.406f;

    private const float InverseRedDeviation = 1f / 0.229f;
    private const float InverseGreenDeviation = 1f / 0.224f;
    private const float InverseBlueDeviation = 1f / 0.225f;

    internal static DenseTensor<float> CreateRegionDetectorInput(
        byte[] grayscale,
        int width,
        int height)
    {
        int planeLength = width * height;
        if (grayscale.Length != planeLength)
        {
            throw new ArgumentException(
                "The grayscale buffer size does not match the image dimensions.",
                nameof(grayscale));
        }

        var data = new float[planeLength * 3];

        // ONNX stores this input in NCHW order. Each color plane is contiguous,
        // so the same normalized grayscale value is copied into R, G, and B.
        for (int index = 0; index < planeLength; index++)
        {
            float value = NormalizeRegionDetectorPixel(grayscale[index]);

            // The detector expects three normalized channels even for grayscale input.
            data[index] = value;
            data[index + planeLength] = value;
            data[index + planeLength * 2] = value;
        }

        return new DenseTensor<float>(
            data,
            new[] { 1, 3, height, width });
    }

    internal static DenseTensor<float> CreateCrnnInput(Bitmap image)
    {
        Rgb24Buffer pixels = Rgb24Buffer.FromBitmap(image);
        var data = new float[image.Width * image.Height];

        // The recognition model expects an NHWC grayscale tensor in the [0, 1]
        // range. Bitmap memory is BGR, while these coefficients implement the
        // standard perceptual RGB-to-luminance conversion.
        for (int y = 0; y < image.Height; y++)
        {
            int pixelRow = y * pixels.Stride;
            int tensorRow = y * image.Width;

            for (int x = 0; x < image.Width; x++)
            {
                int pixelOffset = pixelRow + x * 3;
                float gray =
                    0.299f * pixels.Data[pixelOffset + 2] +
                    0.587f * pixels.Data[pixelOffset + 1] +
                    0.114f * pixels.Data[pixelOffset];
                data[tensorRow + x] = gray * ByteToUnit;
            }
        }

        return new DenseTensor<float>(
            data,
            new[] { 1, image.Height, image.Width, 1 });
    }

    private static float NormalizeRegionDetectorPixel(byte pixel)
    {
        float value = pixel * ByteToUnit;
        float normalizedRed = (value - RedMean) * InverseRedDeviation;
        float normalizedGreen = (value - GreenMean) * InverseGreenDeviation;
        float normalizedBlue = (value - BlueMean) * InverseBlueDeviation;
        return (normalizedRed + normalizedGreen + normalizedBlue) * OneThird;
    }

    private sealed class Rgb24Buffer
    {
        private Rgb24Buffer(byte[] data, int stride)
        {
            Data = data;
            Stride = stride;
        }

        internal byte[] Data { get; }

        internal int Stride { get; }

        internal static Rgb24Buffer FromBitmap(Bitmap image)
        {
            var bounds = new Rectangle(0, 0, image.Width, image.Height);
            BitmapData bitmapData = image.LockBits(
                bounds,
                ImageLockMode.ReadOnly,
                PixelFormat.Format24bppRgb);

            try
            {
                // LockBits avoids the per-pixel overhead of Bitmap.GetPixel.
                // A negative stride means that rows are stored bottom-to-top.
                int stride = Math.Abs(bitmapData.Stride);
                var data = new byte[stride * image.Height];
                Marshal.Copy(bitmapData.Scan0, data, 0, data.Length);

                return bitmapData.Stride >= 0
                    ? new Rgb24Buffer(data, stride)
                    : new Rgb24Buffer(FlipRows(data, stride, image.Height), stride);
            }
            finally
            {
                image.UnlockBits(bitmapData);
            }
        }

        private static byte[] FlipRows(byte[] source, int stride, int height)
        {
            var result = new byte[source.Length];
            for (int y = 0; y < height; y++)
            {
                Buffer.BlockCopy(
                    source,
                    (height - 1 - y) * stride,
                    result,
                    y * stride,
                    stride);
            }

            return result;
        }
    }
}
