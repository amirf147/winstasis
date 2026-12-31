using System.Text;
using WinStasis.Cli;
using Xunit;

namespace WinStasis.Tests
{
    public class OutputRedactorTests
    {
        [Fact]
        public void RedactTitle_PreservesStructuralEqualityAcrossSegmentsWithoutLeakingPlaintext()
        {
            byte[] salt = Encoding.UTF8.GetBytes("test-salt-012345");
            var redactor = new OutputRedactor(salt);

            string r1 = redactor.RedactTitle("Program.cs - WinStasis - Visual Studio Code");
            string r2 = redactor.RedactTitle("WindowMatcher.cs - WinStasis - Visual Studio Code");

            string[] segs1 = r1.Split(" - ");
            string[] segs2 = r2.Split(" - ");

            Assert.Equal(3, segs1.Length);
            Assert.Equal(3, segs2.Length);
            Assert.NotEqual(segs1[0], segs2[0]); // Different files
            Assert.Equal(segs1[1], segs2[1]);    // Shared workspace anchor preserved
            Assert.Equal(segs1[2], segs2[2]);    // Shared app suffix preserved

            Assert.DoesNotContain("Program", r1);
            Assert.DoesNotContain("WinStasis", r1);
            Assert.DoesNotContain("Visual Studio Code", r1);
            Assert.All(segs1, s => Assert.StartsWith("seg#", s));
        }

        [Fact]
        public void RedactTab_MatchesTitleSegmentDigestCaseInsensitively()
        {
            byte[] salt = Encoding.UTF8.GetBytes("test-salt-abcdef");
            var redactor = new OutputRedactor(salt);

            string titleSeg = redactor.RedactTitle("PatientChart");
            string tabToken = redactor.RedactTab("patientchart");

            Assert.StartsWith("seg#", titleSeg);
            Assert.StartsWith("tab#", tabToken);
            Assert.Equal(titleSeg[4..], tabToken[4..]);
            Assert.DoesNotContain("Patient", tabToken);
        }

        [Fact]
        public void RedactTitle_DifferentRunsUseDistinctSalts()
        {
            var run1 = new OutputRedactor();
            var run2 = new OutputRedactor();

            Assert.NotEqual(run1.RedactTitle("Confidential Doc"), run2.RedactTitle("Confidential Doc"));
        }

        [Fact]
        public void RedactPath_StripsLocalAppDataUserProfileAndFallbackUsersSegment()
        {
            var redactor = new OutputRedactor(
                salt: Encoding.UTF8.GetBytes("salt"),
                localAppDataPath: @"C:\Users\username\AppData\Local", // allow-path
                userProfilePath: @"C:\Users\username"); // allow-path

            string localPath = redactor.RedactPath(@"C:\Users\username\AppData\Local\WinStasis\sessions\coding.json"); // allow-path
            Assert.Equal(@"%LOCALAPPDATA%\WinStasis\sessions\coding.json", localPath);
            Assert.DoesNotContain("username", localPath);

            string homePath = redactor.RedactPath(@"C:\Users\username\Documents\secret.txt"); // allow-path
            Assert.Equal(@"%USERPROFILE%\Documents\secret.txt", homePath);
            Assert.DoesNotContain("username", homePath);

            string otherUserPath = redactor.RedactPath(@"D:\Users\AnotherUser\Desktop\notes.txt"); // allow-path
            Assert.Equal(@"D:\Users\<redacted>\Desktop\notes.txt", otherUserPath);
            Assert.DoesNotContain("AnotherUser", otherUserPath);
        }
    }
}
