using SkiaSharp;

namespace SvgPdfGenerator;

public sealed class CardConfiguration
{
    public Dictionary<string, FieldConfiguration> Fields { get; set; } = new();
    public string CountField { get; set; } = "count";
    public string Name { get; set; } = string.Empty;
    public string Template { get; set; } = string.Empty;
    public string Backcard { get; set; } = string.Empty;
    public string Titlecard { get; set; } = string.Empty;
    public string Data { get; set; } = string.Empty;
    public string Output { get; set; } = string.Empty;
    public List<CardConfiguration>? CardSets { get; set; }
    public bool UseInMeinspiel { get; set; } = true;
    public int? MeinspielCardCount { get; set; }
    public int? ExpectedCardCount { get; set; }
    public bool SingleCardPages { get; set; }
    public bool PrintPortrait { get; set; }
    public List<string>? FillerGroups { get; set; }
    public int? A4RepeatRows { get; set; }
}

/// <summary>Prepares every card before any PDF is opened; renderer bindings are not CSV metadata.</summary>
public sealed class CardBatch
{
    public List<Dictionary<string, string>> Cards { get; } = [];
    public List<Dictionary<string, string>> MeinspielCards { get; } = [];
    public (double Width, double Height) CardSizePt { get; private set; }
    public bool IsFiller { get; private set; }
    private readonly Dictionary<IReadOnlyDictionary<string, string>, (SvgCardRenderer Front, SvgCardRenderer Back)> renderers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, string> blankCard = new();
    private int fillerCardIndex;

    public bool HasSameSize(CardBatch other)
        => Math.Abs(CardSizePt.Width - other.CardSizePt.Width) <= .01
            && Math.Abs(CardSizePt.Height - other.CardSizePt.Height) <= .01;

    public byte[] RenderFront(IReadOnlyDictionary<string, string> row, int width, int height)
        => ReferenceEquals(row, blankCard) ? RenderBlank(width, height) : renderers[row].Front.RenderCardAsPng(row, width, height);

    public byte[] RenderBack(IReadOnlyDictionary<string, string> row, int width, int height)
        => ReferenceEquals(row, blankCard) ? RenderBlank(width, height) : renderers[row].Back.RenderCardAsPng(row, width, height);

    public static List<CardBatch> GroupBySize(IEnumerable<CardBatch> batches)
    {
        var groups = new List<CardBatch>();
        foreach (var batch in batches.Where(batch => batch.MeinspielCards.Count > 0))
        {
            var group = groups.FirstOrDefault(group => group.HasSameSize(batch));
            if (group == null)
            {
                group = new CardBatch { CardSizePt = batch.CardSizePt };
                groups.Add(group);
            }
            group.MeinspielCards.AddRange(batch.MeinspielCards);
            foreach (var (row, renderer) in batch.renderers)
                group.renderers.Add(row, renderer);
        }
        return groups;
    }

    public void PadWithBlankCards(List<Dictionary<string, string>> cards, int capacity, CardBatch? filler = null)
    {
        if (filler != null && (!filler.IsFiller || !HasSameSize(filler)))
            throw new InvalidOperationException("Die Leerkarten-Konfiguration muss zum Kartenformat passen.");
        while (cards.Count < capacity)
        {
            if (filler == null)
            {
                cards.Add(blankCard);
                continue;
            }
            var source = filler.Cards[fillerCardIndex % filler.Cards.Count];
            fillerCardIndex++;
            var row = new Dictionary<string, string>(source);
            renderers.Add(row, filler.renderers[source]);
            cards.Add(row);
        }
    }

