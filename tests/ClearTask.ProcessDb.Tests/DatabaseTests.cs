using System.Text.Json.Nodes;
using ClearTask.Core;
using ClearTask.Windows;
using Xunit;

namespace ClearTask.ProcessDb.Tests;

public sealed class DatabaseTests
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "process-db");
    private static readonly ProcessDatabase Db = ProcessDatabase.Load(Root);
    private static readonly ProcessMatcher Matcher = new();
    private static readonly SignatureInfo Windows = new(SignatureState.ValidOfflineRevocationUnchecked,
        "Microsoft Windows", new string('A', 64), true);
    private static ProcessEvidence Host(params string[] services) =>
        new("svchost.exe", Path.Combine(Environment.SystemDirectory, "svchost.exe"), Windows,
            ParentState.Present, "services.exe", services, false);

    [Fact]
    public void RepositoryIntegrity()
    {
        Assert.Empty(Db.Errors);
        var files = Directory.GetFiles(Root, "*.json", SearchOption.AllDirectories)
            .Where(p => Path.GetFileName(p) is not ("manifest.json" or "schema.json")).ToArray();
        Assert.True(files.Length >= 4);
        int expected = files.Sum(file => JsonNode.Parse(File.ReadAllText(file))!["entries"]!.AsArray().Count);
        Assert.True(expected >= 39);
        Assert.Equal(expected, Db.Count);
    }

    [Fact]
    public void SharedServicesTakeStrictestLevel()
    {
        var result = Matcher.Match(Db, Host("wuauserv", "Dnscache"));
        Assert.Equal(VerificationState.Verified, result.Verification);
        Assert.Contains(result.Rules, r => r.Id == "windows.service.wuauserv");
        Assert.Equal(SafetyLevel.Forbidden, result.Decision.Level);
        Assert.Equal(RecommendedAction.None, result.Decision.RecommendedAction);
        Assert.False(result.Decision.CanClose);
        Assert.Equal(VerificationState.Partial, Matcher.Match(Db, Host("unlisted")).Verification);
    }

    [Fact]
    public void DetectsImpersonationAndHandlesOrphans()
    {
        var valid = Host("wuauserv");
        foreach (var spoof in new[]
        {
            valid with { Path = @"C:\Users\person\Downloads\svchost.exe" },
            valid with { Signature = Windows with { SignerCommonName = "Other" } },
            valid with { Signature = Windows with { IsMicrosoftSigned = false } },
            valid with { Signature = new(SignatureState.Invalid) },
            valid with { ParentExecutable = "other.exe" }
        })
        {
            var result = Matcher.Match(Db, spoof);
            Assert.Equal(VerificationState.Mismatch, result.Verification);
            Assert.NotEmpty(result.Reasons);
            Assert.Equal(RecommendedAction.None, result.Decision.RecommendedAction);
        }
        foreach (var parent in new[] { ParentState.Exited, ParentState.Reused })
            Assert.Equal(VerificationState.Partial, Matcher.Match(Db, valid with { Parent = parent }).Verification);
    }

    [Fact]
    public void DraftNeverGrantsIdentityOrClose()
    {
        var evidence = new ProcessEvidence("ASTx.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                @"AhnLab\Safe Transaction\ASTx.exe"),
            new(SignatureState.ValidOfflineRevocationUnchecked, "AhnLab, Inc."),
            ParentState.Unavailable, null, null, false);
        var result = Matcher.Match(Db, evidence);
        Assert.Equal(VerificationState.Partial, result.Verification);
        Assert.Null(result.Decision.Level);
        Assert.Equal(RecommendedAction.None, result.Decision.RecommendedAction);
    }

    [Fact]
    public void GlobMatchesOneDirectoryOnly()
    {
        const string glob = @"%LocalAppData%\Discord\app-*\Discord.exe";
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.True(PathGlob.Matches(glob, Path.Combine(root, @"Discord\app-1.2\Discord.exe")));
        Assert.False(PathGlob.Matches(glob, Path.Combine(root, @"Discord\app-1.2\sub\Discord.exe")));
        Assert.False(PathGlob.Matches(@"%LocalAppData%\*\Discord.exe", Path.Combine(root, @"Downloads\Discord.exe")));
        Assert.False(PathGlob.Allowed(@"%TEMP%\app.exe"));
    }

    private static ProcessDatabase Modified(Action<string> edit)
    {
        var dir = Directory.CreateTempSubdirectory("cleartask-db-");
        try
        {
            foreach (var file in Directory.EnumerateFiles(Root, "*.json", SearchOption.AllDirectories))
            {
                var to = Path.Combine(dir.FullName, Path.GetRelativePath(Root, file));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to);
            }
            edit(Path.Combine(dir.FullName, "applications", "common.json"));
            return ProcessDatabase.Load(dir.FullName);
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData("json")]
    [InlineData("duplicate")]
    [InlineData("forbidden")]
    [InlineData("confirmation")]
    [InlineData("bad-schema")]
    [InlineData("**")]
    [InlineData("..")]
    [InlineData("Downloads")]
    public void BadDatasetIsIsolated(string issue)
    {
        var db = Modified(file =>
        {
            var root = JsonNode.Parse(File.ReadAllText(file))!;
            var entry = root["entries"]![0]!;
            switch (issue)
            {
                case "json": File.WriteAllText(file, "{"); return;
                case "duplicate": entry["id"] = "windows.core.smss"; break;
                case "forbidden": entry["safety"]!["level"] = "forbidden"; break;
                case "confirmation": entry["safety"]!["action"] = "none"; break;
                case "bad-schema": entry["unexpected"] = true; break;
                default: entry["match"]!["pathGlobs"]![0] = $@"%ProgramFiles%\{issue}\chrome.exe"; break;
            }
            File.WriteAllText(file, root.ToJsonString());
        });
        Assert.StartsWith("applications-common:", Assert.Single(db.Errors));
        Assert.Empty(db.Find("chrome.exe"));
        Assert.Equal(VerificationState.Verified, Matcher.Match(db, Host("wuauserv")).Verification);
    }

    [Fact]
    public void CertificatePinIsMandatoryWhenSpecified()
    {
        var db = Modified(file =>
        {
            var root = JsonNode.Parse(File.ReadAllText(file))!;
            root["entries"]![0]!["match"]!["signature"]!["certificateThumbprints"] = new JsonArray(new string('A', 64));
            File.WriteAllText(file, root.ToJsonString());
        });
        Assert.Empty(db.Errors);
        var evidence = new ProcessEvidence("chrome.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                @"Google\Chrome\Application\chrome.exe"),
            new(SignatureState.ValidOfflineRevocationUnchecked, "Google LLC", new string('B', 64)),
            ParentState.Unavailable, null, null, false);
        Assert.Equal(VerificationState.Mismatch, Matcher.Match(db, evidence).Verification);
        var valid = evidence with { Signature = evidence.Signature with { Thumbprint = new string('a', 64) } };
        Assert.Equal(VerificationState.Verified, Matcher.Match(db, valid).Verification);
    }

    [Fact]
    public async Task FeedProjectsDatabaseFieldsAndCachesSignature()
    {
        var host = Host("wuauserv");
        var frame = new Frame([new(10, host.ExecutableName, 50, 5, 0, 512),
            new(5, "services.exe", 10, 0, 0, 1024)], 100, 20, 10000, 5000, false);
        int calls = 0;
        var feed = new WindowsProcessFeed(() => frame,
            id => id.ProcessId == 10 ? new(host.Path, false, false) : new(null, null, true),
            _ => host.HostedServices, _ => { calls++; return Windows; },
            database: Db, matcher: Matcher);
        Dictionary<ProcessIdentity, ImageInfo> cache = [];
        var row = feed.Build(frame, null, cache, 1, default).Rows[0];
        feed.Build(frame, frame, cache, 2, default);
        Assert.Equal(1, calls);
        Assert.Equal(VerificationState.Verified, row.Verification);
        Assert.Equal("Windows 업데이트", row.DisplayName);
        Assert.Equal("Microsoft Corporation", row.Publisher);
        Assert.Equal("windows-service", row.Category);
        Assert.Equal("windows.update", row.GroupId);
        Assert.Contains("update", row.Tags);
        Assert.NotEmpty(row.Description);
        Assert.NotEmpty(row.Impact);
        Assert.Equal(SafetyLevel.Discouraged, row.Level);
        Assert.False(row.CanClose);
        var detail = await feed.GetDetailAsync(new(10, 50));
        Assert.NotNull(detail);
        Assert.Equal(row.Verification, detail.Verification);
        Assert.Equal("Microsoft Windows", detail.SignerCommonName);
    }

    [Fact]
    public async Task LiveFeedWithDatabaseRemainsReadOnly()
    {
        var feed = new WindowsProcessFeed(database: Db, matcher: Matcher);
        await using var stream = feed.WatchAsync().GetAsyncEnumerator();
        Assert.True(await stream.MoveNextAsync());
        var rows = stream.Current.Rows;
        Assert.All(rows, row => Assert.False(row.CanClose));
        Assert.Contains(rows, row => row.ProcessId == Environment.ProcessId);
    }
}
