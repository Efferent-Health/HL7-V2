using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Efferent.HL7.V2
{
    /// <summary>
    /// Provides utility methods for parsing, splitting, formatting, and serializing HL7 messages.
    /// </summary>
    public static partial class MessageHelper
    {
        [GeneratedRegex(@"^\s*((?:18|19|20)[0-9]{2})(?:(1[0-2]|0[1-9])(?:(3[0-1]|[1-2][0-9]|0[1-9])(?:([0-1][0-9]|2[0-3])(?:([0-5][0-9])(?:([0-5][0-9](?:\.[0-9]{1,4})?)?)?)?)?)?)?(?:([+-][0-1][0-9]|[+-]2[0-3])([0-5][0-9]))?\s*$", RegexOptions.Singleline)]
        private static partial Regex ParseDateTimeRegex();

        /// <summary>
        /// Splits a string into a list of substrings based on the specified string delimiter.
        /// </summary>
        /// <param name="strStringToSplit">The string to split.</param>
        /// <param name="splitBy">The string delimiter to split by.</param>
        /// <param name="splitOptions">Options that specify whether to omit empty substrings from the result.</param>
        /// <returns>A list of substrings obtained by splitting the input string.</returns>
        public static List<string> SplitString(string strStringToSplit, string splitBy, StringSplitOptions splitOptions = StringSplitOptions.None)
        {
            return strStringToSplit.Split(new string[] { splitBy }, splitOptions).ToList();
        }

        /// <summary>
        /// Splits a string into a list of substrings based on the specified character delimiter.
        /// </summary>
        /// <param name="strStringToSplit">The string to split.</param>
        /// <param name="chSplitBy">The character delimiter to split by.</param>
        /// <param name="splitOptions">Options that specify whether to omit empty substrings from the result.</param>
        /// <returns>A list of substrings obtained by splitting the input string.</returns>
        public static List<string> SplitString(string strStringToSplit, char chSplitBy, StringSplitOptions splitOptions = StringSplitOptions.None)
        {
            return strStringToSplit.Split(new char[] { chSplitBy }, splitOptions).ToList();
        }

        /// <summary>
        /// Splits a string into a list of substrings based on any of the specified character delimiters.
        /// </summary>
        /// <param name="strStringToSplit">The string to split.</param>
        /// <param name="chSplitBy">An array of character delimiters to split by.</param>
        /// <param name="splitOptions">Options that specify whether to omit empty substrings from the result.</param>
        /// <returns>A list of substrings obtained by splitting the input string.</returns>
        public static List<string> SplitString(string strStringToSplit, char[] chSplitBy, StringSplitOptions splitOptions = StringSplitOptions.None)
        {
            return strStringToSplit.Split(chSplitBy, splitOptions).ToList();
        }

        /// <summary>
        /// Splits an HL7 message string into its component segments.
        /// </summary>
        /// <param name="message">The HL7 message string to split.</param>
        /// <returns>A list of segment strings extracted from the message, excluding empty or whitespace-only segments.</returns>
        public static List<string> SplitMessage(string message)
        {
            List<ReadOnlyMemory<char>> segments = SplitMessageMemory(message);
            var list = new List<string>(segments.Count);

            foreach (ReadOnlyMemory<char> segment in segments)
                list.Add(segment.ToString());

            return list;
        }

        /// <summary>
        /// Splits an HL7 message into its segments without copying any text: every segment
        /// is a slice of <paramref name="message"/>. Empty and whitespace-only segments are excluded.
        /// </summary>
        /// <param name="message">The HL7 message string to split.</param>
        /// <returns>The segments, as slices of the message.</returns>
        internal static List<ReadOnlyMemory<char>> SplitMessageMemory(string message)
        {
            var list = new List<ReadOnlyMemory<char>>(16);

            if (message == null)
                return list;

            ReadOnlyMemory<char> memory = message.AsMemory();
            ReadOnlySpan<char> span = memory.Span;
            int start = 0;

            while (start <= span.Length)
            {
                // Find the next segment delimiter
                int delimIdx = IndexOfAnySegmentDelimiter(span, start);

                ReadOnlyMemory<char> segment = delimIdx == -1
                    ? memory.Slice(start)   // Last segment (or empty if start == span.Length)
                    : memory.Slice(start, delimIdx - start);

                if (!segment.Span.IsWhiteSpace())
                    list.Add(segment);

                if (delimIdx == -1)
                    break;

                // Skip past the delimiter (handle \r\n and \n\r)
                int delimLen = GetSegmentDelimiterLength(span, delimIdx);
                start = delimIdx + delimLen;
            }

            return list;
        }

        /// <summary>
        /// Returns the segment name as a string, using a shared instance for the common segment names
        /// so that parsing does not allocate a new 3-character string for every segment.
        /// </summary>
        internal static string GetSegmentName(ReadOnlySpan<char> name)
        {
            return name switch
            {
                "MSH" => "MSH",
                "PID" => "PID",
                "PV1" => "PV1",
                "PV2" => "PV2",
                "EVN" => "EVN",
                "NK1" => "NK1",
                "OBR" => "OBR",
                "OBX" => "OBX",
                "ORC" => "ORC",
                "NTE" => "NTE",
                "DG1" => "DG1",
                "IN1" => "IN1",
                "IN2" => "IN2",
                "AL1" => "AL1",
                "MSA" => "MSA",
                "ERR" => "ERR",
                "SPM" => "SPM",
                "SCH" => "SCH",
                "TXA" => "TXA",
                "RXA" => "RXA",
                "RXE" => "RXE",
                "RXO" => "RXO",
                "RXR" => "RXR",
                "PR1" => "PR1",
                "GT1" => "GT1",
                _ => name.ToString()
            };
        }

        /// <summary>
        /// Parses a span of characters representing an integer from 1 to 999.
        /// </summary>
        /// <param name="s">The span of characters to parse.</param>
        /// <param name="value">When this method returns, contains the parsed integer value if parsing succeeded; otherwise, 0.</param>
        /// <returns><c>true</c> if the span represents a valid integer between 1 and 999; otherwise, <c>false</c>.</returns>
        public static bool TryParse1To999(ReadOnlySpan<char> s, out int value)
        {
            value = 0;
            if (s.Length is < 1 or > 3)
                return false;

            if (s[0] is < '1' or > '9')
                return false;

            int acc = s[0] - '0';
            for (int i = 1; i < s.Length; i++)
            {
                char c = s[i];
                if (c is < '0' or > '9')
                    return false;
                acc = acc * 10 + (c - '0');
            }

            value = acc;
            return true;
        }

        /// <summary>
        /// Parses a field reference string in the form "N" or "N(R)" or "N[R]", where N is the field index
        /// and R is the optional repetition index.
        /// </summary>
        /// <param name="s">The span of characters to parse.</param>
        /// <param name="fieldIndex">When this method returns, contains the parsed field index if parsing succeeded; otherwise, 0.</param>
        /// <param name="repIndex">When this method returns, contains the parsed repetition index if present; otherwise, 0.</param>
        /// <returns><c>true</c> if the span represents a valid field reference; otherwise, <c>false</c>.</returns>
        public static bool TryParseFieldRef(ReadOnlySpan<char> s, out int fieldIndex, out int repIndex)
        {
            fieldIndex = 0;
            repIndex = 0;

            if (s.IsEmpty)
                return false;

            int i = 0;
            int acc = 0;
            while (i < s.Length && s[i] is >= '0' and <= '9')
            {
                acc = acc * 10 + (s[i] - '0');
                i++;
            }

            if (i == 0)
                return false;

            fieldIndex = acc;

            if (i == s.Length)
                return true;

            return TryParseBracketRepetition(s[i..], out repIndex);
        }

        /// <summary>
        /// Parses a segment reference string in the form "XXX" or "XXX(R)" or "XXX[R]", where XXX is the
        /// 3-character segment code and R is the optional repetition index.
        /// </summary>
        /// <param name="s">The span of characters to parse.</param>
        /// <param name="segCode">When this method returns, contains the 3-character segment code if parsing succeeded; otherwise, default.</param>
        /// <param name="repIndex">When this method returns, contains the parsed repetition index if present; otherwise, 0.</param>
        /// <returns><c>true</c> if the span represents a valid segment reference; otherwise, <c>false</c>.</returns>
        public static bool TryParseSegmentRef(ReadOnlySpan<char> s, out ReadOnlySpan<char> segCode, out int repIndex)
        {
            segCode = default;
            repIndex = 0;

            if (s.Length < 3)
                return false;

            char c0 = s[0];
            char c1 = s[1];
            char c2 = s[2];

            if (c0 is < 'A' or > 'Z' ||
                c1 is < 'A' or > 'Z' ||
                (c2 is not (>= 'A' and <= 'Z') and not (>= '1' and <= '9')))
            {
                return false;
            }

            segCode = s[..3];

            if (s.Length == 3)
                return true;

            return TryParseBracketRepetition(s[3..], out repIndex);
        }

        /// <summary>
        /// Parses a repetition suffix in the form "(N)" or "[N]", where N is a positive integer.
        /// </summary>
        /// <param name="tail">The span of characters to parse (should start with '(' or '[').</param>
        /// <param name="repIndex">When this method returns, contains the parsed repetition index if parsing succeeded; otherwise, 0.</param>
        /// <returns><c>true</c> if the span represents a valid repetition suffix; otherwise, <c>false</c>.</returns>
        private static bool TryParseBracketRepetition(ReadOnlySpan<char> tail, out int repIndex)
        {
            repIndex = 0;

            // Minimum valid suffix is "(1)" or "[1]" -> length 3
            if (tail.Length < 3)
                return false;

            char open = tail[0];
            char close;
            if (open == '(')
                close = ')';
            else if (open == '[')
                close = ']';
            else
                return false;

            if (tail[^1] != close)
                return false;

            ReadOnlySpan<char> digits = tail[1..^1];
            int value = 0;
            for (int j = 0; j < digits.Length; j++)
            {
                char d = digits[j];
                if (d is < '0' or > '9')
                    return false;
                value = value * 10 + (d - '0');
            }

            repIndex = value;
            return true;
        }

        /// <summary>
        /// Finds the index of any segment delimiter (\r\n, \n\r, \r, or \n) starting from the given position.
        /// </summary>
        private static int IndexOfAnySegmentDelimiter(ReadOnlySpan<char> span, int start)
        {
            int relative = span.Slice(start).IndexOfAny('\r', '\n');
            return relative < 0 ? -1 : start + relative;
        }

        /// <summary>
        /// Gets the length of the segment delimiter at the given position (handles \r\n and \n\r).
        /// </summary>
        private static int GetSegmentDelimiterLength(ReadOnlySpan<char> span, int delimIdx)
        {
            if (delimIdx + 1 < span.Length)
            {
                char c = span[delimIdx];
                char next = span[delimIdx + 1];
                if ((c == '\r' && next == '\n') || (c == '\n' && next == '\r'))
                    return 2;
            }
            return 1;
        }

        /// <summary>
        /// Formats a <see cref="DateTime"/> value as an HL7 long date string including fractional seconds.
        /// </summary>
        /// <param name="dt">The <see cref="DateTime"/> value to format.</param>
        /// <returns>A string representation of the date and time in the "yyyyMMddHHmmss.FFFF" HL7 format.</returns>
        public static string LongDateWithFractionOfSecond(DateTime dt)
        {
            return dt.ToString("yyyyMMddHHmmss.FFFF", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Extracts HL7 messages framed with MLLP delimiters from a string containing one or more concatenated messages.
        /// </summary>
        /// <param name="messages">The string containing one or more MLLP-framed HL7 messages.</param>
        /// <returns>An array of HL7 message strings extracted from within the MLLP framing characters.</returns>
        public static string[] ExtractMessages(string messages)
        {
            if (string.IsNullOrEmpty(messages))
                return Array.Empty<string>();

            var list = new List<string>();
            var span = messages.AsSpan();
            int start = 0;

            while (start < span.Length)
            {
                // Find MLLP start block (VT = 0x0B)
                int vtIdx = span.Slice(start).IndexOf('\x0B');
                if (vtIdx == -1)
                    break;

                int absVtIdx = start + vtIdx;

                // Find MLLP end block (FS = 0x1C) after the VT
                int fsIdx = span.Slice(absVtIdx + 1).IndexOf('\x1C');
                if (fsIdx == -1)
                    break;

                int absFsIdx = absVtIdx + 1 + fsIdx;

                // The message is between VT and FS (optionally followed by CR = 0x0D)
                int msgStart = absVtIdx + 1;
                int msgEnd = absFsIdx;

                // Skip trailing CR if present
                if (msgEnd < span.Length && span[msgEnd] == '\x0D')
                    msgEnd--;

                if (msgEnd > msgStart)
                    list.Add(span.Slice(msgStart, msgEnd - msgStart).ToString());

                start = absFsIdx + 1;
            }

            return list.ToArray();
        }

        /// <summary>
        /// Parses an HL7 date time string into a <see cref="DateTime"/> object, with optional timezone offset handling.
        /// </summary>
        /// <param name="dateTimeString">The date time string to parse.</param>
        /// <param name="throwException">If <c>true</c>, will throw an exception on failure; otherwise, will return <c>null</c>.</param>
        /// <param name="applyOffset"><c>true</c> (default) to apply the timezone offset and return UTC; <c>false</c> to ignore it.</param>
        /// <returns>
        /// A <see cref="DateTime"/> object if parsing succeeds, or <c>null</c> if parsing fails and <paramref name="throwException"/> is <c>false</c>.
        /// When <paramref name="applyOffset"/> is <c>true</c>, returns <see cref="DateTimeKind.Utc"/>.
        /// When <paramref name="applyOffset"/> is <c>false</c>, returns <see cref="DateTimeKind.Unspecified"/>.
        /// </returns>
        /// <remarks>
        /// <para>
        /// When applying the timezone offset, the parsed DateTime is treated at UTC to begin with, and then the offset is subtracted.
        /// </para>
        /// <para>
        /// <strong>Timezone Handling:</strong>
        /// </para>
        /// <list type="bullet">
        /// <item><description>When <paramref name="applyOffset"/> is <c>true</c>: The method treats the parsed DateTime as being in the specified timezone, then converts it to UTC by subtracting the offset.</description></item>
        /// <item><description>When <paramref name="applyOffset"/> is <c>false</c>: The timezone offset is ignored, and the DateTime is returned as <see cref="DateTimeKind.Unspecified"/>.</description></item>
        /// <item><description>If no timezone is specified in the input string, a zero offset is assumed.</description></item>
        /// </list>
        /// <para>
        /// <strong>Important:</strong> When <paramref name="applyOffset"/> is <c>false</c>, the returned <see cref="DateTimeKind.Unspecified"/> DateTime 
        /// will be treated as local time by .NET methods. This can cause inconsistent behavior across different system timezones. 
        /// It is recommended to use <paramref name="applyOffset"/> = <c>true</c> unless you have specific requirements for preserving the original timezone context.
        /// </para>
        /// </remarks>
        /// <inheritdoc cref="ParseDateTime(string, out TimeZone, bool, bool)" path="/exception[@cref='FormatException']"/>
        public static DateTime? ParseDateTime(string dateTimeString, bool throwException = false, bool applyOffset = true)
        {
            return ParseDateTime(dateTimeString, out TimeSpan offset, throwException, applyOffset);
        }

        /// <summary>
        /// Parses an HL7 date time string into a <see cref="DateTime"/> object and extracts the timezone offset.
        /// </summary>
        /// <param name="dateTimeString">The HL7 date time string to parse (format: YYYY[MM[DD[HH[MM[SS[.FFFF]]]]]][+/-ZZZZ]).</param>
        /// <param name="offset">The timezone offset extracted from the date time string.</param>
        /// <param name="throwException">If <c>true</c>, throws an exception on parse failure; if <c>false</c>, returns <c>null</c>.</param>
        /// <param name="applyOffset"><c>true</c> to apply the timezone offset and return UTC; <c>false</c> (default) to ignore it.</param>
        /// <returns>
        /// A <see cref="DateTime"/> object if parsing succeeds, or <c>null</c> if parsing fails and <paramref name="throwException"/> is <c>false</c>.
        /// When <paramref name="applyOffset"/> is <c>true</c>, returns <see cref="DateTimeKind.Utc"/>.
        /// When <paramref name="applyOffset"/> is <c>false</c>, returns <see cref="DateTimeKind.Unspecified"/>.
        /// </returns>
        /// <remarks>
        /// <para>
        /// When applying the timezone offset, the parsed DateTime is treated at UTC to begin with, and then the offset is subtracted.
        /// </para>
        /// <para>
        /// <strong>Timezone Handling:</strong>
        /// </para>
        /// <list type="bullet">
        /// <item><description>When <paramref name="applyOffset"/> is <c>true</c>: The method treats the parsed DateTime as being in the specified timezone, then converts it to UTC by subtracting the offset.</description></item>
        /// <item><description>When <paramref name="applyOffset"/> is <c>false</c>: The timezone offset is ignored, and the DateTime is returned as <see cref="DateTimeKind.Unspecified"/>.</description></item>
        /// <item><description>If no timezone is specified in the input string, a zero offset is assumed.</description></item>
        /// </list>
        /// <para>
        /// <strong>Important:</strong> When <paramref name="applyOffset"/> is <c>false</c>, the returned <see cref="DateTimeKind.Unspecified"/> DateTime 
        /// will be treated as local time by .NET methods. This can cause inconsistent behavior across different system timezones. 
        /// It is recommended to use <paramref name="applyOffset"/> = <c>true</c> unless you have specific requirements for preserving the original timezone context.
        /// </para>
        /// </remarks>
        /// <exception cref="FormatException">Thrown when <paramref name="throwException"/> is <c>true</c> and the input string is not in a valid HL7 date time format.</exception>
        public static DateTime? ParseDateTime(string dateTimeString, out TimeSpan offset, bool throwException = false, bool applyOffset = false)
        {
            var matches = ParseDateTimeRegex().Matches(dateTimeString);

            offset = new TimeSpan();

            try
            {
                if (matches.Count != 1)
                    throw new FormatException("Invalid date format");

                var groups = matches[0].Groups;
                int year = int.Parse(groups[1].Value, CultureInfo.InvariantCulture);
                int month = groups[2].Success ? int.Parse(groups[2].Value, CultureInfo.InvariantCulture) : 1;
                int day = groups[3].Success ? int.Parse(groups[3].Value, CultureInfo.InvariantCulture) : 1;
                int hours = groups[4].Success ? int.Parse(groups[4].Value, CultureInfo.InvariantCulture) : 0;
                int mins = groups[5].Success ? int.Parse(groups[5].Value, CultureInfo.InvariantCulture) : 0;

                double secs = groups[6].Success ? double.Parse(groups[6].Value, CultureInfo.InvariantCulture) : 0;
               
                int tzh = groups[7].Success ? int.Parse(groups[7].Value, CultureInfo.InvariantCulture) : 0;
                int tzm = groups[8].Success ? int.Parse(groups[8].Value, CultureInfo.InvariantCulture) : 0;

                // The sign belongs to the whole offset, so it also applies to the minutes (also for -00xx, where the hours are zero)
                if (groups[7].Value.StartsWith('-'))
                    tzm = -tzm;

                offset = new TimeSpan(tzh, tzm, 0);

                if (applyOffset)
                {
                    // When applying offset, convert to UTC
                    return new DateTime(year, month, day, hours, mins, 0, DateTimeKind.Utc).AddSeconds(secs).Subtract(offset);
                }
                else
                {
                    // When not applying offset, return as Unspecified and leave to the caller to handle
                    return new DateTime(year, month, day, hours, mins, 0).AddSeconds(secs);
                }
            }
            catch
            {
                if (throwException)
                    throw;

                return null;
            }
        }

        /// <summary>
        /// Serializes an HL7 message string into an MLLP (Minimal Lower Layer Protocol) framed byte array.
        /// </summary>
        /// <param name="message">The HL7 message string to serialize.</param>
        /// <param name="encoding">The text encoding to use for the message string. Defaults to UTF-8 if <c>null</c>.</param>
        /// <returns>A byte array containing the MLLP-framed HL7 message, including start block, end block, and carriage return delimiters.</returns>
        public static byte[] GetMLLP(string message, Encoding encoding = null)
        {
            if (encoding == null)
                encoding = Encoding.UTF8;

            byte[] data = encoding.GetBytes(message);
            byte[] buffer = new byte[data.Length + 3];
            buffer[0] = 11; // VT

            Array.Copy(data, 0, buffer, 1, data.Length);
            buffer[buffer.Length - 2] = 28; // FS
            buffer[buffer.Length - 1] = 13; // CR

            return buffer;
        }
    }
}
