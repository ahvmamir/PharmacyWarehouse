using PharmacyWarehouse.Domain.Import;

namespace PharmacyWarehouse.Domain.Tests;

// قالب پاسخ /api/Search/ByLetter سامانه‌ی TTAC (بخش ۱۵.۴ spec)؛ داده‌ی ساختگی.
public class TtacPageReaderTests
{
    private const string Sample = """
        {"Data":{"$id":"1","$values":[{"$id":"2","Irc":"TEST-0001","GTIN":"00000000000017","BrandName":"TEST ALPHA",
        "PersianBrandName":"داروی آزمایشی","PackageCount":30,"ConsumerPrice":"1000","IsTemporaryIRC":false,"ImageUrl":null}]},
        "RecordsTotal":25,"RecordsFiltered":10,"IsSuccess":true,"Result":1,"Message":""}
        """;

    [Fact]
    public void Parse_ReadsFieldsAsText()
    {
        var page = TtacPageReader.Parse(Sample);

        Assert.NotNull(page);
        Assert.Equal(25, page.RecordsTotal);
        var item = Assert.Single(page.Items);
        Assert.Equal("00000000000017", item["GTIN"]);
        Assert.Equal("30", item["PackageCount"]);
        Assert.Equal("FALSE", item["IsTemporaryIRC"]);
        Assert.Null(item["ImageUrl"]);
    }

    [Fact]
    public void Parse_ItemsGoThroughSameValidationAsCsv()
    {
        var collector = new CatalogRowCollector();
        foreach (var item in TtacPageReader.Parse(Sample)!.Items) collector.Add(c => item.GetValueOrDefault(c));

        var row = Assert.Single(collector.Result().Rows);
        Assert.Equal(30, row.PackageCount);
        Assert.Equal(1000, row.ConsumerPrice);
        Assert.False(row.IsTemporaryIrc);
        Assert.Equal("داروی آزمایشی", row.PersianBrandName);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"Data":{"$values":[]},"RecordsTotal":0,"IsSuccess":false}""")]
    [InlineData("""{"Data":{"$values":[]},"IsSuccess":true}""")]
    [InlineData("""{"Data":[],"RecordsTotal":0,"IsSuccess":true}""")]
    [InlineData("""{"Data":{"$values":[1]},"RecordsTotal":1,"IsSuccess":true}""")]
    public void Parse_UnexpectedShape_ReturnsNull(string json) => Assert.Null(TtacPageReader.Parse(json));

    [Fact]
    public void Parse_TooManyItems_ReturnsNull()
    {
        var items = string.Join(",", Enumerable.Repeat("{\"GTIN\":\"00000000000017\"}", TtacPageReader.MaxItemsPerPage + 1));
        Assert.Null(TtacPageReader.Parse($"{{\"Data\":{{\"$values\":[{items}]}},\"RecordsTotal\":1,\"IsSuccess\":true}}"));
    }
}
