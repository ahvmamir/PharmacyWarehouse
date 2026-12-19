using System.Diagnostics;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using PharmacyWarehouse.Api.Data;
using PharmacyWarehouse.Domain.Auth;

namespace PharmacyWarehouse.Api.Tests;

public sealed class BrowserSmokeTests
{
    [BrowserFact]
    public async Task StaffCanOpenProductsFromStockIoOnDesktopAndPhone()
    {
        await using var app = await CreateBrowserAppAsync();
        await app.AddStaffAsync("TEST-browser-staff");
        await using var browser = await EdgeSession.StartAsync();

        await browser.SetViewportAsync(1200, 850);
        await browser.LoginAsync(app.BrowserAddress, "TEST-browser-staff");
        await browser.WaitAsync("location.pathname === '/stock-io'", "staff landing page");
        await browser.ClickAsync(".topbar-sidebar-desktop");
        await browser.WaitAsync("document.querySelector('.sidebar').classList.contains('collapsed')", "desktop sidebar collapses");
        await browser.ClickAsync(".topbar-sidebar-desktop");
        await browser.ClickAsync(".sidebar a[href=products]");
        await browser.WaitAsync("location.pathname === '/products' && document.querySelector('main h1')?.textContent.trim() === 'اقلام'",
            "product list after clicking the sidebar");
        await browser.ClickAsync(".warehouse-back");
        await browser.WaitAsync("location.pathname === '/stock-io'", "toolbar back returns to the landing page");
        await browser.ClickAsync(".sidebar a[href=products]");
        await browser.WaitAsync("location.pathname === '/products'", "product list opens again");

        await browser.SetViewportAsync(390, 844);
        await browser.WaitAsync("""
            getComputedStyle(document.querySelector('.sidebar')).visibility === 'hidden'
                && document.querySelector('.main-area').clientWidth === document.querySelector('.app-shell').clientWidth
            """, "full-width phone layout with closed menu");
        await browser.ClickAsync(".topbar-menu");
        await browser.ClickAsync(".sidebar a[href=stock-io]");
        await browser.WaitAsync("""
            location.pathname === '/stock-io'
                && getComputedStyle(document.querySelector('.sidebar')).visibility === 'hidden'
            """, "phone drawer closes after picking a destination");
        await browser.ClickAsync(".topbar-menu");
        await browser.ClickAsync(".topbar-sidebar-desktop");
        await browser.WaitAsync("document.querySelector('.sidebar').classList.contains('collapsed')", "desktop sidebar collapses");
        await browser.ClickAsync(".topbar-sidebar-desktop");
        await browser.ClickAsync(".sidebar a[href=products]");
        await browser.WaitAsync("location.pathname === '/products' && document.querySelector('main h1')?.textContent.trim() === 'اقلام'",
            "product list after clicking the phone drawer");
    }

    [BrowserFact]
    public async Task StaffWithOnlyDailyPermissionsCanUseBothTabsWithoutSeeingProducts()
    {
        await using var app = await CreateBrowserAppAsync();
        var staff = await app.AddStaffAsync("TEST-browser-daily");
        using (var scope = app.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var trackedStaff = await users.FindByIdAsync(staff.Id.ToString());
            Assert.NotNull(trackedStaff);
            var result = await users.AddClaimAsync(trackedStaff, new Claim(Permissions.UserDenyClaimType, Permissions.StockView));
            Assert.True(result.Succeeded);
        }

        await using var browser = await EdgeSession.StartAsync();
        await browser.SetViewportAsync(1200, 850);
        await browser.LoginAsync(app.BrowserAddress, "TEST-browser-daily");
        await browser.WaitAsync("location.pathname === '/stock-io' && document.querySelectorAll('[role=tab]').length === 3",
            "withdrawal, receipt and history tabs");
        Assert.True(await browser.EvaluateAsync<bool>("!document.querySelector('.sidebar a[href=products]')"));
        await browser.ClickTabAsync("ورود");
        await browser.WaitAsync("document.querySelector('[aria-selected=true]')?.textContent.trim() === 'ورود'",
            "receipt tab opens");
        await browser.ClickTabAsync("برداشت");
        await browser.WaitAsync("document.querySelector('[aria-selected=true]')?.textContent.trim() === 'برداشت'",
            "withdrawal tab opens");

        await browser.NavigateAsync(new Uri(app.BrowserAddress, "products"));
        await browser.WaitAsync("document.querySelector('main h2')?.textContent.includes('اجازه') === true",
            "direct product URL is denied");
    }

