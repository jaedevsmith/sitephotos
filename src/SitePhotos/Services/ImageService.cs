using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;

namespace SitePhotos.Services;

/// <summary>Makes JPEG thumbnails/previews from HEIC or JPEG originals (WPF can't decode HEIC by itself).</summary>
public static class ImageService
{
    /// <summary>
    /// Writes a JPEG no larger than maxSize×maxSize to dest. Returns the original's (oriented) width/height.
    /// </summary>
    public static (int Width, int Height) MakeJpeg(string source, string dest, int maxSize, int quality = 82)
    {
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dest)!);

        using var img = new MagickImage(source);
        img.AutoOrient();
        int w = (int)img.Width;
        int h = (int)img.Height;

        img.Thumbnail(new MagickGeometry((uint)maxSize, (uint)maxSize));
        img.Strip();
        img.Format = MagickFormat.Jpeg;
        img.Quality = (uint)quality;

        var tmp = dest + ".part";
        img.Write(tmp);
        File.Move(tmp, dest, overwrite: true);
        return (w, h);
    }
}

/// <summary>Loads JPEGs into frozen WPF images (safe to create on a background thread).</summary>
public static class ImageLoader
{
    public static ImageSource? LoadFrozen(string path, int decodeWidth)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad; // don't hold the file open
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (decodeWidth > 0) bmp.DecodePixelWidth = decodeWidth;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not load image {path}", ex);
            return null;
        }
    }
}
