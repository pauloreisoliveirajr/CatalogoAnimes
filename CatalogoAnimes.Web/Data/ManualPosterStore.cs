using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace CatalogoAnimes.Web.Data;

public sealed class ManualPosterStore(IDbContextFactory<CatalogDbContext> factory)
{
    public const long UploadLimit = 8 * 1024 * 1024;
    private const int PixelLimit = 36_000_000;

    public static string Url(int animeId, Guid version) => $"/anime/{animeId}/foto/{version:D}";

    public async Task<Guid?> SaveAsync(int animeId, Stream upload, CancellationToken ct = default)
    {
        // The browser stream is already bounded, but a direct caller may provide a larger stream.
        using var input = new MemoryStream();
        var buffer = new byte[81920];
        int count;
        while ((count = await upload.ReadAsync(buffer, ct)) > 0)
        {
            if (input.Length + count > UploadLimit)
                throw new InvalidDataException("Escolha uma foto de até 8 MB.");
            await input.WriteAsync(buffer.AsMemory(0, count), ct);
        }

        input.Position = 0;
        var contents = Normalize(input);
        var version = Guid.NewGuid();
        await using var db = await factory.CreateDbContextAsync(ct);
        var saved = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO ManualPosters (AnimeId, Version, Contents)
            SELECT {animeId}, {version}, {contents}
            WHERE EXISTS (SELECT 1 FROM Animes WHERE Id = {animeId})
            ON CONFLICT(AnimeId) DO UPDATE SET Version = excluded.Version, Contents = excluded.Contents;
            """, ct);
        return saved == 0 ? null : version;
    }

    private static byte[] Normalize(Stream input)
    {
        const string invalidImage = "O arquivo não é uma imagem JPG, PNG ou WebP válida.";
        using var codec = SKCodec.Create(input);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp))
            throw new InvalidDataException(invalidImage);

        var (width, height) = (codec.Info.Width, codec.Info.Height);
        if (width > 10000 || height > 10000 || (long)width * height > PixelLimit)
            throw new InvalidDataException("A foto ultrapassa o limite de 36 megapixels ou 10.000 pixels por lado.");
        if (width <= 0 || height <= 0)
            throw new InvalidDataException(invalidImage);

        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var source = new SKBitmap(info);
        if (codec.GetPixels(info, source.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException(invalidImage);

        var origin = codec.EncodedOrigin;
        var (orientedWidth, orientedHeight) = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom ? (height, width) : (width, height);
        var scale = Math.Min(1, 1080d / Math.Max(orientedWidth, orientedHeight));
        var targetWidth = Math.Max(1, (int)Math.Round(orientedWidth * scale));
        var targetHeight = Math.Max(1, (int)Math.Round(orientedHeight * scale));
        using var target = new SKBitmap(targetWidth, targetHeight, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(target);
        using var image = SKImage.FromBitmap(source);
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(targetWidth / (float)orientedWidth, targetHeight / (float)orientedHeight);
        canvas.Concat(OrientationMatrix(origin, width, height));
        canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
        canvas.Flush();

        using var result = SKImage.FromBitmap(target);
        using var encoded = result.Encode(SKEncodedImageFormat.Webp, 85)
            ?? throw new InvalidDataException("Não foi possível preparar a imagem.");
        return encoded.ToArray();
    }

    private static SKMatrix OrientationMatrix(SKEncodedOrigin origin, int width, int height) => origin switch
    {
        SKEncodedOrigin.TopRight => new(-1, 0, width, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new(-1, 0, width, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new(1, 0, 0, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new(0, -1, height, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new(0, -1, height, -1, 0, width, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new(0, 1, 0, -1, 0, width, 0, 0, 1),
        _ => SKMatrix.Identity
    };

    public async Task RemoveAsync(int animeId, Guid version, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.ManualPosters.Where(poster => poster.AnimeId == animeId && poster.Version == version).ExecuteDeleteAsync(ct);
    }

    public async Task<byte[]?> ReadAsync(int animeId, Guid version, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.ManualPosters.AsNoTracking().Where(poster => poster.AnimeId == animeId && poster.Version == version)
            .Select(poster => poster.Contents).SingleOrDefaultAsync(ct);
    }

    public async Task<Guid?> GetVersionAsync(int animeId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.ManualPosters.AsNoTracking().Where(poster => poster.AnimeId == animeId)
            .Select(poster => (Guid?)poster.Version).SingleOrDefaultAsync(ct);
    }
}