    [BrowserFact]
    public async Task AdministratorCanFindDailyPermissionsAndUseThePhoneDatePicker()
    {
        await using var app = await CreateBrowserAppAsync();
        await app.AddAdminAsync("TEST-browser-admin");
        await using var browser = await EdgeSession.StartAsync();
        await browser.SetViewportAsync(390, 844);
        await browser.LoginAsync(app.BrowserAddress, "TEST-browser-admin", TestApp.AdminPassword);

        await browser.WaitAsync("location.pathname === '/stock-io' && document.querySelector('.sidebar a[href=products]') !== null",
            "administrator starts on stock entry and withdrawal");
        await browser.ClickAsync(".topbar-menu");
        await browser.ClickAsync(".warehouse-settings-trigger");
        await browser.WaitAsync("document.querySelector('.warehouse-settings')?.open === true", "settings opens as a dialog");
        await browser.ClickAsync(".warehouse-settings-nav button:nth-child(2)");
        await browser.ClickAsync(".warehouse-settings-list a[href='admin/roles']");
        await browser.WaitAsync("location.pathname === '/admin/roles'", "roles opens inside settings");
        await browser.ClickAsync(".role-card-footer button");
        await browser.WaitAsync("""
            (() => {
                const group = [...document.querySelectorAll('.role-permission-group')].find(x => x.querySelector('summary strong').textContent === 'کار روزانه');
                return group?.open && [...group.querySelectorAll('.role-permission strong')].map(x => x.textContent).join('/') === 'ثبت برداشت/ثبت ورود ساده';
            })()
            """, "both daily permissions share a visible group");
        await browser.ClickAsync(".role-editor-footer button[type=button]");
        await browser.ClickAsync(".warehouse-settings-heading button[title=بازگشت]");
        await browser.WaitAsync("location.pathname === '/settings'", "roles back button returns to its settings group");
        await browser.ClickAsync(".warehouse-settings-close");
        await browser.WaitAsync("location.pathname === '/stock-io' && !document.querySelector('.warehouse-settings')",
            "closing settings returns to the original page");

        await browser.NavigateAsync(new Uri(app.BrowserAddress, "products?tab=receive"));
        await browser.ClickAsync(".receive-search ~ .mt-2 button");
        await browser.WaitAsync("""
            (() => {
                const row = document.querySelector('.modal-emu .expiry-date-parts');
                if (!row) return false;
                const [day, month, year] = [...row.querySelectorAll('select')].map(el => el.getBoundingClientRect());
                return getComputedStyle(row).display === 'grid' && day.top === month.top && year.top === month.top
                    && day.right < month.left && month.right < year.left && year.right <= innerWidth;
            })()
            """, "the actual phone date picker shows all three controls in one row");
        Assert.True(await browser.EvaluateAsync<bool>("""
            [...document.querySelectorAll('.modal-emu .expiry-date-parts select option')]
                .some(option => option.textContent.includes('۶') && option.textContent.includes('شهریور'))
            """));
    }

