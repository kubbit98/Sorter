using Sorter.Data;

namespace Sorter.Tests;

public class FileFilterTests
{
    private static FilterCondition Ext(FilterOperator op, params string[] values) =>
        new() { Field = FilterField.Extension, Operator = op, Values = values };

    private static FilterCondition Name(FilterOperator op, params string[] values) =>
        new() { Field = FilterField.Name, Operator = op, Values = values };

    private static FilterCondition Or(FilterCondition condition)
    {
        condition.Join = FilterJoin.Or;
        return condition;
    }

    private static FileFilter Legacy(bool useWhiteList, string[] whiteList, string[] blackList) =>
        new([FileFilter.FromExtensionList(useWhiteList, whiteList, blackList)]);

    [Theory]
    [InlineData("a.jpg")]
    [InlineData("a.MP4")]
    [InlineData("noextension")]
    public void AllowAll_AllowsAnyFile(string fileName)
    {
        Assert.True(FileFilter.AllowAll.IsAllowed(fileName));
    }

    [Theory]
    [InlineData(".ds_store")]
    [InlineData(".DS_Store")]
    public void DsStore_IsAlwaysExcluded(string fileName)
    {
        Assert.False(FileFilter.AllowAll.IsAllowed(fileName));
        Assert.False(Legacy(true, ["ds_store"], []).IsAllowed(fileName));
    }

    [Theory]
    [InlineData("a.mp4", false)]
    [InlineData("a.MP4", false)]
    [InlineData("a.jpg", true)]
    [InlineData("noextension", true)]
    public void LegacyBlackList_ExcludesListedExtensionsIgnoringCase(string fileName, bool expected)
    {
        Assert.Equal(expected, Legacy(false, ["txt"], ["Mp4"]).IsAllowed(fileName));
    }

    [Theory]
    [InlineData("a.txt", true)]
    [InlineData("a.TXT", true)]
    [InlineData("a.jpg", false)]
    [InlineData("noextension", false)]
    public void LegacyWhiteList_AllowsOnlyListedExtensionsIgnoringCase(string fileName, bool expected)
    {
        Assert.Equal(expected, Legacy(true, ["Txt"], ["txt"]).IsAllowed(fileName));
    }

    [Fact]
    public void EmptyLegacyWhiteList_AllowsNothing()
    {
        Assert.False(Legacy(true, [], []).IsAllowed("a.jpg"));
    }

    [Theory]
    [InlineData("jpg", "jpg")]
    [InlineData(".jpg", "jpg")]
    [InlineData("  .JPG ", "JPG")]
    [InlineData("tar.gz", "tar.gz")]
    [InlineData(".", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizeExtension_DropsSurroundingSpacesAndLeadingDot(string? input, string expected)
    {
        Assert.Equal(expected, FileFilter.NormalizeExtension(input));
    }

    [Fact]
    public void ExtensionValuesWithLeadingDot_StillMatch()
    {
        // e.g. entered before the configuration dialog normalized them
        Assert.False(Legacy(false, [], [".mp4"]).IsAllowed("a.mp4"));
        Assert.True(Legacy(true, [" .TXT"], []).IsAllowed("a.txt"));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("*", true)]
    [InlineData("jpg", false)]
    public void FileWithoutExtension_MatchesEmptyOrStarExtension(string value, bool expected)
    {
        Assert.Equal(expected, new FileFilter([Ext(FilterOperator.MatchesAny, value)]).IsAllowed("noextension"));
    }

    [Theory]
    [InlineData("my_test_photo.jpg", false)]
    [InlineData("TEST.jpg", false)]
    [InlineData("photo.jpg", true)]
    public void NamePattern_MatchesAnywhereIgnoringCase(string fileName, bool expected)
    {
        Assert.Equal(expected, new FileFilter([Name(FilterOperator.MatchesNone, "*test*")]).IsAllowed(fileName));
    }

    [Theory]
    [InlineData("IMG_0001.jpg", true)]
    [InlineData("DSC0001.jpg", true)]
    [InlineData("photo_IMG_.jpg", false)]
    [InlineData("IMG_.png", false)]
    public void NamePattern_IncludesExtensionAndSupportsQuestionMark(string fileName, bool expected)
    {
        var filter = new FileFilter([Name(FilterOperator.MatchesAny, "IMG_*.jpg", "DSC????.jpg")]);

        Assert.Equal(expected, filter.IsAllowed(fileName));
    }

    [Theory]
    [InlineData("IMG_1.jpg", true)]
    [InlineData("IMG_1.png", false)]
    [InlineData("photo.jpg", false)]
    public void And_RequiresBothConditions(string fileName, bool expected)
    {
        var filter = new FileFilter([Ext(FilterOperator.MatchesAny, "jpg"), Name(FilterOperator.MatchesAny, "IMG_*")]);

        Assert.Equal(expected, filter.IsAllowed(fileName));
    }

    [Theory]
    [InlineData("photo.jpg", true)]
    [InlineData("notes.txt", false)]
    [InlineData("README.txt", true)]
    public void Or_WorksAsExceptionToBlackList(string fileName, bool expected)
    {
        var filter = new FileFilter([Ext(FilterOperator.MatchesNone, "txt"), Or(Name(FilterOperator.MatchesAny, "README*"))]);

        Assert.Equal(expected, filter.IsAllowed(fileName));
    }

    [Theory]
    [InlineData("photo.jpg", true)]
    [InlineData("photo_test.jpg", false)]
    [InlineData("photo.png", false)]
    [InlineData("my_notes.txt", true)]
    [InlineData("test_notes.txt", true)]
    public void And_BindsTighterThanOr(string fileName, bool expected)
    {
        // (jpg AND not *test*) OR *notes*
        var filter = new FileFilter([
            Ext(FilterOperator.MatchesAny, "jpg"),
            Name(FilterOperator.MatchesNone, "*test*"),
            Or(Name(FilterOperator.MatchesAny, "*notes*"))]);

        Assert.Equal(expected, filter.IsAllowed(fileName));
    }

    [Fact]
    public void JoinOfFirstCondition_IsIgnored()
    {
        var filter = new FileFilter([Or(Ext(FilterOperator.MatchesAny, "jpg")), Name(FilterOperator.MatchesAny, "IMG_*")]);

        Assert.True(filter.IsAllowed("IMG_1.jpg"));
        Assert.False(filter.IsAllowed("photo.jpg"));
    }

    [Fact]
    public void NullValues_AreTreatedAsEmpty()
    {
        var condition = Name(FilterOperator.MatchesNone);
        condition.Values = null!;

        Assert.True(new FileFilter([condition]).IsAllowed("a.jpg"));
    }
}
