namespace SitePhotos.Services;

/// <summary>Layout of the app-owned library folder.</summary>
public static class LibraryPaths
{
    public static string Database(string root) => Path.Combine(root, "sitephotos.db");

    /// <summary>Originals live under Photos\YYYY\YYYY-MM\. Stored relative to the library root in the DB.</summary>
    public static string PhotosDir(string root) => Path.Combine(root, "Photos");

    public static string Thumb(string root, string hash) =>
        Path.Combine(root, ".thumbs", hash[..2], hash + ".jpg");

    public static string Preview(string root, string hash) =>
        Path.Combine(root, ".previews", hash[..2], hash + ".jpg");
}
