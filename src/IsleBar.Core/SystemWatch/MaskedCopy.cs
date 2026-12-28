using System.Security.Cryptography;
using System.Text;

namespace IsleBar.Core.SystemWatch;

/// <summary>
/// The last copy that was masked because a password manager made it. Windows reports the clipboard as changed again when
/// that program exits (its data is handed over to Windows) or when another program puts the same text there, and the
/// password manager is then no longer the clipboard's owner: the copy notice showed the text in clear (on-screen check
/// 12-27: "Copied · ••••••", then the six digits when the program closed). The same text stays masked until other content
/// is copied. Only a salted hash is kept, in memory.
/// <para>
/// When the text of that copy is not known (<see cref="RememberUnread"/>), the next text that no program owns is taken for
/// it: that is what the report at the program's exit looks like. It is also what a copy by a short-lived program looks like
/// (clip.exe, Set-Clipboard), so this is only for a copy that could not be read.
/// </para>
/// </summary>
public sealed class MaskedCopy
{
    private readonly byte[] _salt = RandomNumberGenerator.GetBytes(16);
    private byte[]? _hash;
    private bool _unread;

    /// <summary>A copy was masked: its text is remembered. A copy without text ends the remembering.</summary>
    public void Remember(string? text)
    {
        _unread = false;
        _hash = string.IsNullOrEmpty(text) ? null : Hash(text);
    }

    /// <summary>
    /// A password manager's copy has text and it could not be read: the clipboard could not be opened, or the text was not
    /// handed over.
    /// </summary>
    public void RememberUnread()
    {
        _hash = null;
        _unread = true;
    }

    /// <summary>
    /// For a copy that nothing else masks: whether it is the remembered one again. <paramref name="owned"/>: a program
    /// holds the clipboard now. Any other content ends the remembering, so the same text copied later, after something
    /// else, is an ordinary copy.
    /// </summary>
    public bool StillMasked(string? text, bool owned)
    {
        if (!string.IsNullOrEmpty(text))
        {
            if (_hash is not null && CryptographicOperations.FixedTimeEquals(_hash, Hash(text)))
            {
                return true;
            }

            if (_unread && !owned)
            {
                Remember(text);   // it may be reported once more
                return true;
            }
        }

        Forget();
        return false;
    }

    /// <summary>Nothing on the clipboard needs remembering.</summary>
    public void Forget()
    {
        _hash = null;
        _unread = false;
    }

    private byte[] Hash(string text) => SHA256.HashData([.. _salt, .. Encoding.Unicode.GetBytes(text)]);
}
