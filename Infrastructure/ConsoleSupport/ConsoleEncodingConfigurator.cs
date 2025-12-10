using System;
using System.Text;

namespace NovelScraper.Infrastructure.ConsoleSupport;

public static class ConsoleEncodingConfigurator
{
    private static bool _isConfigured;

    public static void Configure()
    {
        if (_isConfigured)
        {
            return;
        }

        _isConfigured = true;

        TrySetEncoding(() => Console.InputEncoding = Encoding.UTF8);
        TrySetEncoding(() => Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static void TrySetEncoding(Action setter)
    {
        try
        {
            setter();
        }
        catch (Exception)
        {
            // Some hosts disallow changing encodings; ignore and continue with defaults.
        }
    }
}
