using System.Drawing;

namespace Aspose.OCR;

/// <summary>
/// Coordinates text-line detection and recognition.
/// </summary>
internal sealed class OcrEngine : IDisposable
{
    private readonly RegionDetector _detector;
    private readonly CrnnTextRecognizer _recognizer;

    internal OcrEngine()
    {
        _detector = new RegionDetector();

        try
        {
            _recognizer = new CrnnTextRecognizer();
        }
        catch
        {
            _detector.Dispose();
            throw;
        }
    }

    internal RecognitionResult Recognize(Bitmap image)
    {
        // Detection and recognition remain separate stages so every returned text
        // fragment keeps the exact rectangle that produced it.
        IReadOnlyList<Rectangle> regions = _detector.Detect(image);
        var fragments = new List<RecognitionResult.LinesResult>(regions.Count);

        foreach (Rectangle region in regions)
        {
            string text = _recognizer.Recognize(image, region);
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            fragments.Add(new RecognitionResult.LinesResult
            {
                TextInLine = text,
                Line = region
            });
        }

        return new RecognitionResult
        {
            RecognitionLinesResult = fragments,
            RecognitionText = string.Join(
                Environment.NewLine,
                fragments.Select(line => line.TextInLine))
        };
    }

    public void Dispose()
    {
        _recognizer.Dispose();
        _detector.Dispose();
    }
}
