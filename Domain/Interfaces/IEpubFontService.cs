namespace NovelScraper.Domain.Interfaces;

public interface IEpubFontService
{
    void ChangeFont(string epubFilePath, string fontName);
}

