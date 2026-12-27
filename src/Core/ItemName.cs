using System;
using System.Linq;

namespace AutoUndercut.Core;

public static class ItemName
{
    /// <summary>
    /// The price window wraps long names over two lines and marks HQ with an icon:
    /// this gives the plain name on one line.
    /// </summary>
    public static string Clean(string shown)
    {
        var text = new string(shown.Where(c => c is not (>= '\uE000' and <= '\uF8FF') and not '\u00AD').ToArray());
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
