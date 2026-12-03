using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Daybook.Core.Models;

namespace Daybook.Core.Services;

public static partial class UtilityGeneratorEvaluator
{
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnopqrstuvwxyz";
    private const string Digits = "23456789";
    private const string Symbols = "!@#$%^&*-_=+?";
    private const string AllChars = Upper + Lower + Digits + Symbols;

    public static bool TryEvaluate(string? input, out QuickCommandResult result, DateTimeOffset? referenceNowUtc = null)
    {
        result = default!;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string trimmed = input.Trim();
        DateTimeOffset nowUtc = (referenceNowUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();

        // 1. UUID / GUID generator
        if (trimmed.Equals("uuid", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("guid", StringComparison.OrdinalIgnoreCase))
        {
            string id = Guid.NewGuid().ToString("D");
            result = new QuickCommandResult(
                QuickCommandKind.UtilityGenerator,
                id,
                "UUID v4 — press Enter to copy",
                CopyValue: id);
            return true;
        }

        // 2. CSPRNG Password generator: "pass", "pass 20", "password 32"
        Match passMatch = PasswordRegex().Match(trimmed);
        if (passMatch.Success)
        {
            int length = 20;
            if (passMatch.Groups["len"].Success &&
                int.TryParse(passMatch.Groups["len"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int requested))
            {
                length = Math.Clamp(requested, 8, 128);
            }

            string pwd = GenerateSecurePassword(length);
            result = new QuickCommandResult(
                QuickCommandKind.UtilityGenerator,
                pwd,
                $"CSPRNG {length}-char password — press Enter to copy (excluded from clipboard ledger)",
                CopyValue: pwd,
                ExcludeFromClipboardLedger: true);
            return true;
        }

        // 3. Unix timestamp: "ts" / "timestamp" / "unix" OR "ts 1733200000"
        Match tsMatch = TimestampRegex().Match(trimmed);
        if (tsMatch.Success)
        {
            if (!tsMatch.Groups["epoch"].Success)
            {
                long unix = nowUtc.ToUnixTimeSeconds();
                string isoUtc = nowUtc.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);
                result = new QuickCommandResult(
                    QuickCommandKind.UtilityGenerator,
                    $"{unix}  ({isoUtc})",
                    "Current Unix timestamp (seconds) — press Enter to copy epoch",
                    CopyValue: unix.ToString(CultureInfo.InvariantCulture));
                return true;
            }

            if (long.TryParse(tsMatch.Groups["epoch"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long epoch))
            {
                // Auto-detect milliseconds (>= 1e11) vs seconds
                bool isMillis = Math.Abs(epoch) >= 100_000_000_000L;
                try
                {
                    DateTimeOffset utc = isMillis
                        ? DateTimeOffset.FromUnixTimeMilliseconds(epoch)
                        : DateTimeOffset.FromUnixTimeSeconds(epoch);
                    DateTimeOffset local = utc.ToLocalTime();

                    string utcText = utc.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);
                    string localText = local.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
                    string iso = utc.ToString("O", CultureInfo.InvariantCulture);

                    result = new QuickCommandResult(
                        QuickCommandKind.UtilityGenerator,
                        $"{utcText}  ·  Local {localText}",
                        $"Decoded {(isMillis ? "ms" : "sec")} Unix epoch — press Enter to copy ISO-8601",
                        CopyValue: iso);
                    return true;
                }
                catch (ArgumentOutOfRangeException)
                {
                    return false;
                }
            }
        }

        return false;
    }

    public static string GenerateSecurePassword(int length = 20)
    {
        int safeLen = Math.Clamp(length, 8, 128);
        char[] chars = new char[safeLen];

        // Guarantee at least one character from each class
        chars[0] = Upper[RandomNumberGenerator.GetInt32(Upper.Length)];
        chars[1] = Lower[RandomNumberGenerator.GetInt32(Lower.Length)];
        chars[2] = Digits[RandomNumberGenerator.GetInt32(Digits.Length)];
        chars[3] = Symbols[RandomNumberGenerator.GetInt32(Symbols.Length)];

        for (int i = 4; i < safeLen; i++)
        {
            chars[i] = AllChars[RandomNumberGenerator.GetInt32(AllChars.Length)];
        }

        // Fisher-Yates shuffle using CSPRNG
        for (int i = safeLen - 1; i > 0; i--)
        {
            int j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars);
    }

    [GeneratedRegex(@"^(?:pass|password|pwd)(?:\s+(?<len>\d{1,3}))?$", RegexOptions.IgnoreCase)]
    private static partial Regex PasswordRegex();

    [GeneratedRegex(@"^(?:ts|timestamp|unix)(?:\s+(?<epoch>-?\d{1,16}))?$", RegexOptions.IgnoreCase)]
    private static partial Regex TimestampRegex();
}
