using System.Text.Encodings.Web;
using System.Text.Json;

namespace Names
{
    /// <summary>Keeps the list of names in a JSON file.</summary>
    public sealed class NameStore
    {
        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping // keeps Cyrillic readable in the file
        };

        private bool canSave = true;

        public NameStore(string filePath) => FilePath = Path.GetFullPath(filePath);

        public string FilePath { get; }

        /// <summary>%APPDATA%\SimpleNames\names.json on Windows.</summary>
        public static string DefaultPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create),
            "SimpleNames", "names.json");

        /// <summary>Reads the names. Never throws: a problem is described in <paramref name="error"/>.</summary>
        public IReadOnlyList<string> Load(out string? error)
        {
            error = null;
            try
            {
                if (!File.Exists(FilePath)) return [];
                var names = JsonSerializer.Deserialize<List<string?>>(File.ReadAllText(FilePath))
                    ?? throw new JsonException("The file holds no list.");
                return names.Where(name => !string.IsNullOrWhiteSpace(name)).Select(name => name!.Trim()).Distinct().ToList();
            }
            catch (JsonException)
            {
                error = SetAsideDamagedFile();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The file may be fine, so do not overwrite it with a list that lacks its names.
                canSave = false;
                error = "Cannot read the list. New names will not be saved. " + e.Message;
            }
            return [];
        }

        /// <summary>Writes the names. Returns a description of the problem, or null on success.</summary>
        public string? Save(IEnumerable<string> names)
        {
            if (!canSave) return "Names are not being saved: the list file could not be read.";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                // Write to a second file first, so that a crash cannot leave a half-written list.
                string temporary = FilePath + ".tmp";
                File.WriteAllText(temporary, JsonSerializer.Serialize(names, Options));
                File.Move(temporary, FilePath, overwrite: true);
                return null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return "Cannot save the list. " + e.Message;
            }
        }

        private string SetAsideDamagedFile()
        {
            string copy = Path.Combine(Path.GetDirectoryName(FilePath)!,
                $"names.damaged-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
            try
            {
                File.Move(FilePath, copy);
                return "The list file was damaged. It was kept as " + Path.GetFileName(copy);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                canSave = false;
                return "The list file is damaged. New names will not be saved. " + e.Message;
            }
        }
    }
}
