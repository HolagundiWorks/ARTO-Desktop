using System.Text;
using SkiaSharp;

namespace Arto.Cad;

/// <param name="Text">The words of a text file; null for an image.</param>
/// <param name="Image">The picture as it is sent, made small enough for an AI to take; null for text.</param>
public sealed record Attachment(string Name, string? Text, byte[]? Image, string Mime)
{
    public string Size => Text is not null ? $"{Text.Length:N0} characters" : $"{Image!.Length / 1024 + 1:N0} KB";
}

/// <summary>
/// What the user has given the AI to work from: text files and images. Each is read once, when the user attaches it, so
/// the AI sees only what was attached and never a file of its own choosing.
/// </summary>
public sealed class Attachments
{
    public const int Most = 10;
    public const long LargestFile = 25_000_000;
    private const int LongestText = 1_000_000, LongestSide = 1568, LargestPicture = 3_000_000;
    private const long MostPixels = 120_000_000;
    public static readonly IReadOnlyList<string> TextTypes = [".txt", ".md", ".csv", ".tsv", ".json", ".xml", ".log"];
    public static readonly IReadOnlyList<string> ImageTypes = [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif"];

    private readonly List<Attachment> items = [];
    public IReadOnlyList<Attachment> Items => items;

    public static bool Takes(string name) => IsText(name) || IsImage(name);
    private static bool IsText(string name) => TextTypes.Contains(Path.GetExtension(name).ToLowerInvariant());
    private static bool IsImage(string name) => ImageTypes.Contains(Path.GetExtension(name).ToLowerInvariant());

    /// <summary>Reads what a file holds. Says what is wrong with an ArgumentException the user can act on.</summary>
    public static Attachment Read(string name, byte[] content)
    {
        if (!Takes(name)) throw new ArgumentException($"{name} is not a text file or an image. Attach {Kinds}.");
        if (content.Length == 0) throw new ArgumentException($"{name} is empty.");
        if (content.LongLength > LargestFile) throw new ArgumentException($"{name} is over {LargestFile / 1_000_000} MB.");
        return IsText(name) ? new(name, Words(name, content), null, "text/plain") : Picture(name, content);
    }

    public static string Kinds => string.Join(", ", TextTypes.Concat(ImageTypes).Select(t => t[1..]));

    /// <summary>Adds it, under a name of its own.</summary>
    public Attachment Add(Attachment item)
    {
        if (items.Count >= Most) throw new ArgumentException($"{Most} files are attached, the most there can be. Remove one first.");
        var name = item.Name;
        for (var i = 2; Find(name) is not null; i++)
            name = $"{Path.GetFileNameWithoutExtension(item.Name)} {i}{Path.GetExtension(item.Name)}";
        items.Add(item with { Name = name });
        return items[^1];
    }

    public Attachment? Find(string name) => items.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    public void Remove(Attachment item) => items.Remove(item);
    public void Clear() => items.Clear();

    private static string Words(string name, byte[] content)
    {
        Encoding encoding = content switch
        {
            [0xFF, 0xFE, ..] => Encoding.Unicode,
            [0xFE, 0xFF, ..] => Encoding.BigEndianUnicode,
            _ => new UTF8Encoding(false, true)
        };
        string text;
        try { text = encoding.GetString(content); }
        // Older Windows programs save in the Western code page.
        catch (DecoderFallbackException) { text = Encoding.Latin1.GetString(content); }
        text = text.TrimStart('\uFEFF').Replace("\r\n", "\n");
        if (text.Contains('\0')) throw new ArgumentException($"{name} does not hold plain text.");
        if (text.Length > LongestText) throw new ArgumentException($"{name} is over {LongestText:N0} characters.");
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException($"{name} is empty.");
        return text;
    }

    private static Attachment Picture(string name, byte[] content)
    {
        using var data = SKData.CreateCopy(content);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.Info.Width < 1 || codec.Info.Height < 1) throw new ArgumentException($"{name} could not be read as an image.");
        if ((long)codec.Info.Width * codec.Info.Height > MostPixels) throw new ArgumentException($"{name} has too many pixels.");
        using var read = SKBitmap.Decode(codec) ?? throw new ArgumentException($"{name} could not be read as an image.");
        // A phone keeps a photo as the sensor saw it and notes which way is up.
        var turn = codec.EncodedOrigin;
        var onSide = turn is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        float w = read.Width, h = read.Height;
        var scale = Math.Min(1f, LongestSide / Math.Max(w, h));
        var (across, down) = onSide ? (h, w) : (w, h);
        using var surface = SKSurface.Create(new SKImageInfo(Math.Max(1, (int)MathF.Round(across * scale)), Math.Max(1, (int)MathF.Round(down * scale))));
        // Black lines on a clear ground need paper under them.
        surface.Canvas.Clear(SKColors.White);
        surface.Canvas.Scale(scale);
        surface.Canvas.Concat(turn switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            _ => SKMatrix.Identity
        });
        using var whole = SKImage.FromBitmap(read);
        surface.Canvas.DrawImage(whole, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var picture = surface.Snapshot();
        // Lines stay sharp in a PNG; a photo is far smaller as a JPEG.
        var photo = codec.EncodedFormat == SKEncodedImageFormat.Jpeg;
        var made = Encoded(picture, photo);
        if (!photo && made.Length > LargestPicture) (photo, made) = (true, Encoded(picture, true));
        return new(name, null, made, photo ? "image/jpeg" : "image/png");
    }

    private static byte[] Encoded(SKImage picture, bool photo)
    {
        using var encoded = picture.Encode(photo ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, 88);
        return encoded.ToArray();
    }
}
