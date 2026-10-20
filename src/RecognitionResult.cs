namespace Aspose.OCR;

/// <summary>
/// Represents the recognition result for one image or one PDF page.
/// </summary>
[Serializable]
public class RecognitionResult
{
    /// <summary>
    /// Represents the recognized text and bounds of one text line.
    /// </summary>
    [Serializable]
    public class LinesResult
    {
        /// <summary>
        /// Gets or sets the recognized text for this line.
        /// </summary>
        public string TextInLine { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the line bounds, in source-image pixels.
        /// </summary>
        public System.Drawing.Rectangle Line { get; set; }
    }

    /// <summary>
    /// Gets recognized lines together with their source-image coordinates.
    /// </summary>
    public List<LinesResult> RecognitionLinesResult { get; internal set; } =
        new List<LinesResult>();

    /// <summary>
    /// Gets or sets all recognized lines joined with line breaks.
    /// </summary>
    public string RecognitionText { get; set; } = string.Empty;
}

