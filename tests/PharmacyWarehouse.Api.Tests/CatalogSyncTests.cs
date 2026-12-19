using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PharmacyWarehouse.Api.DataTools;
using PharmacyWarehouse.Domain.Contracts;

namespace PharmacyWarehouse.Api.Tests;

// دریافت فهرست مرجع از سامانه‌ی TTAC (بخش ۱۵.۴ spec) با منبع ساختگی؛ هیچ تستی به شبکه وصل نمی‌شود. فقط داده‌ی ساختگی.
public class CatalogSyncTests : ApiTestBase
{
    private readonly FakeTtacSource _source = new();
    private HttpClient Keeper { get; set; } = null!;

    public override async Task InitializeAsync()
    {
        await InitializeAppAsync(enabled: true);
    }

    private async Task InitializeAppAsync(bool enabled)
    {
        await InitializeWithAsync(builder =>
        {
            builder.UseSetting("Catalog:Ttac:Enabled", enabled ? "true" : "false");
            builder.UseSetting("Catalog:Ttac:DelayMs", "0");
            builder.UseSetting("Catalog:Ttac:RetryDelayMs", "0");
            builder.ConfigureTestServices(services => services.AddSingleton<ITtacCatalogSource>(_source));
        });
        await App.AddKeeperAsync("keeper-s");
        await App.AddStaffAsync("staff-s");
        Keeper = await LoggedInAsync("keeper-s", TestApp.StaffPassword);
    }

    private static Dictionary<string, object?> Item(string irc, string gtin, string brand, string persian) => new()
    {
        ["$id"] = "2", ["Irc"] = irc, ["GTIN"] = gtin, ["DrugGenericName"] = "TEST GENERIC", ["BrandName"] = brand,
        ["PersianBrandName"] = persian, ["ProducerCompanyName"] = "تولیدکننده‌ی آزمایشی", ["PackageCount"] = 30,
        ["ConsumerPrice"] = "1000", ["IsTemporaryIRC"] = false, ["ImageUrl"] = null
    };

    private static string Page(int total, params Dictionary<string, object?>[] items) => JsonSerializer.Serialize(new Dictionary<string, object?>
    {
        ["Data"] = new Dictionary<string, object?> { ["$id"] = "1", ["$values"] = items },
        ["RecordsTotal"] = total, ["RecordsFiltered"] = items.Length, ["IsSuccess"] = true, ["Result"] = 1, ["Message"] = ""
    });

    private async Task<CatalogStatus> StatusAsync() => (await Keeper.GetFromJsonAsync<CatalogStatus>(ApiRoutes.CatalogStatus))!;

    private async Task<CatalogStatus> SyncAndWaitAsync()
    {
        var response = await Keeper.PostAsync(ApiRoutes.CatalogSync, null);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        for (var i = 0; i < 200; i++)
        {
            var status = await StatusAsync();
            if (!status.SyncRunning) return status;
            await Task.Delay(50);
        }

        throw new TimeoutException("sync did not finish");
    }

