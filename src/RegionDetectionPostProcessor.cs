using System.Drawing;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Aspose.OCR;

/// <summary>
/// Converts detector probability maps into source-image text rectangles.
/// </summary>
internal static class RegionDetectionPostProcessor
{
    private const float TextThreshold = 0.4f;
    private const float LinkThreshold = 0.4f;
    private const int MinimumComponentSize = 3;
    private const float ModelOutputScale = 2f;

    internal static IReadOnlyList<Rectangle> ExtractRegions(
        Tensor<float> maps,
        Tensor<float> refinedLinks,
        float resizeRatio,
        GrayscaleImage source)
    {
        int height = maps.Dimensions[1];
        int width = maps.Dimensions[2];
        bool[] textMask = new bool[width * height];
        bool[] linkMask = new bool[width * height];
        bool[] foreground = new bool[width * height];

        // Text pixels identify characters; link pixels join characters that
        // belong to the same line. Their union forms segmentation foreground.
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int index = y * width + x;
                textMask[index] = maps[0, y, x, 0] >= TextThreshold;
                linkMask[index] = refinedLinks[0, y, x, 0] >= LinkThreshold;
                foreground[index] = textMask[index] || linkMask[index];
            }
        }

        List<Component> components = FindComponents(
            maps,
            foreground,
            width,
            height);
        var boxes = new List<Rectangle>();

        foreach (Component component in components)
        {
            Rectangle? box = CreateBox(
                component,
                textMask,
                linkMask,
                width,
                height,
                resizeRatio,
                source.Width,
                source.Height);
            if (box.HasValue)
            {
                boxes.Add(box.Value);
            }
        }

        return RemoveNested(boxes);
    }

    private static List<Component> FindComponents(
        Tensor<float> maps,
        bool[] foreground,
        int width,
        int height)
    {
        var visited = new bool[foreground.Length];
        var queue = new int[foreground.Length];
        var result = new List<Component>();

        // Breadth-first flood fill extracts four-connected foreground components.
        // The queue is allocated once and reused to avoid per-component buffers.
        for (int start = 0; start < foreground.Length; start++)
        {
            if (!foreground[start] || visited[start])
            {
                continue;
            }

            var component = new Component(width, height);
            int head = 0;
            int tail = 0;
            queue[tail++] = start;
            visited[start] = true;

            while (head < tail)
            {
                int current = queue[head++];
                int y = current / width;
                int x = current - y * width;
                component.Add(current, x, y, maps[0, y, x, 0]);

                AddNeighbour(x - 1, y, width, height, foreground, visited, queue, ref tail);
                AddNeighbour(x + 1, y, width, height, foreground, visited, queue, ref tail);
                AddNeighbour(x, y - 1, width, height, foreground, visited, queue, ref tail);
                AddNeighbour(x, y + 1, width, height, foreground, visited, queue, ref tail);
            }

            result.Add(component);
        }

        return result;
    }

    private static void AddNeighbour(
        int x,
        int y,
        int width,
        int height,
        bool[] foreground,
        bool[] visited,
        int[] queue,
        ref int tail)
    {
        if (x < 0 || x >= width || y < 0 || y >= height)
        {
            return;
        }

        int index = y * width + x;
        if (!foreground[index] || visited[index])
        {
            return;
        }

        visited[index] = true;
        queue[tail++] = index;
    }

    private static Rectangle? CreateBox(
        Component component,
        bool[] text,
        bool[] links,
        int mapWidth,
        int mapHeight,
        float resizeRatio,
        int sourceWidth,
        int sourceHeight)
    {
        if (component.Indices.Count < MinimumComponentSize ||
            component.MaximumTextScore < TextThreshold)
        {
            return null;
        }

        int componentWidth = component.Right - component.Left + 1;
        int componentHeight = component.Bottom - component.Top + 1;

        // Larger and denser components receive proportionally more expansion.
        // Dilation reconnects character blobs that are close but not touching.
        int expansion = (int)Math.Sqrt(
            component.Indices.Count * (double)Math.Min(componentWidth, componentHeight) /
            (componentWidth * componentHeight)) * 2;

        int left = Math.Max(0, component.Left - expansion);
        int right = Math.Min(mapWidth, component.Right + 1 + expansion);
        int top = Math.Max(0, component.Top - expansion);
        int bottom = Math.Min(mapHeight, component.Bottom + 1 + expansion);
        int areaWidth = right - left;
        int areaHeight = bottom - top;
        var dilated = new bool[areaWidth * areaHeight];
        int kernelSize = 1 + expansion;
        int anchor = kernelSize / 2;

        foreach (int index in component.Indices)
        {
            // Link-only pixels connect characters but must not expand the final text box.
            if (links[index] && !text[index])
            {
                continue;
            }

            int y = index / mapWidth;
            int x = index - y * mapWidth;
            for (int kernelY = 0; kernelY < kernelSize; kernelY++)
            {
                int targetY = y + kernelY - anchor;
                if (targetY < top || targetY >= bottom)
                {
                    continue;
                }

                for (int kernelX = 0; kernelX < kernelSize; kernelX++)
                {
                    int targetX = x + kernelX - anchor;
                    if (targetX >= left && targetX < right)
                    {
                        dilated[(targetY - top) * areaWidth + targetX - left] = true;
                    }
                }
            }
        }

        var points = new List<PointF>();
        for (int y = 0; y < areaHeight; y++)
        {
            for (int x = 0; x < areaWidth; x++)
            {
                if (dilated[y * areaWidth + x])
                {
                    points.Add(new PointF(x + left, y + top));
                }
            }
        }

        if (points.Count < 2)
        {
            return null;
        }

        // Fitting an oriented rectangle first handles rotated lines more tightly
        // than an axis-aligned box. The public API then exposes its outer bounds.
        PointF[] corners = MinimumAreaRectangle(points);
        float boxWidth = Distance(corners[0], corners[1]);
        float boxHeight = Distance(corners[1], corners[2]);
        float boxRatio = Math.Max(boxWidth, boxHeight) /
            (Math.Min(boxWidth, boxHeight) + 0.00001f);

        if (Math.Abs(1 - boxRatio) <= 0.1)
        {
            float minX = points.Min(point => point.X);
            float maxX = points.Max(point => point.X);
            float minY = points.Min(point => point.Y);
            float maxY = points.Max(point => point.Y);
            corners = new[]
            {
                new PointF(minX, minY),
                new PointF(maxX, minY),
                new PointF(maxX, maxY),
                new PointF(minX, maxY)
            };
        }

        // Detector maps are half the size of the preprocessed input image.
        float scale = ModelOutputScale / resizeRatio;
        int startX = Math.Max(0, (int)(corners.Min(point => point.X) * scale));
        int startY = Math.Max(0, (int)(corners.Min(point => point.Y) * scale));
        int endX = Math.Min(sourceWidth, (int)(corners.Max(point => point.X) * scale));
        int endY = Math.Min(sourceHeight, (int)(corners.Max(point => point.Y) * scale));

        return endX > startX && endY > startY
            ? new Rectangle(startX, startY, endX - startX, endY - startY)
            : null;
    }

    private static PointF[] MinimumAreaRectangle(List<PointF> points)
    {
        // Only convex-hull edges can define an orientation of the minimum-area
        // rectangle. Testing those orientations avoids scanning arbitrary angles.
        PointF[] hull = ConvexHull(points);
        if (hull.Length == 2)
        {
            return new[] { hull[0], hull[1], hull[1], hull[0] };
        }

        double minimumArea = double.MaxValue;
        PointF[] best = Array.Empty<PointF>();

        for (int index = 0; index < hull.Length; index++)
        {
            PointF first = hull[index];
            PointF second = hull[(index + 1) % hull.Length];
            double angle = Math.Atan2(second.Y - first.Y, second.X - first.X);
            double cosine = Math.Cos(angle);
            double sine = Math.Sin(angle);
            double minX = double.MaxValue;
            double maxX = double.MinValue;
            double minY = double.MaxValue;
            double maxY = double.MinValue;

            foreach (PointF point in hull)
            {
                double x = point.X * cosine + point.Y * sine;
                double y = -point.X * sine + point.Y * cosine;
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }

            double area = (maxX - minX) * (maxY - minY);
            if (area >= minimumArea)
            {
                continue;
            }

            minimumArea = area;
            best = new[]
            {
                RotateBack(maxX, minY, cosine, sine),
                RotateBack(minX, minY, cosine, sine),
                RotateBack(minX, maxY, cosine, sine),
                RotateBack(maxX, maxY, cosine, sine)
            };
        }

        return best;
    }

    private static PointF[] ConvexHull(List<PointF> points)
    {
        // Andrew's monotone-chain algorithm builds the lower and upper hulls in
        // O(n log n), dominated by sorting the unique points.
        PointF[] sorted = points
            .Distinct()
            .OrderBy(point => point.X)
            .ThenBy(point => point.Y)
            .ToArray();
        if (sorted.Length <= 2)
        {
            return sorted;
        }

        var hull = new List<PointF>();
        foreach (PointF point in sorted)
        {
            while (hull.Count >= 2 &&
                   Cross(hull[hull.Count - 2], hull[hull.Count - 1], point) <= 0)
            {
                hull.RemoveAt(hull.Count - 1);
            }
            hull.Add(point);
        }

        int lowerCount = hull.Count;
        for (int index = sorted.Length - 2; index >= 0; index--)
        {
            PointF point = sorted[index];
            while (hull.Count > lowerCount &&
                   Cross(hull[hull.Count - 2], hull[hull.Count - 1], point) <= 0)
            {
                hull.RemoveAt(hull.Count - 1);
            }
            hull.Add(point);
        }

        hull.RemoveAt(hull.Count - 1);
        return hull.ToArray();
    }

    private static double Cross(PointF origin, PointF first, PointF second)
    {
        return (first.X - origin.X) * (second.Y - origin.Y) -
            (first.Y - origin.Y) * (second.X - origin.X);
    }

    private static PointF RotateBack(double x, double y, double cosine, double sine)
    {
        return new PointF(
            (float)(x * cosine - y * sine),
            (float)(x * sine + y * cosine));
    }

    private static float Distance(PointF first, PointF second)
    {
        float x = first.X - second.X;
        float y = first.Y - second.Y;
        return (float)Math.Sqrt(x * x + y * y);
    }

    private static List<Rectangle> RemoveNested(List<Rectangle> rectangles)
    {
        if (rectangles.Count < 2)
        {
            return rectangles;
        }

        // A smaller box fully contained by another one represents the same text
        // component and would otherwise cause duplicate recognition.
        return rectangles
            .Where(rectangle => !rectangles.Any(
                other => rectangle != other && other.Contains(rectangle)))
            .ToList();
    }

    private sealed class Component
    {
        internal Component(int width, int height)
        {
            Left = width;
            Top = height;
        }

        internal int Bottom { get; private set; }

        internal List<int> Indices { get; } = new();

        internal int Left { get; private set; }

        internal float MaximumTextScore { get; private set; }

        internal int Right { get; private set; }

        internal int Top { get; private set; }

        internal void Add(int index, int x, int y, float textScore)
        {
            Indices.Add(index);
            Left = Math.Min(Left, x);
            Right = Math.Max(Right, x);
            Top = Math.Min(Top, y);
            Bottom = Math.Max(Bottom, y);
            MaximumTextScore = Math.Max(MaximumTextScore, textScore);
        }
    }
}
