using System;
using System.Text.RegularExpressions;

namespace Splitscreen_Ultimate.Configurations;

internal static class ModVersion
{
    private static readonly Regex Parts = new(@"[0-9]+|[a-z]+", RegexOptions.IgnoreCase);

    public static int Compare(string left, string right)
    {
        var a = left.Split('+', 2)[0].Split('-', 2);
        var b = right.Split('+', 2)[0].Split('-', 2);
        int core = CompareParts(a[0], b[0], zeroFill: true);
        if (core != 0) return core;
        if (a.Length != b.Length) return b.Length.CompareTo(a.Length);
        return a.Length == 1 ? 0 : CompareParts(a[1], b[1], zeroFill: false);
    }

    private static int CompareParts(string left, string right, bool zeroFill)
    {
        var a = Parts.Matches(left);
        var b = Parts.Matches(right);
        for (int index = 0; index < Math.Max(a.Count, b.Count); index++) {
            if (!zeroFill && (index >= a.Count || index >= b.Count)) return a.Count.CompareTo(b.Count);
            string x = index < a.Count ? a[index].Value : "0";
            string y = index < b.Count ? b[index].Value : "0";
            bool xNumeric = long.TryParse(x, out long xNumber);
            bool yNumeric = long.TryParse(y, out long yNumber);
            int comparison = xNumeric && yNumeric ? xNumber.CompareTo(yNumber) :
                xNumeric != yNumeric ? (zeroFill ? xNumeric.CompareTo(yNumeric) : yNumeric.CompareTo(xNumeric)) :
                StringComparer.OrdinalIgnoreCase.Compare(x, y);
            if (comparison != 0) return comparison;
        }
        return 0;
    }
}
