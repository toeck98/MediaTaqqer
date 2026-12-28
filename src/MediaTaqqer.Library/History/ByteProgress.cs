namespace MediaTaqqer.Library.History;

/// <summary>Meldet sofort im selben Thread. <see cref="Progress{T}"/> käme verspätet und in beliebiger Reihenfolge an.</summary>
internal sealed class ByteProgress(Action<long> report) : IProgress<long>
{
    public void Report(long value) => report(value);
}
