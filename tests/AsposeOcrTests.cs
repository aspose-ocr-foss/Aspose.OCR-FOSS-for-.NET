using Aspose.Pdf;
using Aspose.Pdf.Devices;
using System.Drawing;
using System.Drawing.Imaging;
using Xunit;
using Xunit.Abstractions;

namespace Aspose.OCR.FOSS.Tests;

public sealed class AsposeOcrTests
{
    private readonly ITestOutputHelper _output;

    public AsposeOcrTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void RecognizePdfReturnsOneResultPerPage()
    {
        string pdfPath = Path.Combine(
            AppContext.BaseDirectory,
            "resources",
            "test.pdf");
        var api = new AsposeOcr();
        using var input = new OcrInput(InputType.PDF);
        input.Add(pdfPath);

        OcrOutput output = api.Recognize(input);

        Assert.Equal(8, output.Count);
        List<RecognitionResult> recognizedPages = output
            .Where(result => result.RecognitionLinesResult.Count > 0)
            .ToList();
        Assert.NotEmpty(recognizedPages);
        Assert.All(recognizedPages, AssertRecognitionResult);
    }

    [Fact]
    public void RecognizePdfTestCase()
    {
        string imgPath = Path.Combine(
            AppContext.BaseDirectory,
            "resources",
            "CS-74.PDF");

        string expected = "  No.of Printed Pages:2\nCS-74" +
                            "BACHELOR IN COMPUTER APPLICATIONS\n" +
                            "Term-End Examination\n\n" +
                            "December, 2010\n" +
                            "CS - 74: INTRODUCTION TO INTERNET\n" +
                            "PROGRAMMING\n" +
                            "Time: 3 hours Maximum Marks: 60\n" +
                            "Note : Question No. 1 is compulsory. Attempt any two from\n" +
                            "the rest. Use Java as programming language.\n" +
                            "1. (a) Compare the following: 10\n" +
                            " (i)transient and volatile\n" +
                            " (ii) == and equals()\n" +
                            " (ii) Interface and Abstract class\n" +
                            "(b) Write a program in Java that accepts a file 10\n" +
                            "as input and prints its contents to standard\n" +
                            "output in reverse order.That is, the last`\n" +
                            "line of the file is printed as first liné.\n" +
                            "(c) Write a program in Java to add two complex 5\n" +
                            "numbers.\n" +
                            "(d) What do you mean by a layout manager ?\n" +
                            "Explain GridBaglayout in detail with an\n" +
                            "example.\n\nCS-74\n1\nP.T.O.\n";

        var api = new AsposeOcr();
        using var input = new OcrInput(InputType.PDF);
        input.Add(imgPath);
        OcrOutput result = api.Recognize(input);

        int levDistanceAll = LevenshteinDistance(expected, result[0].RecognitionText);
        int levDistanceFirstReg = LevenshteinDistance(
            "No.of Printed Pages:2\n",
            result[0].RecognitionLinesResult[0].TextInLine);
        int levDistanceSecondReg = LevenshteinDistance(
            "BACHELOR IN COMPUTER APPLICATIONS\n",
            result[0].RecognitionLinesResult[2].TextInLine);

        _output.WriteLine(result[0].RecognitionText);
        _output.WriteLine(
            "{0}: {1}",
            result[0].RecognitionLinesResult[2].Line,
            result[0].RecognitionLinesResult[2].TextInLine);
        _output.WriteLine(
            "Levenshtein distance: all={0}, first={1}, second={2}",
            levDistanceAll,
            levDistanceFirstReg,
            levDistanceSecondReg);
#if DEBUG
        foreach (string debugImagePath in DrawRecognitionRectangles(
                     imgPath,
                     InputType.PDF,
                     result))
        {
            _output.WriteLine("Recognition regions: {0}", debugImagePath);
        }
#endif
        Assert.Equal(2, result.Count);
        Assert.True(levDistanceAll <= 117);
        Assert.True(levDistanceFirstReg <= 3);
        Assert.True(levDistanceSecondReg <= 1);
    }

    [Fact]
    public void RecognizeSingleImageTestCase()
    {
        string imagePath = Path.Combine(
            AppContext.BaseDirectory,
            "resources",
            "dracula_p361.jpg");
        string expectedPath = Path.Combine(
            AppContext.BaseDirectory,
            "resources",
            "dracula_p361.txt");
        string expected = File.ReadAllText(expectedPath).ToLowerInvariant();

        var api = new AsposeOcr();
        using var input = new OcrInput(InputType.SingleImage);
        input.Add(imagePath);

        OcrOutput result = api.Recognize(input);

        RecognitionResult page = Assert.Single(result);
        string recognized = page.RecognitionText.ToLowerInvariant();
        int levenshteinDistance = LevenshteinDistance(expected, recognized);
        _output.WriteLine(recognized);
        _output.WriteLine("Levenshtein distance: {0}", levenshteinDistance);

        Assert.True(
          levenshteinDistance <= 180,
          $"Expected Levenshtein distance <= 180, actual: {levenshteinDistance}.");

#if DEBUG
        foreach (string debugImagePath in DrawRecognitionRectangles(
                     imagePath,
                     InputType.SingleImage,
                     result))
        {
            _output.WriteLine("Recognition regions: {0}", debugImagePath);
        }
#endif
    }

#if DEBUG
    private static IReadOnlyList<string> DrawRecognitionRectangles(
        string sourcePath,
        InputType inputType,
        OcrOutput recognitionResults)
    {
        string outputDirectory = Path.Combine(AppContext.BaseDirectory, "debug-output");
        Directory.CreateDirectory(outputDirectory);

        return inputType switch
        {
            InputType.PDF => DrawPdfRecognitionRectangles(
                sourcePath,
                recognitionResults,
                outputDirectory),
            InputType.SingleImage => DrawImageRecognitionRectangles(
                sourcePath,
                recognitionResults,
                outputDirectory),
            _ => Array.Empty<string>()
        };
    }

