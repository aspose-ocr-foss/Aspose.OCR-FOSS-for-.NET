using Xunit;

namespace Aspose.OCR.FOSS.Tests;

public sealed class AsposeOcrValidationTests
{
    [Fact]
    public void RecognizeRejectsNullInput()
    {
        var api = new AsposeOcr();

        Assert.Throws<ArgumentNullException>(() => api.Recognize(null!));
    }

    [Fact]
    public void RecognizeRejectsUnsupportedInputType()
    {
        var api = new AsposeOcr();
        using var input = new OcrInput((InputType)int.MaxValue);

        Assert.Throws<NotSupportedException>(() => api.Recognize(input));
    }

    [Fact]
    public void RecognizeRejectsMissingFile()
    {
        var api = new AsposeOcr();
        using var input = new OcrInput(InputType.SingleImage);
        input.Add(Path.Combine(AppContext.BaseDirectory, "missing-image.png"));

        FileNotFoundException exception = Assert.Throws<FileNotFoundException>(
            () => api.Recognize(input));
        Assert.EndsWith("missing-image.png", exception.FileName);
    }

    [Fact]
    public void RecognizeReturnsEmptyOutputForEmptyInput()
    {
        var api = new AsposeOcr();
        using var input = new OcrInput(InputType.SingleImage);

        OcrOutput output = api.Recognize(input);

        Assert.Empty(output);
    }

    [Fact]
    public void AddRejectsBlankPath()
    {
        using var input = new OcrInput(InputType.SingleImage);

        Assert.Throws<ArgumentException>(() => input.Add(" "));
    }
}
