using System.Buffers.Text;
using System.Text;
using CatalogoAnimes.Web.Inventory;

namespace CatalogoAnimes.Tests.Inventory;

public class SharedFolderLinkTests
{
    private const string Root = @"\\PC-MIDIA\f\Animes";

    [Fact]
    public void RoundTripsNamesWithAccentsSpacesAndPercentSigns()
    {
        const string path = @"\\pc-midia\F\animes\Edição 100% [DVD]";
        Assert.Equal(path, SharedFolderLink.Resolve(SharedFolderLink.Create(path)!, [Root], out var requested));
        Assert.Equal(path, requested);
    }

    [Theory]
    [InlineData(@"C:\Animes\Série")]
    [InlineData(@"\\PC-MIDIA\f$\Animes")]
    [InlineData(@"\\?\UNC\PC-MIDIA\f\Animes")]
    [InlineData(@"\\PC-MIDIA\f\Animes\..\Outra pasta")]
    [InlineData(@"\\PC-MIDIA\f\Animes\.. \Outra pasta")]
    [InlineData(@"\\PC-MIDIA\f\Animes/Outra pasta")]
    public void RejectsUnsupportedPathsEvenWhenPassedDirectlyToTheLauncher(string path)
    {
        Assert.Null(SharedFolderLink.Create(path));
        var url = "acervoanime-pasta://abrir/" + Base64Url.EncodeToString(Encoding.UTF8.GetBytes(path));
        Assert.Null(SharedFolderLink.Resolve(url, [Root], out var requested));
        Assert.Null(requested);
    }

    [Theory]
    [InlineData(@"\\PC-MIDIA\f\AnimesBackup\Série")]
    [InlineData(@"\\OutroPC\f\Animes\Série")]
    public void RejectsPathsOutsideAuthorizedRoots(string path)
    {
        Assert.Null(SharedFolderLink.Resolve(SharedFolderLink.Create(path)!, [Root], out var requested));
        Assert.Equal(path, requested);
    }

    [Theory]
    [InlineData("acervoanime-pasta://abrir/")]
    [InlineData("acervoanime-pasta://abrir/abc?extra=1")]
    [InlineData("acervoanime-pasta://outra-acao/abc")]
    [InlineData("acervoanime-pasta://abrir/_w")]
    public void RejectsInvalidLinks(string url) => Assert.Null(SharedFolderLink.Resolve(url, [Root], out _));
}
