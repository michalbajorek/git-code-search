using GitCodeSearch.Model;
using GitCodeSearch.Search;
using GitCodeSearch.Search.Index;
using GitCodeSearch.Search.Provider;
using GitCodeSearch.Search.Result;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Tests;

public class TrigramTests
{
    [Fact]
    public void CollectsEachTrigramOnceWithLetterCaseFolded()
    {
        var collector = new Trigrams.Collector();

        var keys = collector.Collect("abcABCabc"u8).ToHashSet();

        Assert.Equal(new HashSet<int> { Key("abc"), Key("bca"), Key("cab") }, keys);
    }

    [Fact]
    public void ForgetsTheTrigramsOfTheFileBefore()
    {
        var collector = new Trigrams.Collector();
        collector.Collect("xyz"u8);

        Assert.Equal([Key("xyz")], collector.Collect("xyz"u8));
    }

    [Fact]
    public void LeavesOutTrigramsWithBytesBeyondAsciiWhenAskedTo()
    {
        var keys = new HashSet<int>();

        Trigrams.AddKeys(Encoding.UTF8.GetBytes("abcą"), keys, asciiOnly: true);

        Assert.Equal(new HashSet<int> { Key("abc") }, keys);
    }

    [Fact]
    public void EncodesAndDecodesPostingLists()
    {
        int[] ids = [0, 1, 5, 200, 70_000, 5_000_000];
        var writer = new ArrayBufferWriter<byte>();

        PostingLists.Encode(ids, writer);

        Assert.Equal(ids, PostingLists.Decode(writer.WrittenSpan));
    }

    [Fact]
    public void IntersectsPostingLists()
    {
        Assert.Equal([2, 7], PostingLists.Intersect([1, 2, 5, 7], [2, 3, 7, 9]));
    }

    [Theory]
    [InlineData("OldLogger", "OldLogger")]
    [InlineData(@"Old\w+Logger", "Old|Logger")]
    [InlineData(@"new Foo\(", "new Foo(")]
    [InlineData("colou?r", "colo|r")]
    [InlineData("ab*c", "a|c")]
    [InlineData("abc+d", "abc|d")]
    [InlineData("ab{2,3}c", "a|c")]
    [InlineData("a{b", "|b")]
    [InlineData("^start.*end$", "start|end")]
    [InlineData("pre(fix|post)suf", "pre|suf")]
    [InlineData("x[a-z]y", "x|y")]
    [InlineData("x[]a]y", "x|y")]
    [InlineData("x[[:alpha:]]y", "x|y")]
    [InlineData(@"\bword\b", "word")]
    [InlineData("(?:abc)def", "def")]
    public void FindsTheTextEveryMatchOfARegexContains(string pattern, string expected)
    {
        var literals = TrigramQuery.GetRegexLiterals(pattern);

        Assert.NotNull(literals);
        Assert.Equal(expected.Split('|').Where(s => s.Length > 0), literals);
    }

    [Theory]
    [InlineData("abc|def")]
    [InlineData("(?i)abc")]
    [InlineData("(?x)a b c")]
    [InlineData(@"\x41BC")]
    [InlineData(@"\p{L}abc")]
    [InlineData(@"(abc)\1")]
    [InlineData(@"\Qa.b\E")]
    [InlineData("(abc")]
    [InlineData("abc)")]
    [InlineData("[abc")]
    public void GivesUpOnARegexItDoesNotUnderstand(string pattern)
    {
        Assert.Null(TrigramQuery.GetRegexLiterals(pattern));
    }

    [Theory]
    [InlineData("ab", false)]
    [InlineData(".*", true)]
    [InlineData("a\nbcd", false)]
    public void CannotNarrowASearchWithoutTrigrams(string expression, bool isRegex)
    {
        Assert.Null(TrigramQuery.GetRequiredTrigrams(expression, isRegex, isCaseSensitive: true));
    }

