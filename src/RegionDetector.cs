using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using System.Drawing;

namespace Aspose.OCR;

/// <summary>
/// Runs a two-stage detector: the first model produces text heatmaps and visual
/// features, while the refinement model improves links between nearby characters.
/// </summary>
internal sealed class RegionDetector : IDisposable
{
    private const int MaximumModelSide = 1000;
    private const int BottomPadding = 32;
    private const string DetectorInputName = "x";
    private const string DetectorMapsName = "maps";
    private const string DetectorFeaturesName = "features";
    private const string RefinerOutputName = "y_refine";

    private readonly InferenceSession _detector;
    private readonly InferenceSession _refiner;

    internal RegionDetector()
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

        _detector = new InferenceSession(
            ReadModel(ModelResourceNames.TextDetection),
            options);

        try
        {
            _refiner = new InferenceSession(
                ReadModel(ModelResourceNames.TextRefinement),
                options);
        }
        catch
        {
            _detector.Dispose();
            throw;
        }
    }

    internal IReadOnlyList<Rectangle> Detect(Bitmap image)
    {
        // Detection is performed on a grayscale copy so preprocessing is stable
        // for documents regardless of their original pixel format.
        GrayscaleImage source = GrayscaleImage.FromBitmap(image);
        int maximumSide = Math.Max(source.Width, source.Height);

        // Limit the longest side to keep inference time and memory use predictable.
        float ratio = maximumSide > MaximumModelSide
            ? MaximumModelSide / (float)maximumSide
            : 1f;

        GrayscaleImage resized = ratio < 1
            ? source.ResizeLanczos8(
                Math.Max(1, (int)(source.Width * ratio)),
                Math.Max(1, (int)(source.Height * ratio)))
            : source;

        // The refinement model was trained with an additional white strip at the bottom.
        GrayscaleImage modelImage = resized.ExtendBottom(BottomPadding);

        DenseTensor<float> input = BitmapTensorFactory.CreateRegionDetectorInput(
            modelImage.Pixels,
            modelImage.Width,
            modelImage.Height);

        using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> detectorOutput =
            _detector.Run(new[]
            {
                NamedOnnxValue.CreateFromTensor(DetectorInputName, input)
            });

        Tensor<float> maps = detectorOutput
            .Single(value => value.Name == DetectorMapsName)
            .AsTensor<float>();
        Tensor<float> features = detectorOutput
            .Single(value => value.Name == DetectorFeaturesName)
            .AsTensor<float>();

        // The refiner combines the detector heatmap with intermediate visual
        // features and returns a stronger character-link probability map.
        using IDisposableReadOnlyCollection<DisposableNamedOnnxValue> refinerOutput =
            _refiner.Run(new[]
            {
                NamedOnnxValue.CreateFromTensor("maps", maps),
                NamedOnnxValue.CreateFromTensor("features", features)
            });

        Tensor<float> refinedLinks = refinerOutput
            .Single(value => value.Name == RefinerOutputName)
            .AsTensor<float>();

        return RegionDetectionPostProcessor.ExtractRegions(
            maps,
            refinedLinks,
            ratio,
            source);
    }

    public void Dispose()
    {
        _refiner.Dispose();
        _detector.Dispose();
    }

    private static byte[] ReadModel(string resourceName)
    {
        using Stream stream = typeof(RegionDetector).Assembly
            .GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"Embedded OCR model '{resourceName}' was not found.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
