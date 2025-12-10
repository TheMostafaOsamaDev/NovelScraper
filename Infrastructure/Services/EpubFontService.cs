using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using NovelScraper.Domain.Entities.Novel;
using NovelScraper.Domain.Interfaces;

namespace NovelScraper.Infrastructure.Services;

public class EpubFontService : IEpubFontService
{
    public void ChangeFont(string epubFilePath, string fontName)
    {
        if (!File.Exists(epubFilePath))
        {
            Console.WriteLine($"✗ EPUB file not found: {epubFilePath}");
            return;
        }

        var font = BookFonts.GetFontByName(fontName);
        if (font == null)
        {
            Console.WriteLine($"✗ Font not found: {fontName}");
            return;
        }

        var backupPath = epubFilePath + ".backup";
        var workDirectory = Path.Combine(Path.GetTempPath(), "NovelScraper", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDirectory);

        try
        {
            // Backup original file
            File.Copy(epubFilePath, backupPath, overwrite: true);
            
            // Extract EPUB
            ExtractEpub(epubFilePath, workDirectory);

            // Find OPF file
            var opfRelativePath = ResolveOpfPath(workDirectory);
            var opfAbsolutePath = Path.Combine(workDirectory, ToSystemPath(opfRelativePath));
            var opfDirectory = Path.GetDirectoryName(opfAbsolutePath)!;

            // Load OPF document
            var opfDocument = XDocument.Load(opfAbsolutePath);
            var ns = opfDocument.Root?.Name.Namespace ?? XNamespace.None;
            var manifest = opfDocument.Root?.Element(ns + "manifest") 
                ?? throw new InvalidOperationException("OPF manifest section is missing.");

            // Remove old font files from manifest and filesystem
            RemoveOldFonts(manifest, ns, opfDirectory);

            // Add new font to EPUB
            AddNewFont(manifest, ns, opfDirectory, font);

            // Update CSS in all XHTML/HTML files
            UpdateStylesInContent(opfDirectory, font);

            // Save modified OPF
            opfDocument.Save(opfAbsolutePath, SaveOptions.None);

            // Repack EPUB
            RepackEpub(workDirectory, epubFilePath);

            // Delete backup after success
            File.Delete(backupPath);
            Console.WriteLine($"✓ Font changed successfully to {fontName} in {Path.GetFileName(epubFilePath)}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"✗ Failed to change font in {Path.GetFileName(epubFilePath)}: {ex.Message}");
            RestoreBackup(epubFilePath, backupPath);
        }
        finally
        {
            // Cleanup temp directory
            if (Directory.Exists(workDirectory))
            {
                try
                {
                    Directory.Delete(workDirectory, recursive: true);
                }
                catch
                {
                    // Ignore cleanup failures
                }
            }
        }
    }

    private static void ExtractEpub(string epubFilePath, string destinationDirectory)
    {
        ZipFile.ExtractToDirectory(epubFilePath, destinationDirectory, overwriteFiles: true);
    }

    private static string ResolveOpfPath(string rootDirectory)
    {
        var containerPath = Path.Combine(rootDirectory, "META-INF", "container.xml");
        if (!File.Exists(containerPath))
        {
            throw new FileNotFoundException("container.xml not found inside EPUB.");
        }

        var containerDoc = XDocument.Load(containerPath);
        var rootfile = containerDoc
            .Descendants()
            .FirstOrDefault(e => e.Name.LocalName == "rootfile")
            ?? throw new InvalidOperationException("Unable to locate OPF rootfile in container.xml.");

        var opfPath = rootfile.Attribute("full-path")?.Value;
        if (string.IsNullOrWhiteSpace(opfPath))
        {
            throw new InvalidOperationException("OPF path is missing in container.xml.");
        }

        return NormalizeRelativePath(opfPath);
    }

    private static void RemoveOldFonts(XElement manifest, XNamespace ns, string opfDirectory)
    {
        // Find all font items in manifest
        var fontItems = manifest.Elements(ns + "item")
            .Where(e => 
            {
                var mediaType = e.Attribute("media-type")?.Value ?? string.Empty;
                return mediaType.Contains("font", StringComparison.OrdinalIgnoreCase) ||
                       mediaType.EndsWith("/ttf", StringComparison.OrdinalIgnoreCase) ||
                       mediaType.EndsWith("/otf", StringComparison.OrdinalIgnoreCase) ||
                       mediaType.EndsWith("/woff", StringComparison.OrdinalIgnoreCase) ||
                       mediaType.EndsWith("/woff2", StringComparison.OrdinalIgnoreCase);
            })
            .ToList();

        // Remove font files from filesystem
        foreach (var fontItem in fontItems)
        {
            var href = fontItem.Attribute("href")?.Value;
            if (!string.IsNullOrWhiteSpace(href))
            {
                var fontPath = Path.Combine(opfDirectory, ToSystemPath(NormalizeRelativePath(href)));
                if (File.Exists(fontPath))
                {
                    try
                    {
                        File.Delete(fontPath);
                        Console.WriteLine($"  Removed old font: {Path.GetFileName(fontPath)}");
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"  Warning: Could not delete {Path.GetFileName(fontPath)}: {ex.Message}");
                    }
                }
            }
            
            // Remove from manifest
            fontItem.Remove();
        }
    }

