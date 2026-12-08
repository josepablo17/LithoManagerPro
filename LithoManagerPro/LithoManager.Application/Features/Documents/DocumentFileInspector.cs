using System.IO.Compression;

namespace LithoManager.Application.Features.Documents;

public enum DocumentFileRejection
{
    None = 0,
    UnsupportedExtension = 1,
    ContentDoesNotMatchExtension = 2,
    EmptyFile = 3,
}

public sealed record AllowedDocumentFileType(
    string Name,
    string ContentType,
    IReadOnlyList<string> Extensions);

public sealed record DocumentFileInspection(
    bool IsAllowed,
    string? ContentType,
    DocumentFileRejection Rejection)
{
    public static DocumentFileInspection Allowed(string contentType) =>
        new(true, contentType, DocumentFileRejection.None);

    public static DocumentFileInspection Rejected(DocumentFileRejection rejection) =>
        new(false, null, rejection);
}

/// <summary>
/// Decides whether an uploaded file is an allowed document by looking at
/// its real content, not at what the browser declares. The extension
/// selects the expected type and the first bytes (file signature, or
/// "magic number") must match it; a DOCX must also be a ZIP package with
/// the Word document parts. The content type stored and served afterwards
/// is the canonical one for the detected type.
/// </summary>
public static class DocumentFileInspector
{
    public static readonly IReadOnlyList<AllowedDocumentFileType> AllowedTypes =
    [
        new("PDF", "application/pdf", [".pdf"]),
        new("JPG", "image/jpeg", [".jpg", ".jpeg"]),
        new("PNG", "image/png", [".png"]),
        new("Word (DOCX)", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", [".docx"]),
    ];

    public static readonly IReadOnlySet<string> AllowedContentTypes =
        AllowedTypes.Select(type => type.ContentType).ToHashSet(StringComparer.Ordinal);

    private static readonly byte[] PdfSignature = "%PDF-"u8.ToArray();
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] ZipSignature = [0x50, 0x4B, 0x03, 0x04];

    /// <summary>
    /// Inspects a seekable stream and leaves it positioned at the start.
    /// </summary>
    public static DocumentFileInspection Inspect(Stream content, string? fileName)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (!content.CanSeek)
        {
            throw new ArgumentException(
                "The document stream must be seekable to inspect it.",
                nameof(content));
        }

        string extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();

        AllowedDocumentFileType? expected = AllowedTypes.FirstOrDefault(
            type => type.Extensions.Contains(extension));

        if (expected is null)
        {
            return DocumentFileInspection.Rejected(DocumentFileRejection.UnsupportedExtension);
        }

        if (content.Length == 0)
        {
            return DocumentFileInspection.Rejected(DocumentFileRejection.EmptyFile);
        }

        try
        {
            bool matches = expected.ContentType switch
            {
                "application/pdf" => StartsWith(content, PdfSignature),
                "image/jpeg" => StartsWith(content, JpegSignature),
                "image/png" => StartsWith(content, PngSignature),
                _ => StartsWith(content, ZipSignature) && IsWordPackage(content),
            };

            return matches
                ? DocumentFileInspection.Allowed(expected.ContentType)
                : DocumentFileInspection.Rejected(DocumentFileRejection.ContentDoesNotMatchExtension);
        }
        finally
        {
            content.Position = 0;
        }
    }

    private static bool StartsWith(Stream content, byte[] signature)
    {
        content.Position = 0;

        Span<byte> header = stackalloc byte[signature.Length];
        int read = content.ReadAtLeast(header, signature.Length, throwOnEndOfStream: false);

        return read == signature.Length && header.SequenceEqual(signature);
    }

    /// <summary>
    /// A DOCX is a ZIP package; any ZIP renamed to .docx is rejected
    /// unless it has the Word content types and main document part.
    /// </summary>
    private static bool IsWordPackage(Stream content)
    {
        content.Position = 0;

        try
        {
            using ZipArchive archive = new(content, ZipArchiveMode.Read, leaveOpen: true);

            return archive.GetEntry("[Content_Types].xml") is not null
                && archive.GetEntry("word/document.xml") is not null;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
