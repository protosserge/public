using Xunit;

namespace Names.Tests
{
    public sealed class NameStoreTests : IDisposable
    {
        // The folder does not exist at first, as on the first run of the app.
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "NameStoreTests-" + Guid.NewGuid().ToString("N"));
        private readonly string _file;

        public NameStoreTests() => _file = Path.Combine(_folder, "names.json");

        public void Dispose()
        {
            if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
        }

        [Fact]
        public void Load_WithoutFile_ReturnsEmptyListAndNoError()
        {
            Assert.Empty(new NameStore(_file).Load(out string? error));
            Assert.Null(error);
        }

        [Fact]
        public void Save_ThenLoad_KeepsNamesAndOrder()
        {
            string[] names = ["Zoe", "Анна", "O'Neil \"Jr\"", "adam", "Adam"];

            Assert.Null(new NameStore(_file).Save(names));

            Assert.Equal(names, new NameStore(_file).Load(out string? error));
            Assert.Null(error);
        }

        [Fact]
        public void Save_ReplacesOldListAndLeavesNoTemporaryFile()
        {
            var store = new NameStore(_file);
            Assert.Null(store.Save(["A", "B"]));
            Assert.Null(store.Save(["C"]));

            Assert.Equal(["C"], store.Load(out _));
            Assert.Equal([_file], Directory.GetFiles(_folder));
        }

        [Fact]
        public void Save_KeepsCyrillicReadable()
        {
            Assert.Null(new NameStore(_file).Save(["Анна"]));

            Assert.Contains("Анна", File.ReadAllText(_file));
        }

        [Fact]
        public void Load_TrimsNamesAndSkipsBlanksAndDuplicates()
        {
            WriteFile("""[" A ", "A", null, "", "  ", "B", "a"]""");

            Assert.Equal(["A", "B", "a"], new NameStore(_file).Load(out string? error));
            Assert.Null(error);
        }

        [Theory]
        [InlineData("")]
        [InlineData("[\"A\",")]
        [InlineData("null")]
        [InlineData("{\"name\": \"A\"}")]
        [InlineData("[1, 2]")]
        public void Load_DamagedFile_IsSetAsideAndSavingStillWorks(string content)
        {
            WriteFile(content);
            var store = new NameStore(_file);

            Assert.Empty(store.Load(out string? error));

            string copy = Assert.Single(Directory.GetFiles(_folder));
            Assert.StartsWith("names.damaged-", Path.GetFileName(copy));
            Assert.Equal(content, File.ReadAllText(copy));
            Assert.Contains(Path.GetFileName(copy), error);

            Assert.Null(store.Save(["B"]));
            Assert.Equal(["B"], store.Load(out _));
        }

        [Fact]
        public void Load_UnreadableFile_IsNeverOverwritten()
        {
            WriteFile("""["A"]""");
            var store = new NameStore(_file);

            using (new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.Empty(store.Load(out string? error));
                Assert.NotNull(error);
            }

            // The file is free again, but this store never saw its names.
            Assert.NotNull(store.Save(["B"]));
            Assert.Equal(["A"], new NameStore(_file).Load(out _));
        }

        [Fact]
        public void Save_WhenFolderCannotBeCreated_ReturnsError()
        {
            WriteFile("[]");
            // A file stands where the folder should be.
            var store = new NameStore(Path.Combine(_file, "names.json"));

            Assert.NotNull(store.Save(["A"]));
        }

        [Fact]
        public void Constructor_MakesPathAbsolute()
        {
            Assert.Equal(Path.Combine(Environment.CurrentDirectory, "names.json"), new NameStore("names.json").FilePath);
        }

        private void WriteFile(string content)
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(_file, content);
        }
    }
}