    private static void AddNewFont(XElement manifest, XNamespace ns, string opfDirectory, BookFonts.Font font)
    {
        // Determine where to place the font (use root of OEBPS/content or create Fonts folder)
        var fontsFolder = Path.Combine(opfDirectory, "Fonts");
        if (!Directory.Exists(fontsFolder))
        {
            Directory.CreateDirectory(fontsFolder);
        }

        var fontFileName = Path.GetFileName(font.FontPath);
        var fontDestPath = Path.Combine(fontsFolder, fontFileName);
        
        // Copy font file
        File.Copy(font.FontPath, fontDestPath, overwrite: true);

        // Add to manifest
        var fontItem = new XElement(ns + "item");
        fontItem.SetAttributeValue("id", "font-" + Path.GetFileNameWithoutExtension(fontFileName));
        fontItem.SetAttributeValue("href", "Fonts/" + fontFileName);
        fontItem.SetAttributeValue("media-type", "font/ttf");
        
        manifest.Add(fontItem);
        Console.WriteLine($"  Added new font: {fontFileName}");
    }

    private static void UpdateStylesInContent(string opfDirectory, BookFonts.Font font)
    {
        // Find all XHTML/HTML files
        var contentFiles = Directory.GetFiles(opfDirectory, "*.xhtml", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(opfDirectory, "*.html", SearchOption.AllDirectories))
            .ToList();

        var fontFamily = font.ClassName;
        var fontFileName = Path.GetFileName(font.FontPath);

        foreach (var contentFile in contentFiles)
        {
            try
            {
                var content = File.ReadAllText(contentFile, Encoding.UTF8);
                
                // Check if file already has styles/fonts
                var doc = XDocument.Parse(content, LoadOptions.PreserveWhitespace);
                var ns = doc.Root?.Name.Namespace ?? XNamespace.None;
                var xhtmlNs = XNamespace.Get("http://www.w3.org/1999/xhtml");
                
                // Try both no namespace and XHTML namespace
                var head = doc.Root?.Element(ns + "head") ?? doc.Root?.Element(xhtmlNs + "head");
                
                if (head == null && doc.Root != null)
                {
                    // Create head if it doesn't exist
                    head = new XElement(doc.Root.Name.Namespace + "head");
                    doc.Root.AddFirst(head);
                }

                if (head != null)
                {
                    // Remove old style elements that contain font-face or our font classes
                    var oldStyles = head.Elements()
                        .Where(e => e.Name.LocalName == "style")
                        .Where(e => e.Value.Contains("@font-face") || 
                                   e.Value.Contains("rtl-content") ||
                                   e.Value.Contains("font-family"))
                        .ToList();
                    
                    foreach (var style in oldStyles)
                    {
                        style.Remove();
                    }

                    // Calculate relative path from content file to Fonts folder
                    var contentDir = Path.GetDirectoryName(contentFile)!;
                    var fontsDir = Path.Combine(opfDirectory, "Fonts");
                    
                    var relativeFontPath = Path.GetRelativePath(contentDir, fontsDir).Replace('\\', '/');
                    if (!relativeFontPath.EndsWith('/'))
                        relativeFontPath += '/';

                    // Add new style element with updated font
                    var newStyle = new XElement(head.Name.Namespace + "style",
                        new XAttribute("type", "text/css"),
                        new XText($@"
    @font-face {{
        font-family: '{fontFamily}';
        src: url('{relativeFontPath}{fontFileName}') format('truetype');
        font-weight: normal;
        font-style: normal;
    }}
    * {{
        font-family: '{fontFamily}', Arial, sans-serif !important;
    }}
    .rtl-content {{
        direction: rtl;
        text-align: right;
        font-family: '{fontFamily}', Arial, sans-serif !important;
    }}
    body {{
        font-family: '{fontFamily}', Arial, sans-serif !important;
        direction: rtl;
        text-align: right;
    }}
    p, h1, h2, h3, h4, h5, h6, div {{
        font-family: '{fontFamily}', Arial, sans-serif !important;
    }}"));

                    head.AddFirst(newStyle);

                    // Save updated content
                    using (var writer = new StreamWriter(contentFile, false, Encoding.UTF8))
                    {
                        doc.Save(writer, SaveOptions.None);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  Warning: Could not update styles in {Path.GetFileName(contentFile)}: {ex.Message}");
            }
        }
    }

    private static void RepackEpub(string sourceDirectory, string targetFilePath)
    {
        var tempArchivePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".epub");

        using (var archive = ZipFile.Open(tempArchivePath, ZipArchiveMode.Create))
        {
            // Add mimetype first (uncompressed)
            var mimetypePath = Path.Combine(sourceDirectory, "mimetype");
            if (File.Exists(mimetypePath))
            {
                var entry = archive.CreateEntry("mimetype", CompressionLevel.NoCompression);
                using var entryStream = entry.Open();
                using var fileStream = File.OpenRead(mimetypePath);
                fileStream.CopyTo(entryStream);
            }

            // Add all other files
            foreach (var filePath in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
            {
                var relativePath = Path.GetRelativePath(sourceDirectory, filePath).Replace('\\', '/');
                if (relativePath == "mimetype")
                {
                    continue;
                }

                var entry = archive.CreateEntry(relativePath, CompressionLevel.Optimal);
                using var entryStream = entry.Open();
                using var fileStream = File.OpenRead(filePath);
                fileStream.CopyTo(entryStream);
            }
        }

        File.Delete(targetFilePath);
        File.Move(tempArchivePath, targetFilePath);
    }

    private static void RestoreBackup(string originalPath, string backupPath)
    {
        if (File.Exists(backupPath))
        {
            try
            {
                if (File.Exists(originalPath))
                {
                    File.Delete(originalPath);
                }
                File.Move(backupPath, originalPath);
                Console.WriteLine("  Original file restored from backup.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  Warning: Failed to restore backup: {ex.Message}");
            }
        }
    }

    private static string NormalizeRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;
        return path.Replace('\\', '/').TrimStart('/');
    }

    private static string ToSystemPath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return string.Empty;
        return relativePath.Replace('/', Path.DirectorySeparatorChar);
    }
}

