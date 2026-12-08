using System.IO.Compression;
using System.Text;
using LithoManager.Application.Features.Documents;
using Xunit;

namespace LithoManager.UnitTests.Features.Documents;

public sealed class DocumentFileInspectorTests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF");
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00];
    private static readonly byte[] WindowsExecutable = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00];
    private static readonly byte[] Html = Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>");

    [Theory]
    [InlineData("contrato.pdf", "application/pdf")]
    [InlineData("CEDULA.PDF", "application/pdf")]
    public void Inspect_RealPdf_IsAllowed(string fileName, string expectedContentType)
    {
        AssertAllowed(Pdf, fileName, expectedContentType);
    }

    [Theory]
    [InlineData("foto.jpg")]
    [InlineData("foto.jpeg")]
    public void Inspect_RealJpeg_IsAllowed(string fileName)
    {
        AssertAllowed(Jpeg, fileName, "image/jpeg");
    }

    [Fact]
    public void Inspect_RealPng_IsAllowed()
    {
        AssertAllowed(Png, "firma.png", "image/png");
    }

    [Fact]
    public void Inspect_RealDocx_IsAllowed()
    {
        AssertAllowed(
            CreateZip("[Content_Types].xml", "word/document.xml"),
            "carta.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document");
    }

    [Theory]
    [InlineData("contrato.pdf")]
    [InlineData("foto.jpg")]
    [InlineData("carta.docx")]
    public void Inspect_ExecutableRenamedToAnAllowedExtension_IsRejected(string fileName)
    {
        AssertRejected(WindowsExecutable, fileName, DocumentFileRejection.ContentDoesNotMatchExtension);
    }

    [Fact]
    public void Inspect_HtmlDisguisedAsPdf_IsRejected()
    {
        AssertRejected(Html, "contrato.pdf", DocumentFileRejection.ContentDoesNotMatchExtension);
    }

    [Fact]
    public void Inspect_PngRenamedToJpg_IsRejected()
    {
        // Both are images, but the declared type must be the real one.
        AssertRejected(Png, "foto.jpg", DocumentFileRejection.ContentDoesNotMatchExtension);
    }

    [Fact]
    public void Inspect_AnyZipRenamedToDocx_IsRejected()
    {
        AssertRejected(
            CreateZip("payload.exe", "readme.txt"),
            "carta.docx",
            DocumentFileRejection.ContentDoesNotMatchExtension);
    }

    [Fact]
    public void Inspect_CorruptZipWithDocxSignature_IsRejected()
    {
        byte[] corrupt = [0x50, 0x4B, 0x03, 0x04, 0x00, 0x01, 0x02, 0x03];

        AssertRejected(corrupt, "carta.docx", DocumentFileRejection.ContentDoesNotMatchExtension);
    }

    [Theory]
    [InlineData("malware.exe")]
    [InlineData("pagina.html")]
    [InlineData("script.js")]
    [InlineData("contrato.pdf.exe")]
    [InlineData("sin-extension")]
    [InlineData("notas.txt")]
    public void Inspect_ExtensionOutsideTheAllowList_IsRejected(string fileName)
    {
        // Even with valid PDF content, the extension must be allowed.
        AssertRejected(Pdf, fileName, DocumentFileRejection.UnsupportedExtension);
    }

    [Fact]
    public void Inspect_EmptyFile_IsRejected()
    {
        AssertRejected([], "contrato.pdf", DocumentFileRejection.EmptyFile);
    }

    [Fact]
    public void Inspect_LeavesTheStreamAtTheStartForStorage()
    {
        using MemoryStream stream = new(Pdf);
        stream.Position = 3;

        DocumentFileInspector.Inspect(stream, "contrato.pdf");

        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void Inspect_NonSeekableStream_Throws()
    {
        using NonSeekableStream stream = new(Pdf);

        Assert.Throws<ArgumentException>(
            () => DocumentFileInspector.Inspect(stream, "contrato.pdf"));
    }

    private static void AssertAllowed(byte[] content, string fileName, string expectedContentType)
    {
        using MemoryStream stream = new(content);

        DocumentFileInspection inspection = DocumentFileInspector.Inspect(stream, fileName);

        Assert.True(inspection.IsAllowed);
        Assert.Equal(expectedContentType, inspection.ContentType);
        Assert.Equal(DocumentFileRejection.None, inspection.Rejection);
    }

    private static void AssertRejected(byte[] content, string fileName, DocumentFileRejection expected)
    {
        using MemoryStream stream = new(content);

        DocumentFileInspection inspection = DocumentFileInspector.Inspect(stream, fileName);

        Assert.False(inspection.IsAllowed);
        Assert.Null(inspection.ContentType);
        Assert.Equal(expected, inspection.Rejection);
    }

    private static byte[] CreateZip(params string[] entryNames)
    {
        using MemoryStream stream = new();

        using (ZipArchive archive = new(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (string entryName in entryNames)
            {
                ZipArchiveEntry entry = archive.CreateEntry(entryName);
                using StreamWriter writer = new(entry.Open());
                writer.Write("<xml/>");
            }
        }

        return stream.ToArray();
    }

    private sealed class NonSeekableStream(byte[] content) : MemoryStream(content)
    {
        public override bool CanSeek => false;
    }
}
