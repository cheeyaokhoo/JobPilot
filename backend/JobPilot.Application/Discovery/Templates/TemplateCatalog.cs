using System.Text.Json;

namespace JobPilot.Application.Discovery.Templates;

/// <summary>
/// Loads versioned extraction templates from a directory of hosted JSON files. Each file name
/// (without extension) is the catalog key, so two revisions or two document types for the same
/// source code can coexist, for example <c>jobstreet.list.v1</c> and <c>jobstreet.deepseek.v1</c>.
/// </summary>
public sealed class TemplateCatalog
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    /// <summary>Loads every top-level <c>*.json</c> template file in <paramref name="directory"/>.</summary>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    /// <exception cref="InvalidDataException">A file is not a usable template.</exception>
    public static IReadOnlyDictionary<string, SourceTemplate> LoadFromDirectory(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"Template directory '{directory}' does not exist.");
        }

        var templates = new Dictionary<string, SourceTemplate>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
                     .OrderBy(path => path, StringComparer.Ordinal))
        {
            var key = Path.GetFileNameWithoutExtension(file);
            templates[key] = LoadFromFile(file);
        }

        return templates;
    }

    /// <summary>Loads one template file. The file name is not used as a catalog key here.</summary>
    /// <exception cref="InvalidDataException">The file is not a usable template.</exception>
    public static SourceTemplate LoadFromFile(string file)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        var json = File.ReadAllText(file);
        SourceTemplate? template;
        try
        {
            template = JsonSerializer.Deserialize<SourceTemplate>(json, SerializerOptions);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Template file '{file}' is not valid JSON: {exception.Message}", exception);
        }

        if (template is null)
        {
            throw new InvalidDataException($"Template file '{file}' deserialized to null.");
        }

        if (string.IsNullOrWhiteSpace(template.SourceCode))
        {
            throw new InvalidDataException($"Template file '{file}' does not declare a sourceCode.");
        }

        if (template.DocumentType is not (SourceTemplateDocumentTypes.Html or SourceTemplateDocumentTypes.Markdown))
        {
            throw new InvalidDataException(
                $"Template file '{file}' declares unsupported documentType '{template.DocumentType}'.");
        }

        return template;
    }
}