    [Fact]
    public void LeavesOutLettersWithAnotherUnicodeFormWhenIgnoringCaseOfTextBeyondAscii()
    {
        var trigrams = TrigramQuery.GetRequiredTrigrams("ask ąę abc", isRegex: false, isCaseSensitive: false);

        Assert.NotNull(trigrams);
        Assert.Contains(Key("abc"), trigrams);
        Assert.DoesNotContain(Key("ask"), trigrams);
    }

    private static int Key(string text) => Trigrams.Key((byte)text[0], (byte)text[1], (byte)text[2]);
}

public sealed class SearchIndexTests : IDisposable
{
    private readonly TemporaryGitRepository repository_ = new();
    private readonly SearchIndexService service_;
    private readonly CancellationTokenSource timeout_ = new(TestData.GitTimeout);

    public SearchIndexTests()
    {
        service_ = new SearchIndexService(Path.Combine(repository_.RootDirectory, "index"), maxFileSize: 200);

        repository_.Commit("a.cs", "class OldLogger {}\nvar log = new OldLogger();\n");
        repository_.Commit("b.txt", "nothing here\nold logger with a space\n");
        Directory.CreateDirectory(Path.Combine(repository_.Path, "dir"));
        repository_.Commit("dir/c.cs", "OLDLOGGER shouts\n");
        repository_.Commit("big.txt", new string('x', 300) + "\nOldLogger in a large file\n");
        repository_.Commit("zażółć.txt", "zażółć OldLogger\n");

        byte[] binary = [.. "OldLogger"u8, 0, 1, 2, 3];
        File.WriteAllBytes(Path.Combine(repository_.Path, "image.bin"), binary);
        repository_.RunGit("add", "--", "image.bin");
        repository_.CommitStaged("Add image.bin");
    }

    private CancellationToken Token => timeout_.Token;

    private FileContentSearchQuery Query(string expression, bool isCaseSensitive = false, bool isRegex = false, bool isWholeWord = false,
        string pattern = "*", Branch? branch = null) =>
        TestData.FileContentQuery(expression, pattern, branch, isCaseSensitive, isRegex, isWholeWord, repository_.Repository);

    private Task UpdateAsync(string? branch = null) => service_.GetIndex(repository_.Repository).UpdateAsync(branch, Token);

    [Theory]
    [InlineData("OldLogger", false, false, false, "*")]
    [InlineData("OldLogger", true, false, false, "*")]
    [InlineData("logger", false, false, true, "*")]
    [InlineData(@"new Old\w+\(", false, true, false, "*")]
    [InlineData("OldLogger", false, false, false, "*.cs")]
    [InlineData("OldLogger", false, false, false, "dir")]
    [InlineData("zażółć", true, false, false, "*")]
    [InlineData("zażółć OldLogger", false, false, false, "*")]
    [InlineData("nowhere at all", false, false, false, "*")]
    public async Task FindsWhatASearchOfAllFilesFinds(string expression, bool isCaseSensitive, bool isRegex, bool isWholeWord, string pattern)
    {
        await UpdateAsync();
        var query = Query(expression, isCaseSensitive, isRegex, isWholeWord, pattern);

        var indexed = await SearchIndexedAsync(query);

        Assert.NotNull(indexed);
        Assert.Equal(await SearchAllAsync(query), indexed);
    }

    [Fact]
    public async Task SearchesOnlyTheFilesWhichMayMatchAndThoseNotIndexed()
    {
        await UpdateAsync();

        var providers = await IndexedSearch.CreateProvidersAsync(service_, Query("OldLogger", isCaseSensitive: true), Token, IndexedSearch.Limits.None);

        Assert.NotNull(providers);
        var files = providers.SelectMany(p => p.Pathspecs!).Select(p => p.Replace(":(literal)", "", StringComparison.Ordinal)).Order(StringComparer.Ordinal);
        Assert.Equal(["a.cs", "big.txt", "dir/c.cs", "image.bin", "zażółć.txt"], files);
    }

