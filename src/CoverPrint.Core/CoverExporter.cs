namespace CoverPrint.Core;

public static class CoverExporter
{
    /// <summary>Default file extension and the check used by the save dialogs.</summary>
    public static string EnsurePdfExtension(string path) =>
        path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? path : path + ".pdf";

    /// <summary>
    /// Writes the PDF to a temporary file next to <paramref name="destination"/> and moves it into place
    /// only once complete, so an existing file is never left truncated if something fails.
    /// </summary>
    public static void ExportAtomically(string destination, CoverImage image, ExportOptions options)
    {
        string full = Path.GetFullPath(destination);
        string directory = Path.GetDirectoryName(full) ?? throw new IOException("Invalid destination folder.");
        string temporary = Path.Combine(directory, $".{Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.None))
            {
                PdfCoverWriter.Write(stream, image, options);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, full, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(temporary);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
            throw;
        }
    }
}
