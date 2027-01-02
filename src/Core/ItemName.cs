using System;
using System.Linq;

namespace AutoUndercut.Core;

public static class ItemName
{
    public static string Clean(string shown)
    {
        var text = new string(shown.Where(c => c is not (>= '\uE000' and <= '\uF8FF') and not '\u00AD').ToArray());
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
