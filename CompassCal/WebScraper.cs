using Microsoft.Playwright;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CompassCal
{
    public readonly record struct TimeWindow(TimeOnly Start, TimeOnly? End);
    internal class WebScraper
    {
        private WebScraper() { }

        private static readonly Regex dateRegex = new(@"\d+/\d+");
        private static readonly Regex addressRegex = new(@"\b[A-Z]{2} \d{3,}");
        private static readonly Regex phoneRegex = new(@"(?<!\w)(?:\+?1[ .-]{0,3})?\(?\d{3}\)?[ .-]{0,3}\d{3}[ .-]{0,3}\d{4}\b");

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

            const int MAX_WEEKS_TO_CHECK = 3;//make sure this is less than however many week it is to a leap day
            for (int i = 0; i < MAX_WEEKS_TO_CHECK; ++i)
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
                try
                {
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
                    await page.SetContentAsync(html);
                    var rows = page.Locator("tr");
                    DateOnly date = default;
                    TimeWindow TimeWindow = default;
                    var rowCellRowsArray = await rows.EvaluateAllAsync<string[][]>(@"
                        trElements => trElements.map(tr => {
                            const cells = Array.from(tr.querySelectorAll('td, th'));
                            return cells.map(cell => cell.textContent?.trim() ?? '');
                        })
                    ");
                    foreach (var rowCells in rowCellRowsArray)
                    {
                        if (rowCells.Length < 2)
                        {
                            continue;
                        }
                        var dateMatch = dateRegex.Match(rowCells[0]);
                        if (dateMatch.Success)
                        {
                            date = ParseUpcomingDate(dateMatch.Value);
                            TimeWindow = ParseTimeWindow(rowCells[1]);
                        }
                        else if (rowCells[0].Equals("Actual", StringComparison.InvariantCultureIgnoreCase))
                        {
                            var ActualTime = ParseTimeWindow(rowCells[1]);
                        }
                        else
                        {
                            //TODO get tasks?
                        }
                    }
                    var address = await page.GetByText(addressRegex).First.InnerTextAsync();
                    var phone = await page.GetByText(phoneRegex).First.InnerTextAsync();
                    Console.WriteLine(date);

                    //TODO structure this stuff
                }
                catch (Exception e)
                {
                    Console.Error.WriteLine(e);
                }
            }
            Console.WriteLine(await page.TitleAsync());

            await page.GotoAsync("https://compassmobile.dollartree.com/pwm/action/mobileLogout");
            return 0;
        }
        public static DateOnly ParseUpcomingDate(string monthDayInput)
        {
            DateOnly today = DateOnly.FromDateTime(DateTime.Today);

            DateOnly startOfWeek = today.AddDays(-(int)today.DayOfWeek);

            // "M/d" safely handles both "1/5" and "01/05"
            DateOnly parsed = DateOnly.ParseExact(monthDayInput, "M/d", CultureInfo.InvariantCulture);
            DateOnly result = new(startOfWeek.Year, parsed.Month, parsed.Day);

            if (result < startOfWeek)
            {
                result = result.AddYears(1);
            }

            return result;
        }
        public static TimeWindow ParseTimeWindow(string input)
        {
            return input.Split('-', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) switch
            {
                [var start] => new(TimeOnly.Parse(start, CultureInfo.InvariantCulture), null),
                [var start, var end] => new(TimeOnly.Parse(start, CultureInfo.InvariantCulture), TimeOnly.Parse(end, CultureInfo.InvariantCulture)),
                _ => throw new FormatException($"Invalid time window: '{input}'")
            };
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
