#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Globalization;
using System.IO;
using System.Text;

public static class BalanceReportCsvWriter
{
    public static void WriteAllText(string path, string csv)
    {
        File.WriteAllText(path, csv, Encoding.UTF8);
    }

    public static void AppendCsvLine(StringBuilder builder, params object[] values)
    {
        if (builder == null)
        {
            return;
        }

        if (values == null || values.Length == 0)
        {
            builder.AppendLine();
            return;
        }

        for (int index = 0; index < values.Length; index++)
        {
            if (index > 0)
            {
                builder.Append(',');
            }

            builder.Append(FormatValue(values[index]));
        }

        builder.AppendLine();
    }

    public static string FormatFloat(float value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    static string FormatValue(object value)
    {
        return value switch
        {
            null => string.Empty,
            float floatValue => FormatFloat(floatValue),
            double doubleValue => doubleValue.ToString("0.###", CultureInfo.InvariantCulture),
            int intValue => intValue.ToString(CultureInfo.InvariantCulture),
            long longValue => longValue.ToString(CultureInfo.InvariantCulture),
            bool boolValue => boolValue ? "TRUE" : "FALSE",
            _ => EscapeCsv(value.ToString())
        };
    }

    static string EscapeCsv(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (!value.Contains(',') && !value.Contains('"') && !value.Contains('\n') && !value.Contains('\r'))
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
#endif
