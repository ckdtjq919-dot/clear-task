using ClearTask.Core;

namespace ClearTask.Windows;

// Per-feed cache for display only. Action authorization must always bypass it.
internal sealed class SignatureCache(Func<string?, SignatureInfo> verify, int capacity = 256)
{
    private readonly record struct Key(string Path, DateTime Modified, long Length);
    private readonly Dictionary<Key, Lazy<SignatureInfo>> entries = [];
    private readonly Queue<Key> order = [];

    public SignatureInfo Get(string? path)
    {
        if (path == null || !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal))
            return new(SignatureState.Unknown);
        try
        {
            var file = new FileInfo(path);
            if (new DriveInfo(file.FullName).DriveType != DriveType.Fixed || !file.Exists)
                return new(SignatureState.Unknown);
            var key = new Key(file.FullName, file.LastWriteTimeUtc, file.Length);
            Lazy<SignatureInfo> value;
            lock (entries)
            {
                if (!entries.TryGetValue(key, out value!))
                {
                    while (order.Count >= Math.Max(1, capacity)) entries.Remove(order.Dequeue());
                    order.Enqueue(key);
                    entries[key] = value = new(() => verify(key.Path));
                }
            }
            return value.Value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new(SignatureState.Unknown);
        }
    }
}
