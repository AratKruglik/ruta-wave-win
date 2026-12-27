using System.Text;
using RutaWave.App.Auth;
using Xunit;

namespace RutaWave.App.Tests;

public sealed class DpapiSessionStoreTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _sessionPath;
    private readonly DpapiSessionStore _store;

    public DpapiSessionStoreTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"RutaWave.DpapiTests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
        _sessionPath = Path.Combine(_tempDirectory, "session.bin");
        _store = new DpapiSessionStore(_sessionPath);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    [Fact]
    public void MissingFileReturnsNull()
    {
        Assert.False(File.Exists(_sessionPath));
        Assert.Null(_store.Read());
    }

    [Fact]
    public void RoundTripEncryptsAndRestoresPayload()
    {
        byte[] payload = Encoding.UTF8.GetBytes("[{\"name\":\"SAPISID\",\"value\":\"secret-test-value\"}]");

        _store.Write(payload);

        Assert.True(File.Exists(_sessionPath));
        byte[] onDisk = File.ReadAllBytes(_sessionPath);
        Assert.NotEqual(payload, onDisk);
        Assert.Equal(payload, _store.Read());
    }

    [Fact]
    public void WriteOverwritesExistingFile()
    {
        byte[] first = Encoding.UTF8.GetBytes("first-payload");
        byte[] second = Encoding.UTF8.GetBytes("second-payload");

        _store.Write(first);
        _store.Write(second);

        Assert.Equal(second, _store.Read());
    }

    [Fact]
    public void CorruptFileReturnsNullAndDeletesFile()
    {
        File.WriteAllBytes(_sessionPath, [0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x02, 0x03]);

        Assert.Null(_store.Read());
        Assert.False(File.Exists(_sessionPath));
    }

    [Fact]
    public void DeleteRemovesFileAndIsIdempotent()
    {
        _store.Write([1, 2, 3, 4]);
        Assert.True(File.Exists(_sessionPath));

        _store.Delete();
        Assert.False(File.Exists(_sessionPath));

        // Second delete on missing file should not throw.
        _store.Delete();
        Assert.False(File.Exists(_sessionPath));
    }
}
