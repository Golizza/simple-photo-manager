namespace SimplePhotoManager.Modules.Library;

/// <summary>
/// Compares file names so that digit runs are ordered by value.
/// </summary>
public static class NaturalNameComparer
{
    /// <summary>
    /// Gets the shared comparer instance.
    /// </summary>
    public static IComparer<string> Instance { get; } = Comparer<string>.Create(_Compare);

    /// <summary>
    /// Compares two names: digit runs by numeric value, other characters case-insensitively,
    /// and names that are still equal by their ordinal value.
    /// </summary>
    /// <param name="x">The first name.</param>
    /// <param name="y">The second name.</param>
    /// <returns>A negative number when <paramref name="x"/> comes first, zero when equal, a positive number otherwise.</returns>
    private static int _Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return 0;
        }

        if (x is null)
        {
            return -1;
        }

        if (y is null)
        {
            return 1;
        }

        var i = 0;
        var j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsAsciiDigit(x[i]) && char.IsAsciiDigit(y[j]))
            {
                var startX = i;
                var startY = j;
                while (i < x.Length && char.IsAsciiDigit(x[i]))
                {
                    i++;
                }

                while (j < y.Length && char.IsAsciiDigit(y[j]))
                {
                    j++;
                }

                var byValue = _CompareDigits(x.AsSpan(startX, i - startX), y.AsSpan(startY, j - startY));
                if (byValue != 0)
                {
                    return byValue;
                }

                continue;
            }

            var byChar = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
            if (byChar != 0)
            {
                return byChar;
            }

            i++;
            j++;
        }

        var byRest = (x.Length - i).CompareTo(y.Length - j);
        if (byRest != 0)
        {
            return byRest;
        }

        return string.CompareOrdinal(x, y);
    }

    /// <summary>
    /// Compares two runs of ASCII digits by their numeric value, without limit on their length.
    /// </summary>
    /// <param name="x">The first run of digits.</param>
    /// <param name="y">The second run of digits.</param>
    /// <returns>A negative number when <paramref name="x"/> is smaller, zero when equal, a positive number otherwise.</returns>
    private static int _CompareDigits(ReadOnlySpan<char> x, ReadOnlySpan<char> y)
    {
        // Leading zeros do not change the value; they only matter in the final ordinal comparison.
        x = x.TrimStart('0');
        y = y.TrimStart('0');
        if (x.Length != y.Length)
        {
            return x.Length.CompareTo(y.Length);
        }

        return x.SequenceCompareTo(y);
    }
}
