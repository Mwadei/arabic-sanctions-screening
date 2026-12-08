using System.Security.Cryptography;
using System.Text;

namespace SanctionScreen.Application;

/// <summary>
/// Turns a name into a short, non-reversible identifier safe to put in an
/// Information-level log line. This project's logging rule (see
/// docs/DECISIONS.md) is that a screened name is sensitive personal data and
/// must never appear in the normal operational log stream — only a hash (so
/// the same input can still be correlated across log lines) or its length.
/// The full name is still written to the <c>ScreeningAudit</c> database row
/// (a deliberately different, access-controlled channel meant for compliance
/// replay) and may be logged at Debug level for local troubleshooting.
/// </summary>
public static class NameHasher
{
    /// <summary>First 12 hex characters (48 bits) of the SHA-256 digest of <paramref name="name"/> — enough to correlate repeated log lines without being a usable identifier on its own.</summary>
    public static string HashForLogging(string name)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(name));
        return Convert.ToHexString(hash)[..12];
    }
}