    private static Task<TestApp> CreateBrowserAppAsync() => TestApp.CreateAsync(builder =>
    {
        // Use the same-origin client configuration while serving real Blazor build assets.
        builder.UseEnvironment("BrowserTests");
        builder.UseStaticWebAssets();
        builder.UseSetting("Catalog:Ttac:Enabled", "false");
        builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, SameOriginClientConfiguration>());
    }, useKestrel: true);

    private sealed class SameOriginClientConfiguration : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, runNext) =>
            {
                if (context.Request.Path is { Value: "/appsettings.Development.json" or "/appsettings.BrowserTests.json" })
                {
                    await context.Response.WriteAsJsonAsync(new { ApiBaseUrl = "" });
                    return;
                }

                await runNext(context);
            });
            next(app);
        };
    }

    private sealed class BrowserFactAttribute : FactAttribute
    {
        public BrowserFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WAREHOUSE_TEST_EDGE")))
                Skip = "Run scripts/run-browser-tests.ps1 to enable the Edge tests.";
        }
    }

    private sealed class EdgeSession : IAsyncDisposable
    {
        private readonly string _profile = Path.Combine(Path.GetTempPath(), $"warehouse-edge-test-{Guid.NewGuid():N}");
        private readonly ClientWebSocket _socket = new();
        private Process? _process;
        private int _command;

        public static async Task<EdgeSession> StartAsync()
        {
            var session = new EdgeSession();
            try
            {
                await session.ConnectAsync();
                return session;
            }
            catch
            {
                await session.DisposeAsync();
                throw;
            }
        }

        private async Task ConnectAsync()
        {
            Directory.CreateDirectory(_profile);
            var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("WAREHOUSE_TEST_EDGE")!)
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var arg in new[]
            {
                "--headless=new", "--disable-gpu", "--disable-background-networking", "--no-first-run", "--remote-debugging-port=0",
                "--remote-debugging-address=127.0.0.1", $"--user-data-dir={_profile}", "about:blank"
            })
                start.ArgumentList.Add(arg);
            _process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Edge.");

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var portFile = Path.Combine(_profile, "DevToolsActivePort");
            while (!File.Exists(portFile))
            {
                if (_process.HasExited) throw new InvalidOperationException($"Edge exited with code {_process.ExitCode}.");
                await Task.Delay(100, timeout.Token);
            }

            var port = (await File.ReadAllLinesAsync(portFile, timeout.Token))[0];
            using var http = new HttpClient();
            using var targets = JsonDocument.Parse(await http.GetStringAsync($"http://127.0.0.1:{port}/json/list", timeout.Token));
            var page = targets.RootElement.EnumerateArray().First(target => target.GetProperty("type").GetString() == "page");
            await _socket.ConnectAsync(new Uri(page.GetProperty("webSocketDebuggerUrl").GetString()!), timeout.Token);
        }

        public async Task LoginAsync(Uri address, string username, string password = TestApp.StaffPassword)
        {
            await NavigateAsync(new Uri(address, "login"));
            await WaitAsync("document.querySelector('#username')?.id === 'username'", "Blazor sign-in form");
            var user = JsonSerializer.Serialize(username);
            var passwordValue = JsonSerializer.Serialize(password);
            await EvaluateAsync<bool>($$"""
                (() => {
                    for (const [id, value] of [['username', {{user}}], ['password', {{passwordValue}}]]) {
                        const input = document.getElementById(id);
                        input.value = value;
                        input.dispatchEvent(new Event('input', { bubbles: true }));
                    }
                    document.querySelector('form').requestSubmit();
                    return true;
                })()
                """);
        }

        public Task SetViewportAsync(int width, int height) =>
            SendAsync("Emulation.setDeviceMetricsOverride", new { width, height, deviceScaleFactor = 1, mobile = false });

        public Task NavigateAsync(Uri address) => SendAsync("Page.navigate", new { url = address.AbsoluteUri });

        public async Task ClickAsync(string selector)
        {
            var query = JsonSerializer.Serialize(selector);
            await WaitAsync($"document.querySelector({query})?.getClientRects().length > 0", selector);
            await EvaluateAsync<bool>($"(() => {{ document.querySelector({query}).click(); return true; }})()");
        }

        public Task<bool> ClickTabAsync(string label) => EvaluateAsync<bool>(
            $"(() => {{ [...document.querySelectorAll('[role=tab]')].find(tab => tab.textContent.trim() === {JsonSerializer.Serialize(label)}).click(); return true; }})()");

        public async Task WaitAsync(string expression, string description)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try
            {
                while (!await EvaluateAsync<bool>($"Boolean({expression})", timeout.Token))
                    await Task.Delay(100, timeout.Token);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                var state = await EvaluateAsync<string>(
                    "location.pathname + ' · ' + [...document.querySelectorAll('main h1, main h2, .auth-card h1, .form-alert')].map(e => e.textContent.trim()).slice(0, 4).join(' / ') + ' · ' + performance.getEntriesByType('resource').filter(e => new URL(e.name).pathname.startsWith('/api/') || new URL(e.name).pathname.startsWith('/appsettings')).map(e => e.name + ' (' + e.responseStatus + ')').slice(-8).join(', ')");
                throw new TimeoutException($"Timed out waiting for {description}. Browser state: {state}");
            }
        }

        public async Task<T> EvaluateAsync<T>(string expression, CancellationToken ct = default)
        {
            var result = await SendAsync("Runtime.evaluate", new { expression, returnByValue = true }, ct);
            if (result.TryGetProperty("exceptionDetails", out var error))
                throw new InvalidOperationException(error.GetProperty("text").GetString());
            return result.GetProperty("result").GetProperty("value").Deserialize<T>()!;
        }

        private async Task<JsonElement> SendAsync(string method, object parameters, CancellationToken ct = default)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(10));
            var id = ++_command;
            var command = JsonSerializer.SerializeToUtf8Bytes(new { id, method, @params = parameters });
            await _socket.SendAsync(command.AsMemory(), WebSocketMessageType.Text, true, deadline.Token);
            using var message = new MemoryStream();
            var buffer = new byte[8192];

            while (true)
            {
                message.SetLength(0);
                ValueWebSocketReceiveResult chunk;
                do
                {
                    chunk = await _socket.ReceiveAsync(buffer.AsMemory(), deadline.Token);
                    if (chunk.MessageType == WebSocketMessageType.Close)
                        throw new InvalidOperationException("Edge closed the debugging connection.");
                    message.Write(buffer, 0, chunk.Count);
                } while (!chunk.EndOfMessage);

                using var response = JsonDocument.Parse(message.ToArray());
                var root = response.RootElement;
                if (!root.TryGetProperty("id", out var reply) || reply.GetInt32() != id) continue;
                if (root.TryGetProperty("error", out var error))
                    throw new InvalidOperationException($"{method}: {error.GetProperty("message").GetString()}");
                return root.GetProperty("result").Clone();
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_process is { HasExited: false } && _socket.State == WebSocketState.Open)
            {
                try
                {
                    using var closeTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    await SendAsync("Browser.close", new { }, closeTimeout.Token);
                }
                catch (Exception e) when (e is WebSocketException or InvalidOperationException or OperationCanceledException)
                {
                    // Closing the browser can end its debugging connection before the reply arrives.
                }
            }

            _socket.Dispose();
            if (_process is not null)
            {
                using var exitTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try
                {
                    await _process.WaitForExitAsync(exitTimeout.Token);
                }
                catch (OperationCanceledException)
                {
                    if (!_process.HasExited) _process.Kill(entireProcessTree: true);
                    await _process.WaitForExitAsync();
                }
                _process.Dispose();
            }

            for (var attempt = 0; attempt < 5 && Directory.Exists(_profile); attempt++)
            {
                try
                {
                    Directory.Delete(_profile, recursive: true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    if (attempt == 4)
                        Console.Error.WriteLine("Edge still holds files in the temporary browser profile.");
                    else
                        await Task.Delay(250);
                }
            }
        }
    }
}
