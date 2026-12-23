using Microsoft.Extensions.Options;
using Nafas.Application.Abstractions;
using Nafas.Application.Exceptions;
using Nafas.Application.Models;
using Nafas.Application.Options;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Nafas.Infrastructure.Imaging;

/// <summary>
/// Never trusts the file extension or Content-Type: the real format is read from the bytes.
/// Output is a fresh PNG with all metadata (EXIF, ICC, XMP, IPTC, PNG text chunks) removed.
/// </summary>
public sealed class ImageSharpProcessor : IImageProcessor
{
    private readonly UploadOptions _opt;

    public ImageSharpProcessor(IOptions<UploadOptions> options) => _opt = options.Value;

    public ProcessedImage Sanitize(byte[] data)
    {
        ImageInfo info;
        try
        {
            info = Image.Identify(data);
        }
        catch (UnknownImageFormatException)
        {
            throw new AnalysisException(AnalysisErrorCodes.UnsupportedMediaType);
        }
        catch (InvalidImageContentException ex)
        {
            throw new AnalysisException(AnalysisErrorCodes.InvalidImage, inner: ex);
        }

        var format = info.Metadata.DecodedImageFormat?.Name;
        if (format is not ("JPEG" or "PNG"))
            throw new AnalysisException(AnalysisErrorCodes.UnsupportedMediaType, $"Format {format} is not supported.");

        if (Math.Min(info.Width, info.Height) < _opt.MinSidePx)
            throw new AnalysisException(AnalysisErrorCodes.ImageTooSmall);
        if (Math.Max(info.Width, info.Height) > _opt.MaxSidePx)
            throw new AnalysisException(AnalysisErrorCodes.ImageDimensionsTooLarge);

        try
        {
            using var image = Image.Load<Rgb24>(data);

            image.Mutate(x => x.AutoOrient());
            if (Math.Max(image.Width, image.Height) > _opt.StoredMaxSidePx)
            {
                image.Mutate(x => x.Resize(new ResizeOptions
                {
                    Size = new Size(_opt.StoredMaxSidePx, _opt.StoredMaxSidePx),
                    Mode = ResizeMode.Max
                }));
            }

            image.Metadata.ExifProfile = null;
            image.Metadata.IccProfile = null;
            image.Metadata.XmpProfile = null;
            image.Metadata.IptcProfile = null;
            image.Metadata.GetPngMetadata().TextData.Clear();

            using var ms = new MemoryStream();
            image.SaveAsPng(ms, new PngEncoder { ColorType = PngColorType.Rgb });
            return new ProcessedImage(ms.ToArray(), image.Width, image.Height);
        }
        catch (Exception ex) when (ex is InvalidImageContentException or ImageFormatException or NotSupportedException)
        {
            throw new AnalysisException(AnalysisErrorCodes.InvalidImage, "The image is corrupted or truncated.", ex);
        }
    }
}
