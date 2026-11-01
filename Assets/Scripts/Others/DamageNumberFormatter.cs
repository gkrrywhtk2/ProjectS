using TMPro;

/// <summary>Invariant integer formatting for combat feedback, with a caller-owned buffer.</summary>
public static class DamageNumberFormatter
{
    // int.MinValue plus the optional HP-loss prefix.
    public const int BufferSize = 12;

    public static void SetValue(TMP_Text text, int value, char[] buffer, bool lossPrefix = false)
    {
        if (text == null) return;
        int start = WriteValue(value, buffer, lossPrefix);
#if UNITY_EDITOR
        // TMP's char-array API copies back to a char[] and string for its Editor
        // inspector. Supply one string here; players consume the buffer directly.
        text.SetText(new string(buffer, start, buffer.Length - start));
#else
        text.SetCharArray(buffer, start, buffer.Length - start);
#endif
    }

    public static int WriteValue(int value, char[] buffer, bool lossPrefix = false)
    {
        long magnitude = value;
        if (magnitude < 0) magnitude = -magnitude;
        int start = buffer.Length;
        do
        {
            buffer[--start] = (char)('0' + magnitude % 10);
            magnitude /= 10;
        } while (magnitude > 0);
        if (value < 0) buffer[--start] = '-';
        if (lossPrefix) buffer[--start] = '-';
        return start;
    }
}
