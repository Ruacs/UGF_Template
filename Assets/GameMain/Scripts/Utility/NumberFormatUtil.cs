using System;
using System.Collections.Generic;
using System.Globalization;
using GameFramework.Localization;

public static class NumberFormatUtil
{
    private static Language TimeLanguage => Lokas.GameEntry.Localization?.Language ?? Language.English;
    public static bool UsesUnifiedTimeUnits => UsesUnifiedTimeUnitsFor(TimeLanguage);

    public static bool UsesUnifiedTimeUnitsFor(Language language) => language == Language.English
        || language == Language.ChineseSimplified || language == Language.ChineseTraditional
        || language == Language.French || language == Language.German || language == Language.Italian
        || language == Language.Japanese || language == Language.Korean || language == Language.Portuguese
        || language == Language.Russian || language == Language.Spanish || language == Language.Turkish
        || language == Language.Vietnamese;

    /// <summary>倒计时最多三段，省略开头为零的高位单位，至少保留当前精度的最低单位。</summary>
    public static string FormatTimeUnits(long totalSeconds, bool includeSeconds = true, bool showZeroHours = false,
        Language? language = null)
    {
        long seconds = Math.Max(0, totalSeconds);
        Language selected = language ?? TimeLanguage;
        if (seconds >= 86400)
            return FormatDayHourUnits(seconds, selected) + " "
                + TimePart(seconds % 3600 / 60, "minute", selected, true);
        if (includeSeconds && seconds < 60)
            return TimePart(seconds, "second", selected, true);

        string minutes = TimePart(seconds % 3600 / 60, "minute", selected, true);
        string hoursMinutes = seconds >= 3600
            ? TimePart(seconds / 3600, "hour", selected, true) + " " + minutes
            : minutes;
        return includeSeconds ? hoursMinutes + " " + TimePart(seconds % 60, "second", selected, true) : hoursMinutes;
    }

    /// <summary>活动摘要精确到小时，不足一天时只显示小时。</summary>
    public static string FormatDayHourUnits(long totalSeconds, Language? language = null)
    {
        long seconds = Math.Max(0, totalSeconds);
        Language selected = language ?? TimeLanguage;
        string hours = TimePart(seconds % 86400 / 3600, "hour", selected, true);
        return seconds >= 86400 ? TimePart(seconds / 86400, "day", selected) + " " + hours : hours;
    }

    /// <summary>奖励时长省略零值单位，仍保留到秒的实际数值。</summary>
    public static string FormatDurationUnits(long totalSeconds, Language? language = null)
    {
        long seconds = Math.Max(0, totalSeconds);
        Language selected = language ?? TimeLanguage;
        var parts = new List<string>(4);
        long[] values = { seconds / 86400, seconds % 86400 / 3600, seconds % 3600 / 60, seconds % 60 };
        string[] units = { "day", "hour", "minute", "second" };
        for (int i = 0; i < values.Length; i++)
            if (values[i] > 0 || (i == values.Length - 1 && parts.Count == 0))
                parts.Add(TimePart(values[i], units[i], selected));
        return string.Join(" ", parts);
    }

    private static string TimePart(long value, string unit, Language language, bool padded = false)
    {
        bool chinese = language == Language.ChineseSimplified || language == Language.ChineseTraditional;
        string suffix = unit switch
        {
            "day" => chinese ? "天" : "d",
            "hour" => chinese ? (language == Language.ChineseTraditional ? "時" : "时") : "h",
            "minute" => chinese ? "分" : "m",
            _ => chinese ? "秒" : "s"
        };
        return value.ToString(padded ? "00" : "0", CultureInfo.InvariantCulture) + suffix;
    }
    private static readonly string[] Units =
    {
        "",     // 10^0
        "K",    // 10^3
        "M",    // 10^6
        "B",    // 10^9
        "T",    // 10^12
        "P",    // 10^15
        "E"     // 10^18
    };

    /// <summary>
    /// 货币单位格式化
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static string FormatToUnit(int value)
    {
        if (value < 1000)
            return value.ToString();

        double num = value;
        int unitIndex = 0;

        while (num >= 1000 && unitIndex < Units.Length - 1)
        {
            num /= 1000;
            unitIndex++;
        }

        return num.ToString("0.0") + Units[unitIndex];
    }

