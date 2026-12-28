using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Music.SharedKernel;
using Xunit;

namespace RutaWave.Music.Tests.Library;

public class LibraryServiceTests
{
    private sealed class FailureException : Exception;

    private sealed class ClassifiedException(RemoteFailure remoteFailure) : Exception, IClassifiedFailure
    {
        public RemoteFailure RemoteFailure { get; } = remoteFailure;
    }

    public enum Stage
    {
        Loading,
        Rating,
        Queued,
    }

    [Fact]
    public void AFailedRatingRestoresThePreviousOneAndSaysSo()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        List<LibraryNotice> notices = [];
        LibraryService library = new(
            isSignedIn: () => true,
            rate: (_, _) => throw new FailureException())
        {
            OnNotice = notices.Add,
        };
        library.Rate(VideoId.Create("a"), Rating.Like);
        Assert.Equal(Rating.Like, library.RowRatings[VideoId.Create("a")]);
        ctx.WaitUntil(() => notices.Count > 0);
        Assert.False(library.RowRatings.ContainsKey(VideoId.Create("a")));
        Assert.Equal([new LibraryNotice.RatingFailed()], notices);
    }

    [Fact]
    public void AGuestCannotRate()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        LibraryService library = new(
            isSignedIn: () => false,
            rate: (_, _) => throw new InvalidOperationException("must not rate"));
        library.Rate(VideoId.Create("a"), Rating.Like);
        library.RateAll(Rating.Like, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>([VideoId.Create("a")]))));
        ctx.Drain();
        Assert.Empty(library.RowRatings);
    }

    [Fact]
    public void RateAllCountsWhatWentThrough()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        List<LibraryNotice> notices = [];
        LibraryService library = new(
            isSignedIn: () => true,
            rate: (id, _) => id.RawValue == "bad" ? Task.FromException(new FailureException()) : Task.CompletedTask)
        {
            OnNotice = notices.Add,
        };
        library.RateAll(Rating.Dislike, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>([VideoId.Create("a"), VideoId.Create("bad"), VideoId.Create("c")]))));
        ctx.WaitUntil(() => notices.Count > 0);
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Dislike, Done: 2, Total: 3, Shortfall: null)], notices);
        Assert.Equal(
            new Dictionary<VideoId, Rating> { [VideoId.Create("a")] = Rating.Dislike, [VideoId.Create("c")] = Rating.Dislike },
            library.RowRatings);
    }

    [Fact]
    public void ARunThatFaultedDoesNotStopTheNextOne()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        List<LibraryNotice> notices = [];
        LibraryService library = new(isSignedIn: () => true, rate: (_, _) => Task.CompletedTask)
        {
            OnNotice = _ => throw new FailureException(),
        };
        library.RateAll(Rating.Like, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>([VideoId.Create("a")]))));
        ctx.Drain();
        library.OnNotice = notices.Add;
        library.RateAll(Rating.Like, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>([VideoId.Create("b")]))));
        ctx.Drain();
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Like, Done: 1, Total: 1, Shortfall: null)], notices);
    }

    [Fact]
    public void AResetDropsRatingsAndALateFailure()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        List<LibraryNotice> notices = [];
        TaskCompletionSource? fail = null;
        LibraryService library = new(
            isSignedIn: () => true,
            rate: async (_, _) =>
            {
                fail = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                await fail.Task;
                throw new FailureException();
            })
        {
            OnNotice = notices.Add,
        };
        library.Rate(VideoId.Create("a"), Rating.Like);
        Assert.True(ctx.WaitUntil(() => fail is not null));
        library.Reset();
        fail!.SetResult();
        ctx.Drain();
        Assert.Empty(library.RowRatings);
        Assert.Empty(notices);
    }

    [Fact]
    public void RowsAreToldWhenARatingChanges()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        LibraryService library = new(
            isSignedIn: () => true,
            rate: (_, _) => Task.CompletedTask);
        bool changed = false;
        library.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(LibraryService.RowRatings))
            {
                changed = true;
            }
        };
        library.Rate(VideoId.Create("a"), Rating.Like);
        Assert.True(changed);
    }

    [Fact]
    public void AnIncompleteListIsReportedEvenWhenSomeRatingsFail()
    {
        IReadOnlyList<LibraryNotice> notices = NoticesAfterRatingAll(
            new RateAllList(new EquatableList<VideoId>([VideoId.Create("a"), VideoId.Create("bad")]), IsComplete: false),
            id => id.RawValue == "bad" ? Task.FromException(new FailureException()) : Task.CompletedTask);
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Like, Done: 1, Total: 2, Shortfall: RateAllShortfall.IncompleteList)], notices);
    }

    [Fact]
    public void ARateLimitOnAnIncompleteListKeepsBothReasons()
    {
        IReadOnlyList<LibraryNotice> notices = NoticesAfterRatingAll(
            new RateAllList(new EquatableList<VideoId>([VideoId.Create("a"), VideoId.Create("b")]), IsComplete: false),
            _ => Task.FromException(new ClassifiedException(RemoteFailure.RateLimited)));
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Like, Done: 0, Total: 2, Shortfall: RateAllShortfall.RateLimitedIncompleteList)], notices);
    }

    [Fact]
    public void A401ThatCouldNotEndTheSessionStopsWithTheCount()
    {
        IReadOnlyList<LibraryNotice> notices = NoticesAfterRatingAll(
            new RateAllList(new EquatableList<VideoId>([VideoId.Create("a"), VideoId.Create("b"), VideoId.Create("c")])),
            id => id.RawValue switch
            {
                "b" => Task.FromException(new ClassifiedException(RemoteFailure.Unauthorized)),
                "c" => throw new InvalidOperationException("must have stopped"),
                _ => Task.CompletedTask,
            });
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Like, Done: 1, Total: 3, Shortfall: null)], notices);
    }

    [Theory]
    [InlineData(RemoteFailure.Unauthorized, true)]
    [InlineData(RemoteFailure.SessionEnded, false)]
    public void AListThatCannotBeReadRatesNothing(RemoteFailure failure, bool expectsRatingFailed)
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        List<LibraryNotice> notices = [];
        LibraryService library = new(
            isSignedIn: () => true,
            rate: (_, _) => throw new InvalidOperationException("must not rate"))
        {
            OnNotice = notices.Add,
        };
        library.RateAll(Rating.Like, () => Task.FromException<RateAllList>(new ClassifiedException(failure)));
        ctx.Drain();
        LibraryNotice[] expected = expectsRatingFailed ? [new LibraryNotice.RatingFailed()] : [];
        Assert.Equal(expected, notices);
    }

    [Fact]
    public void AnEmptyListShowsNothing()
    {
        Assert.Empty(NoticesAfterRatingAll(new RateAllList(new EquatableList<VideoId>([])), _ => Task.CompletedTask));
    }

    [Fact]
    public void AReplacedRunWhoseRequestFailsStaysQuiet()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        List<LibraryNotice> notices = [];
        TaskCompletionSource? held = null;
        LibraryService library = new(
            isSignedIn: () => true,
            rate: async (id, _) =>
            {
                if (id.RawValue != "old")
                {
                    return;
                }

                held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                await held.Task;
                throw new ClassifiedException(RemoteFailure.RateLimited);
            })
        {
            OnNotice = notices.Add,
        };
        library.RateAll(Rating.Like, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>([VideoId.Create("old")]))));
        Assert.True(ctx.WaitUntil(() => held is not null));
        library.RateAll(Rating.Dislike, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>([VideoId.Create("old2")]))));
        held!.SetResult();
        ctx.WaitUntil(() => notices.Count > 0);
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Dislike, Done: 1, Total: 1, Shortfall: null)], notices);
        Assert.Equal(new Dictionary<VideoId, Rating> { [VideoId.Create("old2")] = Rating.Dislike }, library.RowRatings);
    }

    [Fact]
    public void ARatingRejectedWithTheSessionRollsBackQuietly()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        List<LibraryNotice> notices = [];
        LibraryService library = new(
            isSignedIn: () => true,
            rate: (_, _) => Task.FromException(new ClassifiedException(RemoteFailure.SessionEnded)))
        {
            OnNotice = notices.Add,
        };
        library.Rate(VideoId.Create("a"), Rating.Like);
        Assert.True(ctx.WaitUntil(() => library.RowRatings.Count == 0));
        Assert.Empty(library.RowRatings);
        Assert.Empty(notices);
    }

    [Theory]
    [InlineData(Stage.Loading, true)]
    [InlineData(Stage.Loading, false)]
    [InlineData(Stage.Rating, true)]
    [InlineData(Stage.Rating, false)]
    [InlineData(Stage.Queued, true)]
    [InlineData(Stage.Queued, false)]
    public void AnAccountThatGoesAwayMidRunSendsAndSaysNothingMore(Stage stage, bool resets)
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        bool signedIn = true;
        List<LibraryNotice> notices = [];
        List<VideoId> rated = [];
        TaskCompletionSource? held = null;
        LibraryService library = new(
            isSignedIn: () => signedIn,
            rate: async (id, _) =>
            {
                rated.Add(id);
                if (id.RawValue == "a" && stage != Stage.Loading)
                {
                    held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await held.Task;
                }
            })
        {
            OnNotice = notices.Add,
        };
        library.RateAll(
            Rating.Like,
            async () =>
            {
                if (stage == Stage.Loading)
                {
                    held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await held.Task;
                }

                return new RateAllList(new EquatableList<VideoId>([VideoId.Create("a"), VideoId.Create("b")]));
            });
        Assert.True(ctx.WaitUntil(() => held is not null));
        if (stage == Stage.Queued)
        {
            library.RateAll(Rating.Dislike, () => throw new InvalidOperationException("a run queued for the old account must not load"));
        }

        if (resets)
        {
            library.Reset();
        }
        else
        {
            signedIn = false;
        }

        held!.SetResult();
        ctx.Drain();
        signedIn = true;
        // Runs wait for the one before, so the sentinel's notice proves the old ones are over.
        library.RateAll(Rating.Like, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>([VideoId.Create("sentinel")]))));
        Assert.True(ctx.WaitUntil(() => notices.Count > 0));
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Like, Done: 1, Total: 1, Shortfall: null)], notices);
        VideoId[] expectedRated = stage == Stage.Loading ? [VideoId.Create("sentinel")] : [VideoId.Create("a"), VideoId.Create("sentinel")];
        Assert.Equal(expectedRated, rated);
        Assert.Equal(new Dictionary<VideoId, Rating> { [VideoId.Create("sentinel")] = Rating.Like }, library.RowRatings);
    }

    [Theory]
    [InlineData(Stage.Loading, true)]
    [InlineData(Stage.Loading, false)]
    [InlineData(Stage.Rating, true)]
    [InlineData(Stage.Rating, false)]
    public void AChannelSwitchBeforeTheResetSendsAndSaysNothingMore(Stage stage, bool fails)
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        string? channel = "old";
        List<LibraryNotice> notices = [];
        List<VideoId> rated = [];
        TaskCompletionSource? held = null;
        LibraryService library = new(
            isSignedIn: () => true,
            pageId: () => channel,
            rate: async (id, _) =>
            {
                rated.Add(id);
                if (id.RawValue == "a" && stage == Stage.Rating)
                {
                    held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await held.Task;
                    if (fails)
                    {
                        throw new FailureException();
                    }
                }
            })
        {
            OnNotice = notices.Add,
        };
        library.RateAll(
            Rating.Like,
            async () =>
            {
                if (stage == Stage.Loading)
                {
                    held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await held.Task;
                    if (fails)
                    {
                        throw new FailureException();
                    }
                }

                return new RateAllList(new EquatableList<VideoId>([VideoId.Create("a"), VideoId.Create("b")]));
            });
        Assert.True(ctx.WaitUntil(() => held is not null));
        channel = "new";
        held!.SetResult();
        // No second run here: it would cancel this one and hide a missing channel check.
        ctx.Drain();
        Assert.Empty(notices);
        Assert.Empty(library.RowRatings);
        VideoId[] expectedRated = stage == Stage.Loading ? [] : [VideoId.Create("a")];
        Assert.Equal(expectedRated, rated);
    }

    [Fact]
    public void ASingleRatingIsNotSentToTheChannelSwitchedToBeforeItStarted()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        string? channel = "old";
        List<VideoId> rated = [];
        LibraryService library = new(
            isSignedIn: () => true,
            pageId: () => channel,
            rate: (id, _) =>
            {
                rated.Add(id);
                return Task.CompletedTask;
            });
        library.Rate(VideoId.Create("a"), Rating.Like);
        channel = "new";
        library.Rate(VideoId.Create("sentinel"), Rating.Like);
        Assert.True(ctx.WaitUntil(() => rated.Count > 0));
        ctx.Drain();
        Assert.Equal([VideoId.Create("sentinel")], rated);
    }

    [Fact]
    public void ARunReplacedBeforeItStartedNeverLoads()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        List<LibraryNotice> notices = [];
        List<VideoId> rated = [];
        TaskCompletionSource? held = null;
        LibraryService library = new(
            isSignedIn: () => true,
            rate: async (id, _) =>
            {
                rated.Add(id);
                if (id.RawValue == "a1")
                {
                    held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    await held.Task;
                }
            })
        {
            OnNotice = notices.Add,
        };
        library.RateAll(Rating.Like, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>([VideoId.Create("a1"), VideoId.Create("a2")]))));
        Assert.True(ctx.WaitUntil(() => held is not null));
        library.RateAll(Rating.Dislike, () => throw new InvalidOperationException("replaced while queued"));
        library.RateAll(Rating.Like, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>([VideoId.Create("c")]))));
        ctx.Drain();
        Assert.Equal([VideoId.Create("a1")], rated);
        held!.SetResult();
        Assert.True(ctx.WaitUntil(() => notices.Count > 0));
        Assert.Equal([VideoId.Create("a1"), VideoId.Create("c")], rated);
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Like, Done: 1, Total: 1, Shortfall: null)], notices);
        Assert.Equal(new Dictionary<VideoId, Rating> { [VideoId.Create("c")] = Rating.Like }, library.RowRatings);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(500, 499)]
    public void ARateLimitOnACutListKeepsTheFullSize(int failingAt, int done)
    {
        int attempts = 0;
        List<VideoId> ids = [.. Enumerable.Range(0, 3000).Select(i => VideoId.Create($"v{i}"))];
        IReadOnlyList<LibraryNotice> notices = NoticesAfterRatingAll(
            new RateAllList(new EquatableList<VideoId>(ids)),
            _ =>
            {
                attempts++;
                return attempts == failingAt
                    ? Task.FromException(new ClassifiedException(RemoteFailure.RateLimited))
                    : Task.CompletedTask;
            });
        Assert.Equal(failingAt, attempts);
        Assert.Equal([new LibraryNotice.RatedAll(Rating.Like, Done: done, Total: 3000, Shortfall: RateAllShortfall.RateLimited)], notices);
    }

    [Fact]
    public void ASingleRatingWhoseSessionCouldNotEndStillSaysSo()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        List<LibraryNotice> notices = [];
        LibraryService library = new(
            isSignedIn: () => true,
            rate: (_, _) => Task.FromException(new ClassifiedException(RemoteFailure.Unauthorized)))
        {
            OnNotice = notices.Add,
        };
        library.Rate(VideoId.Create("a"), Rating.Like);
        ctx.WaitUntil(() => notices.Count > 0);
        Assert.Equal([new LibraryNotice.RatingFailed()], notices);
        Assert.Empty(library.RowRatings);
    }

    private static List<LibraryNotice> NoticesAfterRatingAll(RateAllList list, Func<VideoId, Task> rate)
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        List<LibraryNotice> notices = [];
        LibraryService library = new(
            isSignedIn: () => true,
            rate: (id, _) => rate(id))
        {
            OnNotice = notices.Add,
        };
        library.RateAll(Rating.Like, () => Task.FromResult(list));
        ctx.WaitUntil(() => notices.Count > 0);
        return notices;
    }
}

