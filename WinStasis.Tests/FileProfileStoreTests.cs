using System;
using System.IO;
using System.Linq;
using WinStasis.Models;
using WinStasis.Storage;
using Xunit;

namespace WinStasis.Tests
{
    public class FileProfileStoreTests : IDisposable
    {
        private readonly string _tempDir;
        private readonly FileProfileStore _store;

        public FileProfileStoreTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "WinStasisTests_" + Guid.NewGuid().ToString("N"));
            _store = new FileProfileStore(_tempDir);
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Fact]
        public void SaveAndLoad_RoundTripsProfile_AtomicallyWithoutTempFiles()
        {
            var profile = new SessionProfile
            {
                ProfileName = "coding",
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 1234,
                        InstanceToken = 5678,
                        ProcessName = "WindowsTerminal",
                        WindowTitle = "PowerShell",
                        Tabs = new[] { "PowerShell" },
                        X = 0,
                        Y = 0,
                        Width = 960,
                        Height = 1040,
                        ShowCmd = 1
                    }
                }
            };

            _store.Save(profile);

            Assert.True(_store.Exists("coding"));
            Assert.Empty(Directory.GetFiles(_tempDir, "*.tmp"));

            var loaded = _store.Load("coding");
            Assert.True(loaded.Success);
            Assert.NotNull(loaded.Profile);
            Assert.Equal(2, loaded.Profile!.SchemaVersion);
            Assert.Single(loaded.Profile.Windows);
            Assert.Equal("WindowsTerminal", loaded.Profile.Windows[0].ProcessName);
        }

        [Fact]
        public void Load_LegacyV1ProfileWithoutSchemaVersion_SucceedsAndNormalizesNullTabs()
        {
            Directory.CreateDirectory(_tempDir);
            string json = """
            {
              "ProfileName": "legacy",
              "CreatedAt": "2026-10-26T22:00:00",
              "Windows": [
                {
                  "TargetId": 1,
                  "Hwnd": 462104,
                  "ProcessName": "notepad",
                  "WindowTitle": "Notes",
                  "Tabs": null,
                  "X": 10,
                  "Y": 20,
                  "Width": 800,
                  "Height": 600,
                  "ShowCmd": 1
                }
              ]
            }
            """;
            File.WriteAllText(Path.Combine(_tempDir, "legacy.json"), json);

            var result = _store.Load("legacy");
            Assert.True(result.Success);
            Assert.NotNull(result.Profile);
            Assert.Equal(1, result.Profile!.SchemaVersion);
            Assert.NotNull(result.Profile.Windows[0].Tabs);
            Assert.Empty(result.Profile.Windows[0].Tabs);
        }

        [Fact]
        public void Load_CorruptJson_ReturnsFailureWithErrorMessage()
        {
            Directory.CreateDirectory(_tempDir);
            File.WriteAllText(Path.Combine(_tempDir, "broken.json"), "{ not valid json");

            var result = _store.Load("broken");
            Assert.False(result.Success);
            Assert.Null(result.Profile);
            Assert.Contains("invalid JSON", result.ErrorMessage);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(".")]
        [InlineData("..")]
        [InlineData("../evil")]
        [InlineData("a/b")]
        [InlineData("a\\b")]
        public void IsValidProfileName_RejectsTraversalAndInvalidNames(string profileName)
        {
            Assert.False(_store.IsValidProfileName(profileName, out string? error));
            Assert.False(string.IsNullOrWhiteSpace(error));
        }
    }
}
