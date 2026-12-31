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
                Displays = new[]
                {
                    new DisplayInfo
                    {
                        MonitorArea = new WindowRect(0, 0, 1920, 1080),
                        WorkArea = new WindowRect(0, 0, 1920, 1040),
                        DpiX = 120,
                        DpiY = 120,
                        IsPrimary = true
                    }
                },
                Windows = new[]
                {
                    new WindowRecord
                    {
                        TargetId = 1,
                        Hwnd = 1234,
                        InstanceToken = 5678,
                        ProcessName = "WindowsTerminal",
                        ClassName = "CASCADIA_HOSTING_WINDOW_CLASS",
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
            Assert.Equal(3, loaded.Profile!.SchemaVersion);
            Assert.Single(loaded.Profile.Displays);
            Assert.Equal(120, loaded.Profile.Displays[0].DpiX);
            Assert.Single(loaded.Profile.Windows);
            Assert.Equal("WindowsTerminal", loaded.Profile.Windows[0].ProcessName);
            Assert.Equal("CASCADIA_HOSTING_WINDOW_CLASS", loaded.Profile.Windows[0].ClassName);
        }

        [Fact]
        public void Load_LegacyV1ProfileWithoutSchemaVersion_SucceedsAndNormalizesNullTabsAndV3Fields()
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
            Assert.NotNull(result.Profile.Displays);
            Assert.Empty(result.Profile.Displays);
            Assert.NotNull(result.Profile.Windows[0].Tabs);
            Assert.Empty(result.Profile.Windows[0].Tabs);
            Assert.Equal(string.Empty, result.Profile.Windows[0].ClassName);
        }

        [Fact]
        public void ListProfiles_EnumeratesValidAndCorruptedProfilesSortedByName()
        {
            Assert.Empty(_store.ListProfiles());

            _store.Save(new SessionProfile
            {
                ProfileName = "work",
                Windows = new[]
                {
                    new WindowRecord { TargetId = 1, ProcessName = "code", WindowTitle = "Repo", Width = 800, Height = 600, ShowCmd = 1 },
                    new WindowRecord { TargetId = 2, ProcessName = "chrome", WindowTitle = "Docs", Width = 800, Height = 600, ShowCmd = 1 }
                }
            });
            _store.Save(new SessionProfile
            {
                ProfileName = "alpha",
                Windows = new[]
                {
                    new WindowRecord { TargetId = 1, ProcessName = "notepad", WindowTitle = "Notes", Width = 600, Height = 400, ShowCmd = 1 }
                }
            });
            File.WriteAllText(Path.Combine(_tempDir, "broken.json"), "{ invalid");

            var list = _store.ListProfiles();
            Assert.Equal(3, list.Count);
            Assert.Equal("alpha", list[0].ProfileName);
            Assert.Equal(1, list[0].WindowCount);
            Assert.Equal(3, list[0].SchemaVersion);
            Assert.False(list[0].IsCorrupted);

            Assert.Equal("broken", list[1].ProfileName);
            Assert.True(list[1].IsCorrupted);

            Assert.Equal("work", list[2].ProfileName);
            Assert.Equal(2, list[2].WindowCount);
            Assert.True(list[2].FileSizeBytes > 0);
        }

        [Fact]
        public void DeleteAndDeleteAll_RemovesTargetFilesSafely()
        {
            Assert.False(_store.Delete("missing"));
            Assert.Equal(0, _store.DeleteAll());

            _store.Save(new SessionProfile
            {
                ProfileName = "one",
                Windows = new[] { new WindowRecord { TargetId = 1, ProcessName = "a", WindowTitle = "A", Width = 100, Height = 100 } }
            });
            _store.Save(new SessionProfile
            {
                ProfileName = "two",
                Windows = new[] { new WindowRecord { TargetId = 1, ProcessName = "b", WindowTitle = "B", Width = 100, Height = 100 } }
            });
            _store.Save(new SessionProfile
            {
                ProfileName = "three",
                Windows = new[] { new WindowRecord { TargetId = 1, ProcessName = "c", WindowTitle = "C", Width = 100, Height = 100 } }
            });

            Assert.True(_store.Delete("two"));
            Assert.False(_store.Exists("two"));
            Assert.True(_store.Exists("one"));
            Assert.True(_store.Exists("three"));

            int deletedAll = _store.DeleteAll();
            Assert.Equal(2, deletedAll);
            Assert.Empty(_store.ListProfiles());
        }

        [Fact]
        public void Delete_TraversalProfileName_ThrowsArgumentException()
        {
            Assert.Throws<ArgumentException>(() => _store.Delete("../escape"));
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