/// <summary>Each request waits until the test answers it, so the answer order is the test's choice.</summary>
internal sealed class HeldRatings
{
    private readonly List<TaskCompletionSource<bool>> _held = [];

    public int Count => _held.Count;

    public LibraryService CreateLibrary(Func<string?>? pageId = null) =>
        new(
            isSignedIn: () => true,
            pageId: pageId,
            rate: async (_, _) =>
            {
                TaskCompletionSource<bool> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
                _held.Add(tcs);
                if (!await tcs.Task)
                {
                    throw new InvalidOperationException("failed");
                }
            });

    public void WaitFor(SingleThreadedContext ctx, int requests)
    {
        Assert.True(ctx.WaitUntil(() => Count >= requests));
        Assert.Equal(requests, Count);
    }

    public void Answer(SingleThreadedContext ctx, int request, bool succeeds)
    {
        Assert.InRange(request, 0, _held.Count - 1);
        _held[request].SetResult(succeeds);
        ctx.Drain();
    }
}

public class LibraryServiceOverlappingRatingTests
{
    [Fact]
    public void AnOlderFailureAfterANewerSuccessChangesNothing()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        HeldRatings server = new();
        LibraryService library = server.CreateLibrary();
        List<LibraryNotice> notices = [];
        library.OnNotice = notices.Add;
        library.Rate(VideoId.Create("a"), Rating.Indifferent);
        library.Rate(VideoId.Create("a"), Rating.Like);
        server.WaitFor(ctx, 2);
        server.Answer(ctx, 1, succeeds: true);
        server.Answer(ctx, 0, succeeds: false);
        Assert.Equal(Rating.Like, library.RowRatings[VideoId.Create("a")]);
        Assert.Empty(notices);
    }

    [Theory]
    [InlineData(0, 1, null)]
    [InlineData(1, 0, null)]
    [InlineData(0, 1, Rating.Like)]
    [InlineData(1, 0, Rating.Like)]
    public void WhenBothFailTheConfirmedRatingReturns(int firstAnswer, int secondAnswer, Rating? confirmed)
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        HeldRatings server = new();
        LibraryService library = server.CreateLibrary();
        List<LibraryNotice> notices = [];
        library.OnNotice = notices.Add;
        int first = 0;
        if (confirmed is Rating confirmedValue)
        {
            library.Rate(VideoId.Create("a"), confirmedValue);
            server.WaitFor(ctx, 1);
            server.Answer(ctx, 0, succeeds: true);
            first = 1;
        }

        library.Rate(VideoId.Create("a"), Rating.Indifferent);
        library.Rate(VideoId.Create("a"), Rating.Dislike);
        server.WaitFor(ctx, first + 2);
        server.Answer(ctx, first + firstAnswer, succeeds: false);
        server.Answer(ctx, first + secondAnswer, succeeds: false);
        Rating? actual = library.RowRatings.TryGetValue(VideoId.Create("a"), out Rating r) ? r : null;
        Assert.Equal(confirmed, actual);
        Assert.Equal([new LibraryNotice.RatingFailed()], notices);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANewerFailureReturnsToTheOlderSuccess(bool olderAnswersLast)
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        HeldRatings server = new();
        LibraryService library = server.CreateLibrary();
        List<LibraryNotice> notices = [];
        library.OnNotice = notices.Add;
        library.Rate(VideoId.Create("a"), Rating.Indifferent);
        library.Rate(VideoId.Create("a"), Rating.Like);
        server.WaitFor(ctx, 2);
        if (olderAnswersLast)
        {
            server.Answer(ctx, 1, succeeds: false);
            Assert.False(library.RowRatings.ContainsKey(VideoId.Create("a")));
            server.Answer(ctx, 0, succeeds: true);
        }
        else
        {
            server.Answer(ctx, 0, succeeds: true);
            server.Answer(ctx, 1, succeeds: false);
        }

        Assert.Equal(Rating.Indifferent, library.RowRatings[VideoId.Create("a")]);
        Assert.Equal([new LibraryNotice.RatingFailed()], notices);
    }

    [Fact]
    public void AnswersOutOfOrderKeepTheNewestRating()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        HeldRatings server = new();
        LibraryService library = server.CreateLibrary();
        List<RatingChange> changes = [];
        library.OnRated = changes.Add;
        library.Rate(VideoId.Create("a"), Rating.Indifferent);
        library.Rate(VideoId.Create("a"), Rating.Dislike);
        server.WaitFor(ctx, 2);
        server.Answer(ctx, 1, succeeds: true);
        server.Answer(ctx, 0, succeeds: true);
        Assert.Equal(Rating.Dislike, library.RowRatings[VideoId.Create("a")]);
        Assert.Equal([new RatingChange(VideoId.Create("a"), Previous: null, Rating.Dislike)], changes);
    }

    [Fact]
    public void ABulkAnswerKeepsANewerClick()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        HeldRatings server = new();
        LibraryService library = server.CreateLibrary();
        library.RateAll(Rating.Dislike, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>([VideoId.Create("a")]))));
        server.WaitFor(ctx, 1);
        library.Rate(VideoId.Create("a"), Rating.Like);
        server.WaitFor(ctx, 2);
        server.Answer(ctx, 0, succeeds: true);
        Assert.Equal(Rating.Like, library.RowRatings[VideoId.Create("a")]);
        server.Answer(ctx, 1, succeeds: true);
        Assert.Equal(Rating.Like, library.RowRatings[VideoId.Create("a")]);
    }

    [Fact]
    public void AFailedClickReturnsToTheBulkRating()
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        HeldRatings server = new();
        LibraryService library = server.CreateLibrary();
        library.RateAll(Rating.Dislike, () => Task.FromResult(new RateAllList(new EquatableList<VideoId>([VideoId.Create("a")]))));
        server.WaitFor(ctx, 1);
        library.Rate(VideoId.Create("a"), Rating.Like);
        server.WaitFor(ctx, 2);
        server.Answer(ctx, 0, succeeds: true);
        server.Answer(ctx, 1, succeeds: false);
        Assert.Equal(Rating.Dislike, library.RowRatings[VideoId.Create("a")]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALateSuccessAfterAResetOrChannelSwitchChangesNothing(bool isReset)
    {
        using SingleThreadedContext ctx = SingleThreadedContext.Install();
        HeldRatings server = new();
        string? channel = null;
        LibraryService library = server.CreateLibrary(() => channel);
        library.Rate(VideoId.Create("a"), Rating.Like);
        server.WaitFor(ctx, 1);
        if (isReset)
        {
            library.Reset();
        }
        else
        {
            channel = "brand";
        }

        server.Answer(ctx, 0, succeeds: true);
        if (isReset)
        {
            Assert.Empty(library.RowRatings);
        }

        library.Rate(VideoId.Create("a"), Rating.Dislike);
        server.WaitFor(ctx, 2);
        server.Answer(ctx, 1, succeeds: false);
        Assert.False(library.RowRatings.ContainsKey(VideoId.Create("a")));
    }
}
