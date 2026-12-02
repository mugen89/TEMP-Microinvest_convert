using MicroinvestConvert.Core.Model;
using MicroinvestConvert.Core.Source;

namespace MicroinvestConvert.Core.Formats;

/// <summary>An amount of a client's file that has an account of its own: „стоки", „куриер".</summary>
/// <param name="Key">The key of its account in <see cref="FormatSettings.Accounts"/>. Never changes.</param>
/// <param name="Title">What the user sees.</param>
public sealed record FormatAmount(string Key, string Title);

/// <summary>What a recognised sheet is for its format: „фактури", „кредитни известия".</summary>
/// <param name="Name">For the user.</param>
/// <param name="Order">Which documents come first in the file written.</param>
/// <param name="HeaderRow">The row of the headers, 0-based.</param>
public sealed record FormatPart(string Name, int Order, int HeaderRow);

/// <summary>
/// The file of a client's own program, read with a setup made for it. Until the dynamic setup is
/// done every such format is a class of its own; what the user changes is in <see cref="FormatSettings"/>.
/// It produces an <see cref="OperationBatch"/>, like every input: the rest of the program is the same.
/// </summary>
public interface IClientFormat
{
    /// <summary>The key of its settings. Never changes.</summary>
    string Id { get; }

    /// <summary>Sale – приходи, Purchase – разходи.</summary>
    OperationKind Kind { get; }

    /// <summary>The files it reads, in a few words.</summary>
    string Description { get; }

    /// <summary>The amounts of its files that have an account of their own.</summary>
    IReadOnlyList<FormatAmount> Amounts { get; }

    FormatSettings Defaults();

    /// <summary>What the sheet is, when it is a file of this format; null when it is not.</summary>
    FormatPart? Recognise(SheetData sheet);

    /// <summary>Adds the documents of a recognised sheet to the batch.</summary>
    void Read(SheetData sheet, FormatPart part, FormatSettings settings, OperationBatch batch);
}

/// <summary>The formats the program knows.</summary>
public static class ClientFormats
{
    public static readonly IReadOnlyList<IClientFormat> All = [new Client1Format()];

    public static IClientFormat? Find(string? id) => All.FirstOrDefault(f => f.Id == id);

    /// <summary>The formats of приходи (Sale) or разходи (Purchase).</summary>
    public static IEnumerable<IClientFormat> Of(OperationKind kind) => All.Where(f => f.Kind == kind);

    /// <summary>The format a workbook is a file of; null when none.</summary>
    public static IClientFormat? Detect(IReadOnlyList<SheetData> sheets) =>
        All.FirstOrDefault(f => sheets.Any(s => f.Recognise(s) != null));

    /// <summary>The name of a format as the user set it.</summary>
    public static string Title(IClientFormat format, FormatSettings settings) =>
        settings.Name.Length > 0 ? settings.Name : format.Id;
}

/// <summary>Reads one or more files of a client format into one batch – one file for Делта Pro.</summary>
public static class FormatReader
{
    public static OperationBatch Read(IClientFormat format, IReadOnlyList<string> paths, FormatSettings settings) =>
        Read(format, paths.Distinct(StringComparer.OrdinalIgnoreCase).Select(p => (p, WorkbookLoader.Load(p))).ToList(), settings);

    public static OperationBatch Read(IClientFormat format, IReadOnlyList<(string Path, IReadOnlyList<SheetData> Sheets)> files,
        FormatSettings settings)
    {
        if (files.Count == 0) throw new ConvertException("Няма избран файл.");
        string title = ClientFormats.Title(format, settings);

        var found = new List<(string Path, SheetData Sheet, FormatPart Part)>();
        foreach (var (path, sheets) in files)
        {
            var match = sheets.Select(s => (Sheet: s, Part: format.Recognise(s))).FirstOrDefault(m => m.Part != null);
            if (match.Part == null)
                throw new ConvertException($"„{Path.GetFileName(path)}“ не е файл на формата „{title}“.\n\nОчаква се: {format.Description}");
            found.Add((path, match.Sheet, match.Part));
        }

        // The order of the parts, then the order chosen.
        found = [.. found.OrderBy(f => f.Part.Order)];
        var batch = new OperationBatch
        {
            Kind = format.Kind,
            SourcePath = found[0].Path,
            SourcePaths = [.. found.Select(f => f.Path)],
            SheetName = string.Join(", ", found.Select(f => f.Sheet.Name)),
            LayoutName = $"{title} · {string.Join(" + ", found.Select(f => f.Part.Name).Distinct())}",
            ClientName = title,
            FormatId = format.Id,
        };

        foreach (var (_, sheet, part) in found) format.Read(sheet, part, settings, batch);
        if (batch.Documents.Count == 0) throw new ConvertException("Във файла няма документи.");

        foreach (var doc in batch.Documents) doc.RememberOriginal();
        return batch;
    }
}