    private async Task UploadCsvAsync(params string[] rows)
    {
        const string header = "Irc,GTIN,BrandName,PersianBrandName";
        var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(string.Join("\n", [header, .. rows])));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "file", "test-catalog.csv");
        Assert.Equal(HttpStatusCode.OK, (await Keeper.PostAsync(ApiRoutes.CatalogImport, content)).StatusCode);
    }

    [Fact]
    public async Task Sync_ReadsAllPagesOfAllLetters_AndReplacesList()
    {
        // A: دو صفحه (۲ از ۲)؛ B: یک ردیف با GTIN نامعتبر و یک IRC تکراری که دوباره درج نمی‌شود.
        _source.Pages[('A', 1)] = Page(2, Item("TEST-0001", "00000000000017", "TEST ALPHA", "داروی آزمایشی آلفا"));
        _source.Pages[('A', 2)] = Page(2, Item("TEST-0002", "00000000000024", "TEST ALPHA2", "داروی آزمایشی آلفا ۲"));
        _source.Pages[('B', 1)] = Page(3,
            Item("TEST-0003", "00000000000031", "TEST BETA", "داروی آزمایشی بتا"),
            Item("TEST-0004", "00000000000018", "BAD", "نامعتبر"),
            Item("TEST-0001", "00000000000017", "TEST ALPHA", "داروی آزمایشی آلفا"));

        var status = await SyncAndWaitAsync();

        Assert.Null(status.LastSyncError);
        Assert.Equal(3, status.Count);
        Assert.Equal(CatalogStore.TtacSourceName, status.LastFileName);
        Assert.Equal("keeper-s", status.LastImportedBy);
        Assert.True(status.SyncEnabled);
        Assert.DoesNotContain(_source.Requests, r => r.Letter == 'A' && r.Page == 3);
        Assert.Contains(_source.Requests, r => r.Letter == 'Z');

        var found = (await Keeper.GetFromJsonAsync<List<CatalogSuggestion>>(ApiRoutes.CatalogSearch("00000000000031")))!;
        Assert.Equal("داروی آزمایشی بتا", Assert.Single(found).Name);
    }

    [Fact]
    public async Task Sync_MuchSmallerList_KeepsPreviousList()
    {
        await UploadCsvAsync("TEST-0001,00000000000017,TEST A,آزمایشی ۱", "TEST-0002,00000000000024,TEST B,آزمایشی ۲",
            "TEST-0003,00000000000031,TEST C,آزمایشی ۳");
        _source.Pages[('A', 1)] = Page(1, Item("TEST-0009", "00000000000048", "TEST D", "آزمایشی ۴"));

        var status = await SyncAndWaitAsync();

        Assert.NotNull(status.LastSyncError);
        Assert.Equal(3, status.Count);
        Assert.Equal("test-catalog.csv", status.LastFileName);
    }

    [Fact]
    public async Task Sync_ChangedFormatOrNetworkFailure_KeepsPreviousList()
    {
        await UploadCsvAsync("TEST-0001,00000000000017,TEST A,آزمایشی ۱");

        _source.Pages[('C', 1)] = "{\"unexpected\":true}";
        var status = await SyncAndWaitAsync();
        Assert.NotNull(status.LastSyncError);
        Assert.Equal(1, status.Count);

        _source.Pages.Clear();
        _source.FailLetter = 'D';
        status = await SyncAndWaitAsync();
        Assert.NotNull(status.LastSyncError);
        Assert.Equal(1, status.Count);
        Assert.Equal(3, _source.Requests.Count(r => r.Letter == 'D'));
    }

    [Fact]
    public async Task Sync_RequiresDataImportPermission()
    {
        var staff = await LoggedInAsync("staff-s", TestApp.StaffPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync(ApiRoutes.CatalogSync, null)).StatusCode);
        Assert.Empty(_source.Requests);
    }

    [Fact]
    public async Task Sync_Disabled_Returns409_WithoutAnyRequest()
    {
        await App.DisposeAsync();
        await InitializeAppAsync(enabled: false);

        var response = await Keeper.PostAsync(ApiRoutes.CatalogSync, null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False((await StatusAsync()).SyncEnabled);
        Assert.Empty(_source.Requests);
    }

    private sealed class FakeTtacSource : ITtacCatalogSource
    {
        private static readonly string EmptyPage = "{\"Data\":{\"$id\":\"1\",\"$values\":[]},\"RecordsTotal\":0,\"IsSuccess\":true}";
        private readonly object _gate = new();
        private readonly List<(char Letter, int Page)> _requests = [];

        public Dictionary<(char, int), string> Pages { get; } = [];
        public char? FailLetter { get; set; }

        public IReadOnlyList<(char Letter, int Page)> Requests
        {
            get { lock (_gate) return _requests.ToList(); }
        }

        public Task<string> GetLetterPageAsync(char letter, int page, CancellationToken ct)
        {
            lock (_gate) _requests.Add((letter, page));
            if (letter == FailLetter) throw new HttpRequestException("test failure");
            return Task.FromResult(Pages.TryGetValue((letter, page), out var json) ? json : EmptyPage);
        }
    }
}
