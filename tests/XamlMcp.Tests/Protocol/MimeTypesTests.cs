using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Protocol;

public sealed class MimeTypesTests
{
    [Theory]
    [InlineData("a.png", "image/png")]
    [InlineData("a.jpg", "image/jpeg")]
    [InlineData("a.jpeg", "image/jpeg")]
    [InlineData("a.gif", "image/gif")]
    [InlineData("a.bmp", "image/bmp")]
    [InlineData("a.ico", "image/x-icon")]
    [InlineData("a.webp", "image/webp")]
    [InlineData("a.svg", "image/svg+xml")]
    [InlineData("a.xaml", "application/xaml+xml")]
    [InlineData("a.axaml", "application/xaml+xml")]
    [InlineData("a.json", "application/json")]
    [InlineData("a.xml", "application/xml")]
    [InlineData("a.txt", "text/plain")]
    [InlineData("a.html", "text/html")]
    [InlineData("a.htm", "text/html")]
    [InlineData("a.css", "text/css")]
    [InlineData("a.js", "text/javascript")]
    [InlineData("a.pdf", "application/pdf")]
    public void ForExtension_Should_Map_Every_Union_Table_Entry(string pathOrName, string expected)
        => Assert.Equal(expected, MimeTypes.ForExtension(pathOrName));

    [Fact]
    public void ForExtension_Should_Default_To_Octet_Stream_For_An_Unknown_Extension()
        => Assert.Equal("application/octet-stream", MimeTypes.ForExtension("a.unknownext"));

    [Fact]
    public void ForExtension_Should_Default_To_Octet_Stream_For_No_Extension()
        => Assert.Equal("application/octet-stream", MimeTypes.ForExtension("a"));

    [Fact]
    public void ForExtension_Should_Be_Case_Insensitive()
        => Assert.Equal("image/png", MimeTypes.ForExtension("A.PNG"));
}
