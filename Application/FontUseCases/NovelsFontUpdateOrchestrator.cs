using System;
using System.Collections.Generic;
using System.Linq;
using NovelScraper.Application.CoverUseCases;
using NovelScraper.Domain.Entities.Fonts;
using NovelScraper.Domain.Entities.Settings;
using NovelScraper.Infrastructure;

namespace NovelScraper.Application.FontUseCases;

public class NovelsFontUpdateOrchestrator
{
    private readonly NovelFolderScanner _folderScanner;
    private readonly NovelFontsUpdater _fontsUpdater;

    public NovelsFontUpdateOrchestrator(
        NovelFolderScanner folderScanner,
        NovelFontsUpdater fontsUpdater)
    {
        _folderScanner = folderScanner;
        _fontsUpdater = fontsUpdater;
    }

    public IEnumerable<NovelFontUpdateReport> Execute(UserSettings settings, string fontName)
    {
        var novelFolders = _folderScanner.FindNovelDirectories(settings).ToList();
        if (!novelFolders.Any())
        {
            Logger.LogError("No novels found to update. Please verify your novels directory.");
            return Array.Empty<NovelFontUpdateReport>();
        }

        var reports = new List<NovelFontUpdateReport>();
        foreach (var novelFolder in novelFolders)
        {
            var report = _fontsUpdater.UpdateFontsForNovel(novelFolder, fontName);
            reports.Add(report);
        }

        return reports;
    }

    public Dictionary<int, string> GetNovelsWithIndices(UserSettings settings)
    {
        var novelFolders = _folderScanner.FindNovelDirectories(settings).ToList();
        var novelsDict = new Dictionary<int, string>();
        
        for (int i = 0; i < novelFolders.Count; i++)
        {
            novelsDict[i + 1] = novelFolders[i];
        }

        return novelsDict;
    }
}

