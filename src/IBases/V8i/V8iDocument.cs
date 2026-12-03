using System.IO;

namespace IBases.V8i;

public sealed class V8iDocument
{
    public List<V8iSection> Sections { get; } = new();

    public static string DefaultLocalPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "1C",
        "1CEStart",
        "ibases.v8i");
}