    /// <summary>
    /// 货币单位格式化
    /// </summary>
    /// <param name="value">原始数值</param>
    /// <param name="decimals">达到 1000 后保留的小数位（2 位：2050 -> 2.05k）</param>
    /// <param name="lowerCaseUnit">单位是否小写（true: 2.05k；false: 2.05K）</param>
    /// <returns>不足 1000 直接返回原数字（900 -> "900"）</returns>
    public static string FormatToUnit(int value, int decimals, bool lowerCaseUnit)
    {
        if (value < 1000)
            return value.ToString();

        decimals = System.Math.Max(0, System.Math.Min(15, decimals));
        string format = decimals == 0 ? "0" : "0." + new string('0', decimals);

        double num = value;
        int unitIndex = 0;

        while (unitIndex < Units.Length - 1)
        {
            num /= 1000;
            unitIndex++;

            // 按"显示后"的值决定是否继续进位：999999 -> 999.999 会显示成 "1000.00k"，
            // 应该继续进位成 "1.00M"，否则末位会出现 1000 这种越界的可读性问题。
            if (unitIndex >= Units.Length - 1 || System.Math.Round(num, decimals) < 1000)
                break;
        }

        string unit = lowerCaseUnit ? Units[unitIndex].ToLowerInvariant() : Units[unitIndex];
        return num.ToString(format) + unit;
    }

    /// <summary>
    /// 序数词后缀格式化  1 -> 1st  2 -> 2nd  3 -> 3rd  4 -> 4th
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static string FormatToOrdinal(int value)
    {
        if (value <= 0)
            return value.ToString();

        int mod100 = value % 100;
        if (mod100 >= 11 && mod100 <= 13)
            return value + "th";

        switch (value % 10)
        {
            case 1: return value + "st";
            case 2: return value + "nd";
            case 3: return value + "rd";
            default: return value + "th";
        }
    }

    /// <summary>
    /// 百分号格式化      0.1 -> 10%
    /// </summary>
    /// <param name="value"></param>
    /// <param name="decimals">保留几位小数</param>
    /// <returns></returns>
    public static string FormatToPercent(float value, int decimals = 0)
    {
        return (value * 100f).ToString($"0.{new string('0', decimals)}") + "%";
    }

    /// <summary>
    /// 百分号格式化    10 -> 10%
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static string FormatToPercent(int value)
    {
        return value + "%";
    }

    /// <summary>
    /// 时间格式化   3661 -> 01:01:01   61 -> 01:01
    /// </summary>
    /// <param name="totalSeconds"></param>
    /// <returns></returns>
    public static string FormatToTime(int totalSeconds)
    {
        if (UsesUnifiedTimeUnits) return FormatTimeUnits(totalSeconds);
        int hours = totalSeconds / 3600;
        int minutes = (totalSeconds % 3600) / 60;
        int seconds = totalSeconds % 60;
        if (hours > 0)
        {
            return $"{hours:D2}:{minutes:D2}:{seconds:D2}";
        }
        else
        {
            return $"{minutes:D2}:{seconds:D2}";
        }
    }

    /// <summary>
    /// 时间格式化（小时+分钟），全部已支持语言使用统一简写单位。
    /// </summary>
    /// <param name="totalSeconds"></param>
    /// <returns></returns>
    public static string FormatToHM(int totalSeconds, bool isCN = false)
    {
        if (UsesUnifiedTimeUnits) return FormatTimeUnits(totalSeconds, includeSeconds: false, showZeroHours: true,
            language: isCN && TimeLanguage != Language.ChineseTraditional ? Language.ChineseSimplified : TimeLanguage);
        if (totalSeconds < 0) totalSeconds = 0;

        int hours = totalSeconds / 3600;
        int minutes = (totalSeconds % 3600) / 60;

        if (isCN)
        {
            return $"{hours}时{minutes:D2}分";
        }
        return $"{hours}H{minutes:D2}M";
    }





    /// <summary>
    /// 时间格式化（小时+分钟+秒），全部已支持语言使用统一简写单位。
    /// </summary>
    /// <param name="totalSeconds"></param>
    /// <returns></returns>
    public static string FormatToHMS(int totalSeconds, bool isCN = false)
    {
        if (UsesUnifiedTimeUnits) return FormatTimeUnits(totalSeconds, showZeroHours: true,
            language: isCN && TimeLanguage != Language.ChineseTraditional ? Language.ChineseSimplified : TimeLanguage);
        if (totalSeconds < 0) totalSeconds = 0;

        int hours = totalSeconds / 3600;
        int minutes = (totalSeconds % 3600) / 60;
        int seconds = totalSeconds % 60;
        if (isCN)
        {
            return $"{hours}时{minutes:D2}分{seconds:D2}秒";
        }

        return $"{hours}H{minutes:D2}M{seconds:D2}S";
    }

}
