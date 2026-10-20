using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Aspose.OCR;

/// <summary>
/// Stores an immutable 8-bit grayscale raster used by detector preprocessing.
/// </summary>
internal sealed class GrayscaleImage
{
    private const double LanczosRadius = 8d;

    private GrayscaleImage(int width, int height, byte[] pixels)
    {
        Width = width;
        Height = height;
        Pixels = pixels;
    }

    internal int Height { get; }

    internal byte[] Pixels { get; }

    internal int Width { get; }

    internal static GrayscaleImage FromBitmap(Bitmap image)
    {
        var bounds = new Rectangle(0, 0, image.Width, image.Height);
        BitmapData bitmapData = image.LockBits(
            bounds,
            ImageLockMode.ReadOnly,
            PixelFormat.Format24bppRgb);

        try
        {
            int stride = Math.Abs(bitmapData.Stride);
            var source = new byte[stride * image.Height];
            Marshal.Copy(bitmapData.Scan0, source, 0, source.Length);
            var pixels = new byte[image.Width * image.Height];

            for (int y = 0; y < image.Height; y++)
            {
                int sourceY = bitmapData.Stride >= 0 ? y : image.Height - y - 1;
                int sourceRow = sourceY * stride;
                int targetRow = y * image.Width;

                for (int x = 0; x < image.Width; x++)
                {
                    int offset = sourceRow + x * 3;
                    byte blue = source[offset];
                    byte green = source[offset + 1];
                    byte red = source[offset + 2];

                    // Rec. 709 weights preserve perceived brightness when the
                    // three color channels are reduced to one detector channel.
                    pixels[targetRow + x] = (byte)(
                        0.2126 * red +
                        0.7152 * green +
                        0.0722 * blue);
                }
            }

            return new GrayscaleImage(image.Width, image.Height, pixels);
        }
        finally
        {
            image.UnlockBits(bitmapData);
        }
    }

    internal GrayscaleImage ExtendBottom(int pixelsToAdd)
    {
        int height = Height + pixelsToAdd;
        var pixels = new byte[Width * height];
        Buffer.BlockCopy(Pixels, 0, pixels, 0, Pixels.Length);

        // White represents empty paper and prevents the artificial extension
        // from being interpreted as a text region.
        for (int index = Pixels.Length; index < pixels.Length; index++)
        {
            pixels[index] = byte.MaxValue;
        }

        return new GrayscaleImage(Width, height, pixels);
    }

    internal GrayscaleImage ResizeLanczos8(int width, int height)
    {
        // Lanczos is separable: two one-dimensional passes produce the same
        // result with substantially less work than a two-dimensional kernel.
        byte[] horizontal = ResizeHorizontal(Pixels, Width, Height, width);
        byte[] vertical = ResizeVertical(horizontal, width, Height, height);
        return new GrayscaleImage(width, height, vertical);
    }

    private static byte[] ResizeHorizontal(byte[] source, int width, int height, int targetWidth)
    {
        Sample[][] samples = CreateSamples(width, targetWidth);
        var result = new byte[targetWidth * height];

        for (int y = 0; y < height; y++)
        {
            int sourceRow = y * width;
            int targetRow = y * targetWidth;
            for (int x = 0; x < targetWidth; x++)
            {
                double intensity = 0;
                double weightSum = 0;
                foreach (Sample sample in samples[x])
                {
                    intensity += source[sourceRow + sample.Pixel] * sample.Weight;
                    weightSum += sample.Weight;
                }

                result[targetRow + x] = CutToByte(intensity / weightSum);
            }
        }

        return result;
    }

    private static byte[] ResizeVertical(byte[] source, int width, int height, int targetHeight)
    {
        Sample[][] samples = CreateSamples(height, targetHeight);
        var result = new byte[width * targetHeight];

        for (int y = 0; y < targetHeight; y++)
        {
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                double intensity = 0;
                double weightSum = 0;
                foreach (Sample sample in samples[y])
                {
                    intensity += source[sample.Pixel * width + x] * sample.Weight;
                    weightSum += sample.Weight;
                }

                result[row + x] = CutToByte(intensity / weightSum);
            }
        }

        return result;
    }

    private static Sample[][] CreateSamples(int sourceLength, int targetLength)
    {
        double scale = (double)targetLength / sourceLength;

        // Downscaling widens the filter footprint so that source pixels are not skipped.
        double radius = scale < 1 ? LanczosRadius / scale : LanczosRadius;
        var result = new Sample[targetLength][];

        // Sampling positions and weights depend only on the dimensions, so they
        // are calculated once and reused for every row or column in the pass.
        for (int target = 0; target < targetLength; target++)
        {
            double center = (target + 0.5) / scale;
            int left = scale < 1
                ? (int)(center - radius)
                : (int)Math.Floor(center - radius);
            int right = scale < 1
                ? (int)(center + radius)
                : (int)Math.Ceiling(center + radius);
            var samples = new List<Sample>();

            for (int source = left; source <= right; source++)
            {
                double distance = center - source - 0.5;
                double weight = Lanczos(scale < 1 ? distance * scale : distance);
                if (weight != 0 && source >= 0 && source < sourceLength)
                {
                    samples.Add(new Sample(source, weight));
                }
            }

            result[target] = samples.ToArray();
        }

        return result;
    }

    private static double Lanczos(double value)
    {
        value = Math.Abs(value);
        return value < LanczosRadius
            ? Sinc(value) * Sinc(value / LanczosRadius)
            : 0;
    }

    private static double Sinc(double value)
    {
        if (Math.Abs(value) <= 0.00001)
        {
            return 1;
        }

        double radians = value * Math.PI;
        return Math.Sin(radians) / radians;
    }

    private static byte CutToByte(double value)
    {
        return (byte)(value < 0 ? 0 : value > byte.MaxValue ? byte.MaxValue : value);
    }

    private readonly struct Sample
    {
        internal Sample(int pixel, double weight)
        {
            Pixel = pixel;
            Weight = weight;
        }

        internal int Pixel { get; }

        internal double Weight { get; }
    }
}
