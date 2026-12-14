namespace MindMapTogether.Agents.Configuration;

/// <summary>The files in the Prompts folder. They are part of the assembly.</summary>
internal static class PromptFiles
{
    public static string Read(string name)
    {
        using var stream = typeof(PromptFiles).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"There is no prompt file '{name}'.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n").Trim();
    }
}
