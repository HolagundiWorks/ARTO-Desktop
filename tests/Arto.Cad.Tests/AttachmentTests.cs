using System.Text;
using System.Text.Json.Nodes;
using SkiaSharp;
using Xunit;

namespace Arto.Cad.Tests;

public class AttachmentTests
{
    private static JsonObject Get(Mcp server, string arguments = "{}") => (JsonObject)server.Handle(new JsonObject
    {
        ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = "tools/call",
        ["params"] = new JsonObject { ["name"] = "get_attachment", ["arguments"] = JsonNode.Parse(arguments) }
    })!["result"]!;

    private static string Said(JsonObject reply) => (string)reply["content"]![0]!["text"]!;

    private static (Mcp Server, Attachments Held) Desk()
    {
        var session = new Session(Drawing.New());
        var held = new Attachments();
        return (new(() => session, attachments: held), held);
    }

    private static byte[] Picture(int width, int height, SKEncodedImageFormat format, Action<SKCanvas> draw)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap)) draw(canvas);
        using var data = bitmap.Encode(format, 95);
        return data.ToArray();
    }

    [Fact]
    public void An_attached_text_is_listed_and_read()
    {
        var (server, held) = Desk();
        Assert.Contains("nothing", Said(Get(server)));
        held.Add(Attachments.Read("Brief.txt", Encoding.UTF8.GetBytes("Two bedrooms\r\nKitchen on the east — ಅಡುಗೆ")));
        Assert.Contains("Brief.txt: text", Said(Get(server)));
        Assert.Equal("Two bedrooms\nKitchen on the east — ಅಡುಗೆ", Said(Get(server, """{"name":"brief.txt"}""")));
        Assert.True((bool)Get(server, """{"name":"C:\\secret.txt"}""")["isError"]!);
        held.Clear();
        Assert.Contains("nothing", Said(Get(server)));
    }

    [Fact]
    public void A_long_text_is_read_in_parts_that_join_up()
    {
        var (server, held) = Desk();
        // Each of these is two code units, and the first part would end between them.
        var text = "a" + string.Concat(Enumerable.Repeat("🏠", 25_000));
        held.Add(Attachments.Read("long.md", Encoding.UTF8.GetBytes(text)));
        var (read, offset) = ("", 0);
        while (true)
        {
            var part = Said(Get(server, $$"""{"name":"long.md","offset":{{offset}}}"""));
            var more = part.LastIndexOf("\n[", StringComparison.Ordinal);
            if (more < 0) { read += part; break; }
            read += part[..more];
            offset = int.Parse(part[(part.LastIndexOf(' ') + 1)..^1]);
        }
        Assert.Equal(text, read);
    }

    [Fact]
    public void Text_is_read_as_Windows_programs_save_it()
    {
        string Read(byte[] bytes) => Attachments.Read("a.csv", bytes).Text!;
        Assert.Equal("Café", Read(Encoding.Latin1.GetBytes("Café")));
        Assert.Equal("Café", Read([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("Café")]));
        Assert.Equal("Café", Read([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("Café")]));
    }

    [Fact]
    public void What_cannot_be_used_is_refused_with_a_reason()
    {
        string Why(string name, byte[] bytes) => Assert.Throws<ArgumentException>(() => Attachments.Read(name, bytes)).Message;
        Assert.Contains("not a text file or an image", Why("plan.exe", [1, 2]));
        Assert.Contains("empty", Why("a.txt", []));
        Assert.Contains("plain text", Why("a.txt", [65, 0, 0, 66]));
        Assert.Contains("as an image", Why("a.png", [1, 2, 3, 4]));
        var held = new Attachments();
        var note = Attachments.Read("note.txt", [65]);
        for (var i = 0; i < Attachments.Most; i++) held.Add(note);
        Assert.Equal("note 2.txt", held.Items[1].Name);
        Assert.Throws<ArgumentException>(() => held.Add(note));
    }

    [Fact]
    public void An_image_is_made_smaller_and_put_on_white()
    {
        var (server, held) = Desk();
        held.Add(Attachments.Read("sketch.png", Picture(3000, 1500, SKEncodedImageFormat.Png, c =>
            c.DrawRect(0, 0, 1500, 1500, new SKPaint { Color = SKColors.Black }))));
        var content = Get(server, """{"name":"sketch.png"}""")["content"]![0]!;
        Assert.Equal("image", (string)content["type"]!);
        Assert.Equal("image/png", (string)content["mimeType"]!);
        using var seen = SKBitmap.Decode(Convert.FromBase64String((string)content["data"]!));
        Assert.Equal((1568, 784), (seen.Width, seen.Height));
        Assert.Equal(SKColors.Black, seen.GetPixel(100, 100));
        Assert.Equal(SKColors.White, seen.GetPixel(1500, 100));
    }

    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(2, 1, 0)]
    [InlineData(3, 1, 1)]
    [InlineData(4, 0, 1)]
    [InlineData(5, 0, 0)]
    [InlineData(6, 1, 0)]
    [InlineData(7, 1, 1)]
    [InlineData(8, 0, 1)]
    public void A_photo_is_turned_the_right_way_up(byte orientation, int right, int foot)
    {
        // The sensor's first corner is red; the orientation says where that corner belongs.
        var jpeg = Picture(400, 200, SKEncodedImageFormat.Jpeg, c =>
        {
            c.Clear(SKColors.White);
            c.DrawRect(0, 0, 80, 80, new SKPaint { Color = SKColors.Red });
        });
        byte[] exif = [0xFF, 0xE1, 0, 34, .. "Exif\0\0"u8, .. "MM"u8, 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, orientation, 0, 0, 0, 0, 0, 0];
        var item = Attachments.Read("photo.jpg", [.. jpeg[..2], .. exif, .. jpeg[2..]]);
        Assert.Equal("image/jpeg", item.Mime);
        using var seen = SKBitmap.Decode(item.Image);
        Assert.Equal(orientation >= 5 ? (200, 400) : (400, 200), (seen.Width, seen.Height));
        var corner = seen.GetPixel(right == 1 ? seen.Width - 20 : 20, foot == 1 ? seen.Height - 20 : 20);
        Assert.True(corner.Red > 200 && corner.Green < 60, $"{corner}");
    }

    [Fact]
    public void A_script_cannot_attach_a_file() =>
        Assert.False(new Session(Drawing.New()).Script(["ATTACH"]).Ok);
}
