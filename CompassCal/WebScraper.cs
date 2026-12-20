using Microsoft.Playwright;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CompassCal
{
    internal class WebScraper
    {
        private WebScraper() { }

        public static async Task<int> Initialize(string username, string password)
        {
            Console.WriteLine("Checking for shifts...");
            /*CookieContainer cookieContainer = new CookieContainer();
            using HttpClientHandler handler = new HttpClientHandler
            {
                CookieContainer = cookieContainer,
                UseCookies = true
            };
            using HttpClient client = new HttpClient(handler);
            var formData = new Dictionary<string, string>
            {
                { "successRedirectAction", "mobileEmpStartupPage" },
                {"portalUIType",    "2"},
                {"fromPage",    ""},
                {"portal",  "EMPLOYEE"},
                {"username",    username},
                {"password",   password},
                {"viewportWidth",   "1883"},
            };
            using var content = new FormUrlEncodedContent(formData);
            HttpResponseMessage response = await client.PostAsync("https://compassmobile.dollartree.com/pwm/action/employeeLogin", content);
            if (response.IsSuccessStatusCode)
            {
                response = await client.GetAsync("https://compassmobile.dollartree.com/pwm/action/mobileShowShiftList");
                var shifts = response.Content.ReadAsStringAsync();
                response = await client.GetAsync("https://compassmobile.dollartree.com/pwm/action/mobileLogout");
            }
            return 0;*/

            EnsurePlaywrightPermissions();

            // Downloads Chromium into the user's local OS cache if missing (instant no-op on subsequent runs)
            var exitCode = Microsoft.Playwright.Program.Main(["install", "chromium"]);
            if (exitCode != 0)
            {
                Console.Error.WriteLine($"Playwright browser install failed with exit code {exitCode}");
                return exitCode;
            }

            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.LaunchAsync(new()
            {
                Headless = true,
            });

            var page = await browser.NewPageAsync();

            await page.GotoAsync("https://compassmobile.dollartree.com");
            await page.Locator("input:is([name='username' i], [placeholder='Username' i], #idUNField)").FillAsync(username);
            await page.Locator("input:is([name='password' i], [placeholder='Password' i], #idPWField)").FillAsync(password);
            await page.GetByRole(AriaRole.Button, new() { Name = "Login" }).ClickAsync();
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await page.GotoAsync("https://compassmobile.dollartree.com/pwm/action/mobileShowShiftList");

            var allUrls = new List<string>();
            var nextButton = page.GetByRole(AriaRole.Button, new() { Name = "Next" });

            while (true)
            {
                string[] shifturls = await page.Locator("table a").EvaluateAllAsync<string[]>("links => links.map(a => a.href)");
                allUrls.AddRange(shifturls);
                if (await nextButton.CountAsync() == 0 || await nextButton.IsDisabledAsync())
                {
                    break;
                }

                await nextButton.ClickAsync();
                await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            }

            foreach (var url in allUrls)
            {
                Console.WriteLine(url);
                var id = Regex.Match(url, @"\d+").Value;

                var formData = page.APIRequest.CreateFormData();
                formData.Set("shiftID", id);
                formData.Set("viewportWidth", "1883");
                var response = await page.APIRequest.PostAsync(
                    "https://compassmobile.dollartree.com/pwm/action/mobileShowShiftDetail",
                    new()
                    {
                        Form = formData,
                        IgnoreHTTPSErrors = true
                    }
                );

                var html = await response.TextAsync();
                Console.WriteLine(html);
                //TODO
            }
            Console.WriteLine(await page.TitleAsync());

            await page.GotoAsync("https://compassmobile.dollartree.com/pwm/action/mobileLogout");
            return 0;
        }

        static void EnsurePlaywrightPermissions()
        {
            if (OperatingSystem.IsWindows())
                return;

            var nodeDir = Path.Combine(AppContext.BaseDirectory, ".playwright", "node");
            if (!Directory.Exists(nodeDir))
                return;

            foreach (var file in Directory.EnumerateFiles(nodeDir, "node", SearchOption.AllDirectories))
            {
                var mode = File.GetUnixFileMode(file);
                File.SetUnixFileMode(
                    file,
                    mode | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute
                );
            }
        }
    }
}
