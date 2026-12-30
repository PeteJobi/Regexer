using System.IO;
using System.Text;

namespace RegexerVsix
{
    /// <summary>Reads and changes text files that aren't open in Visual Studio.</summary>
    internal static class TextFile
    {
        private const int MaxLength = 50 * 1024 * 1024;
        //These throw an exception for text that they can't represent, instead of losing it
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Encoding[] MarkedEncodings =
            [new UTF8Encoding(true, true), new UTF32Encoding(false, true, true), new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true)];

        /// <returns>The text, or null if it isn't a text file or can't be read.</returns>
        public static string? Read(string path) => ReadWithEncoding(path)?.Text;

        /// <summary>Saves the new text in the file's own encoding.</summary>
        /// <returns>Whether it worked. If not, such as when the file has changed or is read-only, it stays as it was.</returns>
        public static bool Replace(string path, string expectedText, string newText)
        {
            if (ReadWithEncoding(path) is not { } file || file.Text != expectedText) return false;
            try
            {
                //Bytes that aren't valid text could change even where there's no match
                if (!GetBytes(file.Encoding, file.Text).SequenceEqual(File.ReadAllBytes(path))) return false;
                File.WriteAllBytes(path, GetBytes(file.Encoding, newText));
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or EncoderFallbackException)
            {
                return false;
            }
        }

        private static byte[] GetBytes(Encoding encoding, string text) => [.. encoding.GetPreamble(), .. encoding.GetBytes(text)];

        private static (string Text, Encoding Encoding)? ReadWithEncoding(string path)
        {
            try
            {
                if (new FileInfo(path).Length > MaxLength) return null;
                var bytes = File.ReadAllBytes(path);
                foreach (var encoding in MarkedEncodings)
                {
                    var mark = encoding.GetPreamble();
                    if (bytes.Length >= mark.Length && mark.SequenceEqual(bytes.Take(mark.Length)))
                        return (encoding.GetString(bytes, mark.Length, bytes.Length - mark.Length), encoding);
                }
                if (Array.IndexOf(bytes, (byte)0, 0, Math.Min(bytes.Length, 8000)) >= 0) return null; //Text files don't have zeros
                try
                {
                    return (Utf8.GetString(bytes), Utf8);
                }
                catch (DecoderFallbackException)
                {
                    var encoding = Encoding.GetEncoding(Encoding.Default.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                    return (encoding.GetString(bytes), encoding);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or DecoderFallbackException or ArgumentException or NotSupportedException)
            {
                return null;
            }
        }
    }
}