    private static IReadOnlyList<string> DrawPdfRecognitionRectangles(
        string pdfPath,
        OcrOutput recognitionResults,
        string outputDirectory)
    {
        var outputPaths = new List<string>();
        var imageDevice = new PngDevice(new Resolution(150));

        using Document document = Document.Open(pdfPath);
        int pageCount = Math.Min(document.Pages.Count, recognitionResults.Count);

        for (int pageNumber = 1; pageNumber <= pageCount; pageNumber++)
        {
            using var stream = new MemoryStream();
            imageDevice.Process(document.Pages[pageNumber], stream);
            stream.Position = 0;

            using var image = new Bitmap(stream);
            string outputPath = Path.Combine(
                outputDirectory,
                $"{Path.GetFileNameWithoutExtension(pdfPath)}_page_{pageNumber}_detected.png");
            DrawAndSave(image, recognitionResults[pageNumber - 1], outputPath);
            outputPaths.Add(outputPath);
        }

        return outputPaths;
    }

    private static IReadOnlyList<string> DrawImageRecognitionRectangles(
        string imagePath,
        OcrOutput recognitionResults,
        string outputDirectory)
    {
        if (recognitionResults.Count == 0)
        {
            return Array.Empty<string>();
        }

        using var image = new Bitmap(imagePath);
        string outputPath = Path.Combine(
            outputDirectory,
            $"{Path.GetFileNameWithoutExtension(imagePath)}_detected.png");
        DrawAndSave(image, recognitionResults[0], outputPath);
        return new[] { outputPath };
    }

    private static void DrawAndSave(
        Bitmap image,
        RecognitionResult recognitionResult,
        string outputPath)
    {
        // Indexed images cannot be used as a Graphics drawing surface. Render
        // the source onto a writable RGB bitmap without allowing DPI metadata
        // to change its pixel dimensions.
        using var annotated = new Bitmap(
            image.Width,
            image.Height,
            PixelFormat.Format24bppRgb);
        using Graphics graphics = Graphics.FromImage(annotated);
        graphics.Clear(System.Drawing.Color.White);
        graphics.DrawImage(
            image,
            new System.Drawing.Rectangle(0, 0, annotated.Width, annotated.Height),
            0,
            0,
            image.Width,
            image.Height,
            GraphicsUnit.Pixel);
        using var pen = new Pen(System.Drawing.Color.Red, 1);

        foreach (RecognitionResult.LinesResult line in
                 recognitionResult.RecognitionLinesResult)
        {
            graphics.DrawRectangle(pen, line.Line);
        }

        annotated.Save(outputPath, ImageFormat.Png);
    }
#endif

    private static void AssertRecognitionResult(RecognitionResult result)
    {
        Assert.NotEmpty(result.RecognitionText);
        Assert.NotEmpty(result.RecognitionLinesResult);
        Assert.Equal(
            string.Join(
                Environment.NewLine,
                result.RecognitionLinesResult.Select(line => line.TextInLine)),
            result.RecognitionText);

        Assert.All(result.RecognitionLinesResult, line =>
        {
            Assert.NotEmpty(line.TextInLine);
            Assert.True(line.Line.Width > 0);
            Assert.True(line.Line.Height > 0);
            Assert.True(line.Line.X >= 0);
            Assert.True(line.Line.Y >= 0);
        });
    }

    internal static int LevenshteinDistance(string firstWord, string secondWord)
    {
        if (firstWord.Length < secondWord.Length)
        {
            (firstWord, secondWord) = (secondWord, firstWord);
        }

        var previous = new int[secondWord.Length + 1];
        var current = new int[secondWord.Length + 1];
        for (int index = 0; index < previous.Length; index++)
        {
            previous[index] = index;
        }

        for (int firstIndex = 1; firstIndex <= firstWord.Length; firstIndex++)
        {
            current[0] = firstIndex;

            for (int secondIndex = 1; secondIndex <= secondWord.Length; secondIndex++)
            {
                int substitutionCost = firstWord[firstIndex - 1] == secondWord[secondIndex - 1]
                    ? 0
                    : 1;

                current[secondIndex] = Math.Min(
                    Math.Min(
                        previous[secondIndex] + 1,
                        current[secondIndex - 1] + 1),
                    previous[secondIndex - 1] + substitutionCost);
            }

            (previous, current) = (current, previous);
        }

        return previous[secondWord.Length];
    }
}
