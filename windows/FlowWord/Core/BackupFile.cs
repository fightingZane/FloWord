using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;

namespace FlowWord.Core;

internal static class BackupFile
{
    internal static int Slot(int copies, int next) => copies < 5 ? copies : next;

    internal static string WriteCopy(string target, string? expected, JsonObject backup)
    {
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, backup);
            string digest;
            using (var stream = File.OpenRead(temp)) digest = Convert.ToHexString(SHA256.HashData(stream));
            var replacing = File.Exists(target);
            if (replacing)
            {
                if (expected is null || (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0) throw new IOException();
                using var previous = File.OpenRead(target);
                if (Convert.ToHexString(SHA256.HashData(previous)) != expected) throw new IOException();
            }
            File.Move(temp, target, replacing);
            return digest;
        }
        finally { try { File.Delete(temp); } catch (IOException) { } }
    }
}
