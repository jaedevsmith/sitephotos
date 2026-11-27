using MetadataExtractor;
using MetadataExtractor.Formats.Exif;

namespace SitePhotos.Services;

public sealed record ExifInfo(
    DateTime? TakenAt,
    string? TzOffset,
    double? Lat,
    double? Lon,
    double? Alt,
    double? Heading)
{
    public static readonly ExifInfo Empty = new(null, null, null, null, null, null);
}

/// <summary>Pulls capture time and GPS out of HEIC/JPEG files.</summary>
public static class ExifReader
{
    // EXIF 2.31 OffsetTimeOriginal, e.g. "-05:00". iPhones write it.
    private const int TagOffsetTimeOriginal = 0x9011;

    public static ExifInfo Read(string path)
    {
        try
        {
            var dirs = ImageMetadataReader.ReadMetadata(path);

            DateTime? taken = null;
            string? tz = null;
            foreach (var sub in dirs.OfType<ExifSubIfdDirectory>())
            {
                if (taken is null && sub.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var dt))
                    taken = dt;
                tz ??= sub.GetString(TagOffsetTimeOriginal);
            }
            // Fallback: IFD0 DateTime (modification time written by camera)
            if (taken is null)
            {
                foreach (var ifd0 in dirs.OfType<ExifIfd0Directory>())
                {
                    if (ifd0.TryGetDateTime(ExifDirectoryBase.TagDateTime, out var dt))
                    {
                        taken = dt;
                        break;
                    }
                }
            }

            double? lat = null, lon = null, alt = null, heading = null;
            var gps = dirs.OfType<GpsDirectory>().FirstOrDefault();
            if (gps != null)
            {
                if (gps.GetGeoLocation() is { } loc && !(loc.Latitude == 0 && loc.Longitude == 0))
                {
                    lat = loc.Latitude;
                    lon = loc.Longitude;
                }

                if (gps.TryGetRational(GpsDirectory.TagAltitude, out var altR))
                {
                    alt = altR.ToDouble();
                    // AltitudeRef 1 = below sea level
                    if (gps.TryGetInt32(GpsDirectory.TagAltitudeRef, out var altRef) && altRef == 1)
                        alt = -alt;
                }

                if (gps.TryGetRational(GpsDirectory.TagImgDirection, out var dirR))
                    heading = dirR.ToDouble();
            }

            return new ExifInfo(taken, tz, lat, lon, alt, heading);
        }
        catch (Exception ex)
        {
            Log.Warn($"EXIF read failed: {path}", ex);
            return ExifInfo.Empty;
        }
    }
}
