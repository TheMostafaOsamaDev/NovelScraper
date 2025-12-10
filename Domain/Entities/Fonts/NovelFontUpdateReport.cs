using System.Collections.Generic;

namespace NovelScraper.Domain.Entities.Fonts;

public class NovelFontUpdateReport
{
    public NovelFontUpdateReport(
        string novelName,
        IReadOnlyList<string> updatedVolumes,
        IReadOnlyList<string> failedVolumes,
        bool hasVolumes,
        string? newFont = null)
    {
        NovelName = novelName;
        UpdatedVolumes = updatedVolumes;
        FailedVolumes = failedVolumes;
        HasVolumes = hasVolumes;
        NewFont = newFont;
    }

    public string NovelName { get; }
    public IReadOnlyList<string> UpdatedVolumes { get; }
    public IReadOnlyList<string> FailedVolumes { get; }
    public bool HasVolumes { get; }
    public string? NewFont { get; }

    public bool AllVolumesUpdated => FailedVolumes.Count == 0 && HasVolumes;
}

