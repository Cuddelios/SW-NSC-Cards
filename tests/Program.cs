using SvgPdfGenerator;
using System.Xml.Linq;
using System.Text.Json;

string template = Path.GetTempFileName();
try
{
    File.WriteAllText(template, """
    <svg xmlns="http://www.w3.org/2000/svg">
      <text data-field="abilities" x="0"/>
      <g data-field="icons"><g data-field="d8"><path d="M0 0"/></g></g>
      <text data-field="notes" x="0"/>
      <g data-field="shown"><path/></g>
      <rect data-field="color" fill="black"/>
      <text data-field="alias"/>
    </svg>
    """);
    var rules = FieldConfiguration.Merge(new(), new()
    {
        ["abilities"] = new() { Source = "custom", Type = "skillLabels", LineHeight = 9 },
        ["icons"] = new() { Source = "custom", Type = "skillDice", LineHeightFrom = "abilities" },
        ["notes"] = new() { Type = "text", WrapLength = 5, OffsetAfter = ["abilities"], OffsetY = 1 },
        ["shown"] = new() { Type = "visibility", ValueMap = new() { ["ja"] = "true" } },
        ["color"] = new() { Type = "fill", DefaultValue = "#abcdef" },
        ["alias"] = new() { Aliases = ["legacy"], Type = "text" }
    });
    var renderer = new SvgCardRenderer(template, fields: rules);
    var svg = XDocument.Parse(renderer.BuildFilledSvg(new Dictionary<string, string>
    {
        ["custom"] = "First d8, Second d8", ["notes"] = "hello world",
        ["shown"] = "ja", ["legacy"] = "works"
    }));
    XElement Field(string name) => svg.Descendants().First(e => (string?)e.Attribute("data-field") == name);
    void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    Check(Field("abilities").Value == "FirstSecond", "Skill labels");
    Check(Field("abilities").Elements().Last().Attribute("dy")?.Value == "9px", "Configured line height");
    Check(Field("icons").Elements().Count() == 2, "Dice icons");
    Check(Field("notes").Attribute("transform")?.Value == "translate(0 10)", "Dependent offset");
    Check(Field("notes").Elements().Count() == 2, "Wrapping");
    Check(Field("shown").Attribute("display") == null, "Mapped visibility");
    Check(Field("color").Attribute("fill")?.Value == "#abcdef", "Default fill");
    Check(Field("alias").Value == "works", "Alias");
    foreach (var invalid in new[] { new FieldConfiguration { Type = "typo" }, new FieldConfiguration { WrapLength = 0 }, new FieldConfiguration { OffsetAfter = ["missing"] } })
    {
        bool rejected = false;
        try { FieldConfiguration.Merge(new(), new() { ["bad"] = invalid }); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "Invalid configuration was accepted");
    }
    using var json = JsonDocument.Parse(File.ReadAllText("data/card_configuration.json"));
    var batches = new List<CardBatch>();
    foreach (var deck in json.RootElement.GetProperty("configurations").EnumerateArray())
    {
        var configuration = JsonSerializer.Deserialize<CardConfiguration>(deck,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var batch = CardBatch.Prepare(configuration, true, true);
        batches.Add(batch);
        if (configuration.FillerGroups != null)
        {
            Check(batch.IsFiller && batch.Cards.Count == configuration.FillerGroups.Count / 2
                && batch.MeinspielCards.Count == 0, "Filler cards excluded from regular order counts");
            string path = Path.Combine("templates", configuration.Template);
            foreach (string name in configuration.FillerGroups)
            {
                var variant = new SvgCardRenderer(path, variantGroups: configuration.FillerGroups, visibleVariant: name);
                var variantSvg = XDocument.Parse(variant.BuildFilledSvg(new Dictionary<string, string>()));
                foreach (string candidate in configuration.FillerGroups)
                {
                    var element = variantSvg.Descendants().Single(e => e.Name.LocalName == "g"
                        && ((string?)e.Attribute("data-field") ?? (string?)e.Attribute("id")) == candidate);
                    Check(((string?)element.Attribute("display") != "none") == (candidate == name), "Exactly one action motif visible");
                    if (candidate == name)
                        Check((string?)element.Parent!.Attribute("display") != "none", "Active motif background visible");
                }
            }
            if (configuration.Template == "action_template.svg")
                foreach (var row in batch.Cards)
                    Check(!batch.RenderFront(row, 130, 194).SequenceEqual(batch.RenderBack(row, 130, 194)), "Different action motifs on both sides");
            if (configuration.Template == "Card_Blank_Large.svg")
                Check(Math.Abs(batch.CardSizePt.Width * 25.4 / 72 - 126) < .001
                    && Math.Abs(batch.CardSizePt.Height * 25.4 / 72 - 76) < .001,
                    "Large filler template has the character-card dimensions");
            continue;
        }
        if (configuration.CardSets != null) continue;
        var cardRenderer = new SvgCardRenderer(Path.Combine("templates", deck.GetProperty("template").GetString()!), fields: configuration.Fields);
        string csvPath = Path.Combine("data", deck.GetProperty("data").GetString()!);
        string header = File.ReadLines(csvPath).First();
        var rows = new CsvReaderService().Read(csvPath, header.Count(c => c == ';') > header.Count(c => c == ',') ? ';' : ',');
        if (configuration.Backcard == "npc_card_back_sprades.svg")
        {
            var backRenderer = new SvgCardRenderer(Path.Combine("templates", configuration.Backcard), fields: configuration.Fields);
            foreach (var row in rows)
            {
                string mobType = row["mob_type"].Trim();
                var backSvg = XDocument.Parse(backRenderer.BuildFilledSvg(row));
                var mobGroup = backSvg.Descendants().Single(e => (string?)e.Attribute("data-field") == "mob_type");
                var visibleMotifs = mobGroup.Elements()
                    .Where(e => e.Attribute("data-field") != null && (string?)e.Attribute("display") != "none")
                    .Select(e => (string)e.Attribute("data-field")!);
                Check(visibleMotifs.SequenceEqual(mobType.Length == 0 ? [] : new[] { mobType }), $"Correct back motif for '{mobType}'");
                Check(((string?)mobGroup.Attribute("display") != "none") == (mobType.Length > 0), "Mob group hidden when no motif is selected");
            }
        }
        foreach (var row in rows)
        {
            if (row.TryGetValue("portraet_datei", out var portrait)) row["portraet_datei"] = Path.Combine("data", portrait);
            var filledSvg = XDocument.Parse(cardRenderer.BuildFilledSvg(row));
            if (configuration.Template is "main_quest_template.svg" or "quest_template.svg")
            {
                foreach (var (field, rule) in configuration.Fields.Where(pair => pair.Value.Type == "text"))
                {
                    var element = filledSvg.Descendants().Single(e => (string?)e.Attribute("data-field") == field);
                    string actual = element.HasElements ? string.Join(" ", element.Elements().Select(span => span.Value)) : element.Value;
                    Check(actual == row[rule.Source ?? field], $"Quest text preserved in {field}");
                }
            }
        }
        if (configuration.Template is "main_quest_template.svg" or "quest_template.svg")
        {
            Check(Math.Abs(batch.CardSizePt.Width * 25.4 / 72 - 65) < .001
                && Math.Abs(batch.CardSizePt.Height * 25.4 / 72 - 97) < .001, "Quest portrait print format");
            using var front = SkiaSharp.SKBitmap.Decode(batch.RenderFront(batch.Cards[0], 260, 388));
            using var back = SkiaSharp.SKBitmap.Decode(batch.RenderBack(batch.Cards[0], 260, 388));
            Check(front.Width == 260 && front.Height == 388 && back.Width == 260 && back.Height == 388, "Quest front and back render at portrait dimensions");
        }
    }
    var orderGroups = CardBatch.GroupBySize(batches);
    Check(orderGroups.Count == 2, "Current configuration has two card sizes");
    Check(orderGroups.Sum(group => group.MeinspielCards.Count) == batches.Sum(batch => batch.MeinspielCards.Count), "Order grouping preserves all cards");
    var fillers = batches.Where(batch => batch.IsFiller).ToList();
    Check(fillers.Count == 2, "Separate filler templates for both formats");
    foreach (var group in orderGroups)
    {
        var filler = fillers.Single(group.HasSameSize);
        var orders = MeinspielOrderPlanner.Plan(group.MeinspielCards.Count);
        Console.WriteLine(FormattableString.Invariant($"Order plan {group.CardSizePt.Width * 25.4 / 72:0.###} x {group.CardSizePt.Height * 25.4 / 72:0.###} mm: {group.MeinspielCards.Count} cards -> {string.Join(" + ", orders)} ({orders.Sum() - group.MeinspielCards.Count} blank)"));
        var padding = new List<Dictionary<string, string>>();
        group.PadWithBlankCards(padding, 4, filler);
        Check(padding.Select(row => row["name"]).SequenceEqual(Enumerable.Range(0, 4)
            .Select(i => filler.Cards[i % filler.Cards.Count]["name"])), "Filler pairs rotate in order");
        var following = new List<Dictionary<string, string>>();
        group.PadWithBlankCards(following, 1, filler);
        Check(following[0]["name"] == filler.Cards[4 % filler.Cards.Count]["name"], "Filler sequence continues across order sets");
        Check(group.RenderFront(padding[0], 130, 194).SequenceEqual(filler.RenderFront(filler.Cards[0], 130, 194))
            && group.RenderBack(padding[0], 130, 194).SequenceEqual(filler.RenderBack(filler.Cards[0], 130, 194)), "Filler front and back preserved");
        bool rejected = false;
        try { group.PadWithBlankCards([], 1, fillers.Single(candidate => !group.HasSameSize(candidate))); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "Filler from another format rejected");
    }
    BatchChecks.Run();
    CharacterChecks.Run();
    Console.WriteLine("All generator checks passed.");
}
finally { File.Delete(template); }
