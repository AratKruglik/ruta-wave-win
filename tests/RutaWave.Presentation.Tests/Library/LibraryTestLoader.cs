using RutaWave.Music.Catalog;
using RutaWave.Music.Library;
using RutaWave.Presentation.Library;

namespace RutaWave.Presentation.Tests.Library;

internal static class LibraryTestLoader
{
    /// <summary>Empty answers; every change succeeds.</summary>
    public static LibraryLoader Stub { get; } = new(
        (_, _) => Task.FromResult(new LibraryPage([], [], new Page<MusicItem>([], null))),
        (_, _) => Task.FromResult(new LibraryPage([], [], new Page<MusicItem>([], null))),
        (_, _) => Task.FromResult(new Page<MusicItem>([], null)),
        _ => Task.FromResult<Music.SharedKernel.EquatableList<HistoryDay>>([]),
        _ => Task.FromResult(new Page<Episode>([], null)),
        (_, _) => Task.FromResult(new Page<Episode>([], null)),
        _ => Task.FromResult(new Page<Artist>([], null)),
        (_, _) => Task.FromResult(new Page<Artist>([], null)),
        (_, _) => Task.CompletedTask);
}
