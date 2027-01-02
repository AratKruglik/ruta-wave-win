using RutaWave.Presentation.Components;
using Xunit;

namespace RutaWave.Presentation.Tests.Components;

public sealed class ListChangeTests
{
    [Theory]
    [InlineData("abc", "abc", 3, 0, 0)]
    [InlineData("", "abc", 0, 0, 3)]
    [InlineData("abc", "abcde", 3, 0, 2)]
    [InlineData("abcd", "acd", 1, 1, 0)]
    [InlineData("abcd", "axcd", 1, 1, 1)]
    [InlineData("aaa", "aa", 2, 1, 0)]
    [InlineData("aa", "aaa", 2, 0, 1)]
    [InlineData("abc", "", 0, 3, 0)]
    public void OnlyTheMiddleThatDiffersIsReplaced(string before, string after, int start, int removed, int added)
    {
        ListChange change = ListChange.Between([.. before], [.. after]);
        Assert.Equal(new ListChange(start, removed, added), change);
        List<char> list = [.. before];
        list.RemoveRange(change.Start, change.Removed);
        list.InsertRange(change.Start, after.Substring(change.Start, change.Added));
        Assert.Equal(after, string.Concat(list));
    }
}
