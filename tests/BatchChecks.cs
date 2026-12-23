using SvgPdfGenerator;
using SkiaSharp;

static class BatchChecks
{
    public static void Run()
    {
        var files = new List<string>();
        string Temp(string content)
        {
            string path = Path.GetTempFileName();
            files.Add(path);
            File.WriteAllText(path, content);
            return path;
        }
        void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        try
        {
            string Svg(string color) => $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><rect width=\"10\" height=\"10\" fill=\"{color}\"/></svg>";
            string red = Temp(Svg("red")), blue = Temp(Svg("blue")), green = Temp(Svg("lime"));
            var config = new CardConfiguration
            {
                Name = "Combined", MeinspielCardCount = 4,
                CardSets = [
                    new() { Name = "First", Data = Temp("name,count\nA,2\nSkipped,0\n"), Template = red, Backcard = blue, Titlecard = green },
                    new() { Name = "Second", Data = Temp("name;copies\nB;1\n"), CountField = "copies", Template = blue, Backcard = red }
                ]
            };
            var batch = CardBatch.Prepare(config, false, true);
            Check(batch.Cards.Count == 3 && batch.MeinspielCards.Count == 4, "Copies and title count");
            Check(batch.MeinspielCards.Select(r => r["name"]).SequenceEqual(new[] { "Titelkarte", "A", "A", "B" }), "Combined order");
            var withoutTitles = CardBatch.Prepare(config, false, true, includeTitlecards: false);
            Check(withoutTitles.MeinspielCards.Select(r => r["name"]).SequenceEqual(new[] { "A", "A", "B" }), "Optional title cards excluded from order");
            SKColor Color(byte[] png) { using var bitmap = SKBitmap.Decode(png); return bitmap.GetPixel(5, 5); }
            string landscape = Temp("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"20\" height=\"10\"><rect width=\"10\" height=\"10\" fill=\"red\"/><rect x=\"10\" width=\"10\" height=\"10\" fill=\"blue\"/></svg>");
            string portrait = Temp("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"20\"><rect width=\"10\" height=\"10\" fill=\"lime\"/><rect y=\"10\" width=\"10\" height=\"10\" fill=\"blue\"/></svg>");
            var portraitBatch = CardBatch.Prepare(new CardConfiguration
            {
                Data = config.CardSets[0].Data, Template = landscape, Backcard = portrait, PrintPortrait = true
            }, false, true);
            Check(portraitBatch.CardSizePt == (7.5, 15), "Landscape front and portrait back share portrait print dimensions");
            using (var front = SKBitmap.Decode(portraitBatch.RenderFront(portraitBatch.Cards[0], 10, 20)))
            using (var back = SKBitmap.Decode(portraitBatch.RenderBack(portraitBatch.Cards[0], 10, 20)))
                Check(front.GetPixel(5, 5) == SKColors.Red && front.GetPixel(5, 15) == SKColors.Blue
                    && back.GetPixel(5, 5) == SKColors.Lime && back.GetPixel(5, 15) == SKColors.Blue, "Rotate landscape sides clockwise and preserve portrait sides");
            Check(Color(batch.RenderFront(batch.MeinspielCards[0], 10, 10)) == SKColors.Lime, "Title renderer");
            Check(Color(batch.RenderFront(batch.Cards[0], 10, 10)) == SKColors.Red, "First front");
            Check(Color(batch.RenderBack(batch.Cards[0], 10, 10)) == SKColors.Blue, "First back");
            Check(Color(batch.RenderFront(batch.Cards[2], 10, 10)) == SKColors.Blue, "Second front");
            Check(Color(batch.RenderBack(batch.Cards[2], 10, 10)) == SKColors.Red, "Second back");
            string sharedTemplate = Temp(Svg("red").Replace("<rect ", "<rect data-field=\"tint\" "));
            var independent = new CardConfiguration
            {
                CardSets = [
                    new() { Data = config.CardSets[1].Data, Template = sharedTemplate, Backcard = red,
                        Fields = new() { ["tint"] = new() { Type = "fill", DefaultValue = "blue" } } },
                    new() { Data = config.CardSets[1].Data, Template = sharedTemplate, Backcard = red,
                        Fields = new() { ["tint"] = new() { Type = "fill", DefaultValue = "lime" } } }
                ]
            };
            var independentBatch = CardBatch.Prepare(independent, false, false);
            Check(Color(independentBatch.RenderFront(independentBatch.Cards[0], 10, 10)) == SKColors.Blue
                && Color(independentBatch.RenderFront(independentBatch.Cards[1], 10, 10)) == SKColors.Lime,
                "Field definitions must remain independent per set with the same template");
            foreach (int? expected in new int?[] { 3, 5, 0 })
            {
                config.MeinspielCardCount = expected;
                bool rejected = false;
                try { CardBatch.Prepare(config, false, true); }
                catch (InvalidOperationException) { rejected = true; }
                Check(rejected, $"Invalid target {expected} accepted");
            }
            config.MeinspielCardCount = null;
            Check(CardBatch.Prepare(config, false, true).MeinspielCards.Count == 4, "Combined sets work without a fixed count");
            Check(MeinspielOrderPlanner.Plan(0).Count == 0, "Empty order");
            Check(MeinspielOrderPlanner.Plan(24).SequenceEqual(new[] { 33 }), "24 cards fit in 33");
            Check(MeinspielOrderPlanner.Plan(110).SequenceEqual(new[] { 110 }), "110 cards fit exactly in 110");
            Check(MeinspielOrderPlanner.Plan(111).SequenceEqual(new[] { 56, 56 }), "111 cards require two orders");
            Check(MeinspielOrderPlanner.Plan(112).SequenceEqual(new[] { 56, 56 }), "Exact fit with two 56-card orders");
            Check(MeinspielOrderPlanner.Plan(143).SequenceEqual(new[] { 110, 33 }), "Mixed order capacities");
            Check(MeinspielOrderPlanner.Plan(144).SequenceEqual(new[] { 110, 56 }), "144 cards exceed 110 plus 33");
            Check(MeinspielOrderPlanner.Plan(122).SequenceEqual(new[] { 110, 33 }), "Fewer orders preferred over an exact fit");
            Check(MeinspielOrderPlanner.Plan(299).SequenceEqual(new[] { 110, 110, 110 }), "Three large orders");
            var groups = CardBatch.GroupBySize([batch, independentBatch]);
            Check(groups.Count == 1 && groups[0].MeinspielCards.Count == 6, "Same-size batches combined");
            Check(Color(groups[0].RenderFront(groups[0].MeinspielCards[4], 10, 10)) == SKColors.Blue, "Grouped renderer");
            var orderCards = groups[0].MeinspielCards.ToList();
            groups[0].PadWithBlankCards(orderCards, 33);
            Check(orderCards.Count == 33 && Color(groups[0].RenderFront(orderCards[32], 10, 10)) == SKColors.White
                && Color(groups[0].RenderBack(orderCards[32], 10, 10)) == SKColors.White, "Blank order padding");
            config.MeinspielCardCount = 99;
            Check(CardBatch.Prepare(config, false, false).Cards.Count == 3, "A4 should not require MeinSpiel target equality");
            Check(CardBatch.Prepare(config.CardSets[0], false, true).MeinspielCards.Count == 3, "Legacy single set");
            config.MeinspielCardCount = 4;
            string pdfPath = Temp("");
            var options = new SvgPdfGenerator.Models.PdfLayoutOptions { CardWidthPt = 10, CardHeightPt = 10, PageWidthPt = 10, PageHeightPt = 10, MarginPt = 0, GapXPt = 0, GapYPt = 0, RenderDpi = 72 };
            new PdfLayoutWriter().WriteCards(pdfPath, batch.MeinspielCards, batch.RenderFront, options);
            string pdf = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(pdfPath));
            Check(System.Text.RegularExpressions.Regex.Matches(pdf, @"/Type\s*/Page\b").Count == 4, "Combined PDF page count");
            // Run the real CLI with a valid first job and invalid second job: neither may write a PDF.
            string work = Path.Combine(Path.GetTempPath(), "card-batch-check-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(work, "data"));
            string configurationPath = Path.Combine(work, "data", "card_configuration.json");
            try
            {
                config.Output = "invalid";
                config.MeinspielCardCount = 5;
                var single = config.CardSets[0];
                single.Output = "valid";
                var disabled = new CardConfiguration { Name = "Disabled", UseInMeinspiel = false };
                File.WriteAllText(configurationPath, System.Text.Json.JsonSerializer.Serialize(new { configurations = new[] { disabled, single, config } }));
                var start = new System.Diagnostics.ProcessStartInfo("dotnet")
                {
                    WorkingDirectory = work, RedirectStandardInput = true,
                    RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true
                };
                start.ArgumentList.Add("exec");
                start.ArgumentList.Add("--runtimeconfig");
                start.ArgumentList.Add(Path.ChangeExtension(typeof(BatchChecks).Assembly.Location, ".runtimeconfig.json"));
                start.ArgumentList.Add(typeof(CardBatch).Assembly.Location);
                using var process = System.Diagnostics.Process.Start(start)!;
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                process.StandardInput.WriteLine("2");
                process.StandardInput.WriteLine("n");
                process.StandardInput.Close();
                if (!process.WaitForExit(20000)) { process.Kill(true); throw new Exception("CLI preflight timed out"); }
                Check(process.ExitCode == 1 && stderr.Result.Contains("erwartet 5,") && stderr.Result.Contains("First: 3, Second: 1"), "CLI count error: " + stderr.Result + stdout.Result);
                Check(!Directory.Exists(Path.Combine(work, "output")), "CLI wrote output before validating all jobs");
            }
            finally
            {
                File.Delete(configurationPath);
                Directory.Delete(Path.Combine(work, "data"));
                Directory.Delete(work);
            }
            config.MeinspielCardCount = 4;
            File.WriteAllText(config.CardSets[1].Data, "name;copies\nB;-1\n");
            bool negativeRejected = false;
            try { CardBatch.Prepare(config, false, true); }
            catch (InvalidOperationException) { negativeRejected = true; }
            Check(negativeRejected, "Negative copies accepted");
            Console.WriteLine("All batch checks passed.");
        }
        finally { foreach (string file in files) File.Delete(file); }
    }
}
