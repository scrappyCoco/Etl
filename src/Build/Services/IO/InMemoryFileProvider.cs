using System.Text;

namespace Coding4Fun.Etl.Build.Services.IO;

internal class InMemoryFileProvider : IFileSystemProvider
{
    private readonly Dictionary<string, byte[]> _files = [];

    /// <inheritdoc />
    public void CreateDirectory(string path)
    {
    }

    /// <summary>
    /// Decodes the stored bytes into a string, honoring a byte order mark (BOM) if present.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The decoding encoding is not remembered at write time, so it is restored from the BOM
    /// the same way <see cref="File.ReadAllText(string)"/> does:
    /// </para>
    /// <list type="bullet">
    /// <item><c>FF FE</c> — UTF-16 little-endian, the BOM bytes are skipped;</item>
    /// <item><c>EF BB BF</c> — UTF-8, the BOM bytes are skipped;</item>
    /// <item>no BOM — the bytes are decoded as UTF-8.</item>
    /// </list>
    /// </remarks>
    /// <inheritdoc />
    public string ReadAllText(string path)
    {
        byte[] bytes = _files[path];
        return bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE
            ? Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2)
            : bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
                ? Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3)
                : Encoding.UTF8.GetString(bytes);
    }

    /// <inheritdoc />
    public void WriteAllText(string path, string? contents) => WriteAllText(path, contents, Encoding.UTF8);

    /// <inheritdoc />
    public void WriteAllText(string path, string? contents, Encoding encoding)
    {
        byte[] preamble = encoding.GetPreamble();
        byte[] body = encoding.GetBytes(contents ?? "");
        byte[] bytes = new byte[preamble.Length + body.Length];
        preamble.CopyTo(bytes, 0);
        body.CopyTo(bytes, preamble.Length);
        _files[path] = bytes;
    }
}