    [Fact]
    public async Task SearchesTheChangesOfTheWorkingTree()
    {
        await UpdateAsync();
        File.WriteAllText(Path.Combine(repository_.Path, "a.cs"), "nothing\n");
        File.WriteAllText(Path.Combine(repository_.Path, "b.txt"), "OldLogger added\n");
        File.WriteAllText(Path.Combine(repository_.Path, "new.cs"), "new OldLogger\n");
        repository_.RunGit("add", "--", "new.cs");
        repository_.RunGit("rm", "--quiet", "--", "zażółć.txt");
        // not tracked: git grep does not search it
        File.WriteAllText(Path.Combine(repository_.Path, "untracked.cs"), "OldLogger\n");
        var query = Query("OldLogger");

        var indexed = await SearchIndexedAsync(query);

        Assert.Equal(await SearchAllAsync(query), indexed);
        Assert.Contains(indexed!, r => r.StartsWith("b.txt:", StringComparison.Ordinal));
        Assert.Contains(indexed!, r => r.StartsWith("new.cs:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SearchesABranch()
    {
        repository_.RunGit("branch", "other");
        repository_.Commit("a.cs", "OldLogger only on the current branch\n");
        var branch = new Branch("other");
        await UpdateAsync("other");
        var query = Query("OldLogger", branch: branch);

        var indexed = await SearchIndexedAsync(query);

        Assert.NotNull(indexed);
        Assert.Equal(await SearchAllAsync(query), indexed);
        Assert.Contains(indexed, r => r.StartsWith("a.cs:2:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LeavesTheSearchToGitWhenTheIndexIsBehind()
    {
        await UpdateAsync();
        repository_.Commit("d.cs", "OldLogger\n");

        Assert.Null(await IndexedSearch.CreateProvidersAsync(service_, Query("OldLogger"), Token, IndexedSearch.Limits.None));
    }

    [Fact]
    public async Task LeavesTheSearchToGitWithoutTrigrams()
    {
        await UpdateAsync();

        Assert.Null(await IndexedSearch.CreateProvidersAsync(service_, Query("Ol"), Token, IndexedSearch.Limits.None));
    }

    [Fact]
    public async Task LeavesTheSearchToGitInASmallRepository()
    {
        await UpdateAsync();

        Assert.Null(await IndexedSearch.CreateProvidersAsync(service_, Query("OldLogger"), Token, IndexedSearch.Limits.None with { MinFiles = 100 }));
    }

    [Fact]
    public async Task LeavesTheSearchToGitWhenMostFilesMayMatch()
    {
        await UpdateAsync();

        Assert.Null(await IndexedSearch.CreateProvidersAsync(service_, Query("OldLogger"), Token, IndexedSearch.Limits.None with { MaxShare = 0.25 }));
        Assert.NotNull(await IndexedSearch.CreateProvidersAsync(service_, Query("OldLogger"), Token, IndexedSearch.Limits.None with { MaxShare = 0.9 }));
    }

    [Fact]
    public async Task IndexesOnlyTheNewBlobsOfACommit()
    {
        await UpdateAsync();
        repository_.Commit("d.cs", "OldLogger\n");

        await UpdateAsync();

        Assert.Equal(1, service_.GetIndex(repository_.Repository).LastUpdateBlobCount);
        var query = Query("OldLogger");
        Assert.Equal(await SearchAllAsync(query), await SearchIndexedAsync(query));
    }

    [Fact]
    public async Task KeepsTheIndexWhenOpenedAgain()
    {
        await UpdateAsync();
        string commit = service_.GetIndex(repository_.Repository).GetIndexedCommit(RepositoryIndex.Head)!;
        service_.Dispose();

        using var reopened = new SearchIndexService(service_.RootDirectory, maxFileSize: 200);
        var index = reopened.GetIndex(repository_.Repository);

        Assert.Equal(commit, index.GetIndexedCommit(RepositoryIndex.Head));
        Assert.NotNull(index.FindCandidatePaths(RepositoryIndex.Head, commit, TrigramQuery.GetRequiredTrigrams("OldLogger", false, false)!));
    }

    [Fact]
    public async Task SearchesTheRealContentOfAFileKeptInGitLfs()
    {
        // a clean filter like that of LFS: the blob is a pointer, the working tree has the content, and git diff sees no change
        repository_.RunGit("config", "filter.fake-lfs.clean", "cat >/dev/null; printf 'version https://git-lfs.github.com/spec/v1\\noid sha256:0123\\nsize 42\\n'");
        repository_.RunGit("config", "filter.fake-lfs.smudge", "cat");
        repository_.Commit(".gitattributes", "data.txt filter=fake-lfs\n");
        repository_.Commit("data.txt", "OldLogger in the real content\n");
        await UpdateAsync();
        var query = Query("OldLogger");

        var indexed = await SearchIndexedAsync(query);

        Assert.Equal(await SearchAllAsync(query), indexed);
        Assert.Contains(indexed!, r => r.StartsWith("data.txt:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FindsNothingIndexedInAClosedIndex()
    {
        await UpdateAsync();
        var index = service_.GetIndex(repository_.Repository);
        string commit = index.GetIndexedCommit(RepositoryIndex.Head)!;

        index.Dispose();

        // a search still holding it reads all files instead of finding no candidates
        Assert.Null(index.FindCandidatePaths(RepositoryIndex.Head, commit, TrigramQuery.GetRequiredTrigrams("OldLogger", false, false)!));
    }

    [Fact]
    public async Task RebuildsAnIndexWhichCannotBeRead()
    {
        await UpdateAsync();
        string directory = service_.GetDirectory(repository_.Repository);

        service_.Rebuild(repository_.Repository);

        Assert.False(Directory.Exists(directory));
        Assert.Null(service_.GetIndex(repository_.Repository).GetIndexedCommit(RepositoryIndex.Head));
    }

    [Fact]
    public async Task IndexesTheQueuedRepositoriesInTheBackground()
    {
        var index = service_.GetIndex(repository_.Repository);
        service_.Start();

        service_.Enqueue(repository_.Repository);

        while (index.GetIndexedCommit(RepositoryIndex.Head) == null || service_.PendingCount > 0)
            await Task.Delay(20, Token);

        await service_.StopAsync();
        Assert.Equal(0, service_.PendingCount);
        Assert.NotNull(await SearchIndexedAsync(Query("OldLogger")));
    }

    [Fact]
    public void QueuesNothingBeforeTheWorkStarts()
    {
        service_.Enqueue(repository_.Repository);

        Assert.Equal(0, service_.PendingCount);
    }

    [Theory]
    [InlineData(512, "0.5 kB")]
    [InlineData(3 * 1024 * 1024, "3 MB")]
    [InlineData(1536L * 1024 * 1024, "1.5 GB")]
    public void FormatsTheSizeOfTheIndex(long bytes, string expected)
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;

        try
        {
            Assert.Equal(expected, ViewModels.SearchIndexViewModel.FormatSize(bytes));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public async Task DeletesTheIndexes()
    {
        await UpdateAsync();
        Assert.True(service_.GetSize() > 0);

        service_.DeleteAll();

        Assert.Equal(0, service_.GetSize());
        Assert.False(Directory.Exists(service_.RootDirectory));
    }

    private async Task<List<string>> SearchAllAsync(FileContentSearchQuery query) =>
        await CollectAsync([new FileContentSearchProvider(query)]);

    private async Task<List<string>?> SearchIndexedAsync(FileContentSearchQuery query)
    {
        var providers = await IndexedSearch.CreateProvidersAsync(service_, query, Token, IndexedSearch.Limits.None);
        return providers == null ? null : await CollectAsync(providers);
    }

    private async Task<List<string>> CollectAsync(IEnumerable<ISearchProvider> providers)
    {
        var results = new List<string>();

        foreach (var provider in providers)
        {
            await foreach (var result in SearchEngine.SearchAsync(provider, Token))
            {
                results.Add(result switch
                {
                    FileContentSearchResult r => $"{r.Path}:{r.Line}:{r.Column}:{r.Length}:{r.Text}",
                    BinaryFileSearchResult r => $"binary {r.Path}",
                    _ => result.GetType().Name,
                });
            }
        }

        return results;
    }

    public void Dispose()
    {
        service_.Dispose();
        timeout_.Dispose();
        repository_.Dispose();
    }
}
