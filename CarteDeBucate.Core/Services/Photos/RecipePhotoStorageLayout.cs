public static class RecipePhotoStorageLayout
{
    public const string RootMarkerFileName = ".account-recovery-root.json";

    public static void ValidateStorageKey(string storageFileName)
    {
        if (string.IsNullOrWhiteSpace(storageFileName))
        {
            throw new ArgumentException(
                "The storage file name is required.",
                nameof(storageFileName));
        }

        if (Path.IsPathFullyQualified(storageFileName)
            || storageFileName.Contains("..", StringComparison.Ordinal)
            || storageFileName.Contains(Path.DirectorySeparatorChar)
            || storageFileName.Contains(Path.AltDirectorySeparatorChar)
            || storageFileName.Contains('/')
            || storageFileName.Contains('\\')
            || storageFileName.Any(char.IsControl))
        {
            throw new ArgumentException(
                "The storage file name is invalid.",
                nameof(storageFileName));
        }

        int extensionStart = storageFileName.IndexOf('.');

        if (extensionStart <= 0
            || storageFileName.IndexOf('.', extensionStart + 1) >= 0)
        {
            throw new ArgumentException(
                "The storage file name is not canonical.",
                nameof(storageFileName));
        }

        string guidPart = storageFileName[..extensionStart];
        string extension = storageFileName[extensionStart..];

        if (!Guid.TryParseExact(guidPart, "N", out Guid identifier)
            || identifier == Guid.Empty
            || !string.Equals(
                guidPart,
                identifier.ToString("N"),
                StringComparison.Ordinal)
            || extension is not (".jpg" or ".png" or ".webp"))
        {
            throw new ArgumentException(
                "The storage file name is not canonical.",
                nameof(storageFileName));
        }
    }
}
