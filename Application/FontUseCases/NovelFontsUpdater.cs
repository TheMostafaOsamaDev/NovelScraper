using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NovelScraper.Domain.Entities.Fonts;
using NovelScraper.Domain.Interfaces;

namespace NovelScraper.Application.FontUseCases;

public class NovelFontsUpdater
{
    private readonly IEpubFontService _epubFontService;

    public NovelFontsUpdater(IEpubFontService epubFontService)
    {
        _epubFontService = epubFontService;
    }

    public NovelFontUpdateReport UpdateFontsForNovel(string novelDirectory, string fontName)
    {
        var novelName = Path.GetFileName(novelDirectory);
        var epubFiles = Directory.GetFiles(novelDirectory, "*.epub").OrderBy(f => f).ToList();

        if (!epubFiles.Any())
        {
            return new NovelFontUpdateReport(
                novelName,
                Array.Empty<string>(),
                new[] { "No EPUB files detected" },
                hasVolumes: false);
        }

        var updatedVolumes = new List<string>();
        var failedVolumes = new List<string>();

        foreach (var epubFile in epubFiles)
        {
            try
            {
                _epubFontService.ChangeFont(epubFile, fontName);
                updatedVolumes.Add(Path.GetFileName(epubFile)!);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  Failed to update {Path.GetFileName(epubFile)}: {ex.Message}");
                failedVolumes.Add(Path.GetFileName(epubFile)!);
            }
        }

        return new NovelFontUpdateReport(
            novelName,
            updatedVolumes,
            failedVolumes,
            hasVolumes: true,
            newFont: fontName);
    }
}

