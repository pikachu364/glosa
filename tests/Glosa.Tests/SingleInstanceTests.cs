using System.Collections.Concurrent;
using System.IO.Pipes;
using Glosa.App.Services;

namespace Glosa.Tests;

public sealed class SingleInstanceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("glosa-single-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>
    /// A folder of "a" and then a count of arguments no request has, a string of no length
    /// there is, and a request that breaks off.
    /// </summary>
    /// <remarks>
    /// None goes on past where it is refused: on Windows, writing to a pipe closed at the other end throws.
    /// </remarks>
    [Theory]
    [InlineData(new byte[] { 1, 0x61, 0xFF, 0xFF, 0xFF, 0xFF })]
    [InlineData(new byte[] { 1, 0x61, 0xFF, 0xFF, 0xFF, 0x7F })]
    [InlineData(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF })]
    [InlineData(new byte[] { 1 })]
    public void ADamagedRequestDoesNotStopTheNext(byte[] damaged)
    {
        using SingleInstance? first = SingleInstance.Claim(_folder, [], out _);
        Assert.NotNull(first);
        var taken = new BlockingCollection<SingleInstance.Request>();
        first.OnRequest(taken.Add);

        using (var pipe = new NamedPipeClientStream(".", SingleInstance.PipeNameFor(_folder), PipeDirection.InOut,
                                                    PipeOptions.CurrentUserOnly))
        {
            pipe.Connect(5000);
            pipe.Write(damaged);
        }

        // On a thread of its own, as this one holds the mutex and would be given it again.
        bool handedOver = false;
        var later = new Thread(() => SingleInstance.Claim(_folder, ["song.mid"], out handedOver)?.Dispose());
        later.Start();
        later.Join();

        Assert.True(handedOver);
        // Answered just before it is passed on.
        Assert.True(taken.TryTake(out SingleInstance.Request? request, TimeSpan.FromSeconds(5)));
        Assert.Equal(["song.mid"], request.Arguments);
    }
}