    private static byte[] RenderBlank(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.White);
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    public static CardBatch Prepare(CardConfiguration configuration, bool useConfigurationDirectories, bool exportMeinspiel, bool includeTitlecards = true)
    {
        if (configuration.FillerGroups != null)
            return PrepareFiller(configuration, useConfigurationDirectories);
        if (configuration.MeinspielCardCount is <= 0)
            throw new InvalidOperationException($"'{configuration.Name}': meinspielCardCount muss positiv sein.");
        if (configuration.CardSets is { Count: 0 })
            throw new InvalidOperationException($"'{configuration.Name}': cardSets darf nicht leer sein.");
        if (configuration.CardSets != null && (!string.IsNullOrWhiteSpace(configuration.Data)
            || !string.IsNullOrWhiteSpace(configuration.Template) || !string.IsNullOrWhiteSpace(configuration.Backcard)
            || !string.IsNullOrWhiteSpace(configuration.Titlecard)))
            throw new InvalidOperationException($"'{configuration.Name}': cardSets darf nicht mit einzelnen CSV-/Vorlagenangaben kombiniert werden.");
        var batch = new CardBatch();
        var counts = new List<string>();
        int omittedTitlecards = 0;
        foreach (var set in configuration.CardSets ?? [configuration])
        {
            if (set == null || (configuration.CardSets != null && (set.CardSets != null || set.MeinspielCardCount != null)))
                throw new InvalidOperationException("Kartensätze dürfen keine weiteren cardSets oder eigene meinspielCardCount enthalten.");
            foreach (var (name, value) in new[] { ("data", set.Data), ("template", set.Template), ("backcard", set.Backcard), ("countField", set.CountField) })
                if (string.IsNullOrWhiteSpace(value)) throw new InvalidOperationException($"Kartensatz '{set.Name}': {name} darf nicht leer sein.");

            string Resolve(string directory, string path) => useConfigurationDirectories ? Path.Combine(directory, path) : path;
            var fields = FieldConfiguration.Merge(configuration.Fields, set.Fields);
            bool printPortrait = configuration.PrintPortrait || set.PrintPortrait;
            var front = new SvgCardRenderer(Resolve("templates", set.Template), fields: fields, printPortrait: printPortrait);
            var back = new SvgCardRenderer(Resolve("templates", set.Backcard), fields: fields, printPortrait: printPortrait);
            void CheckSize(SvgCardRenderer renderer)
            {
                var size = renderer.SizePt;
                if (batch.CardSizePt == default) batch.CardSizePt = size;
                if (Math.Abs(size.Width - batch.CardSizePt.Width) > .01 || Math.Abs(size.Height - batch.CardSizePt.Height) > .01)
                    throw new InvalidOperationException($"Kartensatz '{set.Name}': Alle Vorlagen müssen dieselbe Größe haben.");
            }
            CheckSize(front);
            CheckSize(back);
            int countBefore = batch.MeinspielCards.Count;
            bool hasTitlecard = !string.IsNullOrWhiteSpace(set.Titlecard);
            if (hasTitlecard && includeTitlecards)
            {
                var title = new SvgCardRenderer(Resolve("templates", set.Titlecard), fields: fields, printPortrait: printPortrait);
                CheckSize(title);
                var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["name"] = "Titelkarte" };
                batch.MeinspielCards.Add(row);
                batch.renderers.Add(row, (title, back));
            }
            else if (hasTitlecard)
                omittedTitlecards++;
            string csvPath = Resolve("data", set.Data);
            string header = File.ReadLines(csvPath).FirstOrDefault() ?? "";
            char delimiter = header.Count(c => c == ';') > header.Count(c => c == ',') ? ';' : ',';
            foreach (var row in new CsvReaderService().Read(csvPath, delimiter))
            {
                foreach (var key in front.ImageSources.Concat(back.ImageSources).Distinct(StringComparer.OrdinalIgnoreCase))
                    if (row.TryGetValue(key, out var image) && !string.IsNullOrWhiteSpace(image))
                        row[key] = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(csvPath))!, image));
                int count = 1;
                if (row.TryGetValue(set.CountField, out var raw) && !string.IsNullOrWhiteSpace(raw)
                    && (!int.TryParse(raw, out count) || count < 0))
                    throw new InvalidOperationException($"Kartensatz '{set.Name}': Spalte '{set.CountField}' muss eine nichtnegative ganze Zahl enthalten: '{raw}'.");
                batch.renderers.Add(row, (front, back));
                for (int i = 0; i < count; i++)
                {
                    batch.Cards.Add(row);
                    batch.MeinspielCards.Add(row);
                }
            }
            counts.Add($"{set.Name}: {batch.MeinspielCards.Count - countBefore + (hasTitlecard && !includeTitlecards ? 1 : 0)}");
        }
        if (configuration.ExpectedCardCount is int expectedCards && (expectedCards <= 0 || batch.Cards.Count != expectedCards))
            throw new InvalidOperationException($"Kartenanzahl für '{configuration.Name}': erwartet {expectedCards}, tatsächlich {batch.Cards.Count}.");
        int countIncludingTitles = batch.MeinspielCards.Count + omittedTitlecards;
        if (exportMeinspiel && configuration.MeinspielCardCount is int expected && countIncludingTitles != expected)
            throw new InvalidOperationException($"MeinSpiel-Kartenanzahl für '{configuration.Name}' stimmt nicht: erwartet {expected}, tatsächlich {countIncludingTitles} (inklusive Titelkarten; {string.Join(", ", counts)}). Es wurden keine PDFs erzeugt.");
        return batch;
    }

    private static CardBatch PrepareFiller(CardConfiguration configuration, bool useConfigurationDirectories)
    {
        var groups = configuration.FillerGroups!;
        if (groups.Count == 0 || groups.Count % 2 != 0 || groups.Distinct().Count() != groups.Count)
            throw new InvalidOperationException($"'{configuration.Name}': fillerGroups benötigt eine gerade Anzahl eindeutiger Gruppen.");
        if (configuration.CardSets != null || !string.IsNullOrWhiteSpace(configuration.Data)
            || !string.IsNullOrWhiteSpace(configuration.Backcard) || !string.IsNullOrWhiteSpace(configuration.Titlecard))
            throw new InvalidOperationException($"'{configuration.Name}': fillerGroups verwendet nur eine SVG-Vorlage.");

        string path = useConfigurationDirectories ? Path.Combine("templates", configuration.Template) : configuration.Template;
        var batch = new CardBatch { IsFiller = true };
        for (int i = 0; i < groups.Count; i += 2)
        {
            var front = new SvgCardRenderer(path, variantGroups: groups, visibleVariant: groups[i]);
            var back = new SvgCardRenderer(path, variantGroups: groups, visibleVariant: groups[i + 1]);
            batch.CardSizePt = front.SizePt;
            var row = new Dictionary<string, string> { ["name"] = $"{groups[i]} / {groups[i + 1]}" };
            batch.Cards.Add(row);
            batch.renderers.Add(row, (front, back));
        }
        return batch;
    }
}
