namespace Aspose.OCR;

/// <summary>
/// Represents input supplied to the OCR engine.
/// </summary>
public class OcrInput : IDisposable
{
    private readonly List<string> _sources = new List<string>();

    /// <summary>
    /// Initializes a new input container for the specified input type.
    /// </summary>
    /// <param name="type">The type shared by all files added to this container.</param>
    public OcrInput(InputType type)
    {
        InputType = type;
    }

    internal InputType InputType { get; }

    internal IReadOnlyList<string> Sources => _sources;

    /// <summary>
    /// Adds a file to the input container.
    /// </summary>
    /// <param name="fullPath">A relative or absolute path to an image or PDF document.</param>
    /// <exception cref="ArgumentException"><paramref name="fullPath"/> is empty or whitespace.</exception>
    public void Add(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            throw new ArgumentException("An image or PDF path must be provided.", nameof(fullPath));
        }

        _sources.Add(fullPath);
    }

    /// <summary>
    /// Releases the references held by this input container.
    /// </summary>
    public void Dispose()
    {
        _sources.Clear();
    }
}

