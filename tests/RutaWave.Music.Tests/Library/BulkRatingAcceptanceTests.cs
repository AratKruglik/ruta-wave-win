using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.Music.Tests.Library;

public class BulkRatingAcceptanceTests
{
    private sealed class Rejected(RemoteFailure remoteFailure) : Exception, IClassifiedFailure
    {
        public RemoteFailure RemoteFailure { get; } = remoteFailure;
    }

    private sealed class Run
    {
        private TaskCompletionSource? _held;

        public Run()
        {
            Library = new LibraryService(
                isSignedIn: () => true,
                rate: async (id, _) =>
                {
                    Rated.Add(id);
                    int attempt = Rated.Count;
                    if (attempt == HeldAttempt)
                    {
                        await HoldAsync();
                    }

                    if (Failure is { } failure && failure.Attempt == attempt)
                    {
                        throw new Rejected(failure.Kind);
                    }
                });
            Library.OnNotice = notice => Notices.Add(notice);
        }

        public List<VideoId> Rated { get; } = [];

        public List<LibraryNotice> Notices { get; } = [];

        /// <summary>Attempt number (from 1) that fails, and how.</summary>
        public (int Attempt, RemoteFailure Kind)? Failure { get; set; }

        /// <summary>Attempt number that waits for <see cref="Release"/>.</summary>
        public int? HeldAttempt { get; set; }

        public LibraryService Library { get; }

        public bool IsHolding => _held is not null;

        public Task HoldAsync()
        {
            _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return _held.Task;
        }

        public void Release()
        {
            _held?.SetResult();
            _held = null;
        }
    }

    private static List<VideoId> Ids(int count, string prefix = "v") =>
        [.. Enumerable.Range(0, count).Select(i => VideoId.Create($"{prefix}{i}"))];

    /// <summary>AC-3</summary>
    [Fact]
    public void DislikingAListOf3000SendsExactly500AndReportsBothNumbers()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        Run run = new();
        List<VideoId> all = Ids(3000);
        run.Library.RateAll(Rating.Dislike, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>(all))));
        Assert.True(ctx.WaitUntil(() => run.Notices.Count > 0));
        Assert.Equal(all.Take(500), run.Rated);
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Dislike, Done: 500, Total: 3000, Shortfall: null)], run.Notices);
    }

    /// <summary>AC-4: the limit is the same for Like all. That it starts without a confirmation is UI.</summary>
    [Fact]
    public void LikingAListOf501StopsAt500()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        Run run = new();
        run.Library.RateAll(Rating.Like, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>(Ids(501)))));
        Assert.True(ctx.WaitUntil(() => run.Notices.Count > 0));
        Assert.Equal(500, run.Rated.Count);
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Like, Done: 500, Total: 501, Shortfall: null)], run.Notices);
    }

    /// <summary>AC-5: songs repeated across the dropped payloads count once towards the limit and the total.</summary>
    [Fact]
    public void RepeatedSongsAreCountedOnce()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        Run run = new();
        List<VideoId> songs = Ids(501);
        List<VideoId> doubled = [.. songs.SelectMany(static id => new[] { id, id })];
        run.Library.RateAll(Rating.Like, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>(doubled))));
        Assert.True(ctx.WaitUntil(() => run.Notices.Count > 0));
        Assert.Equal(songs.Take(500), run.Rated);
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Like, Done: 500, Total: 501, Shortfall: null)], run.Notices);
    }

    /// <summary>AC-6</summary>
    [Fact]
    public void A429StopsTheRunWithTheCountAndTheReason()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        Run run = new() { Failure = (121, RemoteFailure.RateLimited) };
        run.Library.RateAll(Rating.Like, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>(Ids(500)))));
        Assert.True(ctx.WaitUntil(() => run.Notices.Count > 0));
        Assert.Equal(121, run.Rated.Count);
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Like, Done: 120, Total: 500, Shortfall: RateAllShortfall.RateLimited)], run.Notices);
    }

    /// <summary>AC-7: the sign-in sheet explains it, so there is no result notice.</summary>
    [Fact]
    public void AnEndedSessionStopsTheRunWithoutANotice()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        Run run = new() { Failure = (3, RemoteFailure.SessionEnded) };
        run.Library.RateAll(Rating.Like, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>(Ids(10)))));
        Assert.True(ctx.WaitUntil(() => run.Rated.Count >= 3));
        ctx.Drain();
        Assert.Equal(3, run.Rated.Count);
        Assert.Empty(run.Notices);
    }

    /// <summary>AC-9</summary>
    [Fact]
    public void ANewRunReplacesOneThatIsRating()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        Run run = new() { HeldAttempt = 1 };
        run.Library.RateAll(Rating.Like, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>(Ids(3, "old")))));
        Assert.True(ctx.WaitUntil(() => run.IsHolding));
        run.Library.RateAll(Rating.Dislike, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>([VideoId.Create("new")]))));
        run.Release();
        Assert.True(ctx.WaitUntil(() => run.Notices.Count > 0));
        Assert.Equal([VideoId.Create("old0"), VideoId.Create("new")], run.Rated);
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Dislike, Done: 1, Total: 1, Shortfall: null)], run.Notices);
    }

    /// <summary>AC-9</summary>
    [Fact]
    public void ANewRunReplacesOneThatIsStillLoading()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        Run run = new();
        run.Library.RateAll(
            Rating.Like,
            async () =>
            {
                await run.HoldAsync();
                return new RateAllList(new EquatableList<VideoId>(Ids(3, "old")));
            });
        Assert.True(ctx.WaitUntil(() => run.IsHolding));
        run.Library.RateAll(Rating.Dislike, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>([VideoId.Create("new")]))));
        run.Release();
        Assert.True(ctx.WaitUntil(() => run.Notices.Count > 0));
        Assert.Equal([VideoId.Create("new")], run.Rated);
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Dislike, Done: 1, Total: 1, Shortfall: null)], run.Notices);
    }
}
