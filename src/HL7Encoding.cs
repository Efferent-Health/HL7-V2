using System;
using System.Buffers;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Efferent.HL7.V2
{
    /// <summary>
    /// Manages HL7 encoding and decoding rules, including field, component, repetition, escape, and subcomponent delimiters.
    /// Provides methods to encode and decode HL7 message content according to these delimiters.
    /// </summary>
    public class HL7Encoding
    {
        private bool _invalidChars = true;

        private char _fieldDelimiter = '|';        // \F\
        private char _componentDelimiter = '^';    // \S\
        private char _repeatDelimiter = '~';       // \R\
        private char _escapeCharacter = '\\';      // \E\
        private char _subComponentDelimiter = '&'; // \T\

        /// <summary>
        /// Gets or sets the field delimiter character used to separate fields within a segment.
        /// </summary>
        public char FieldDelimiter
        {
            get => _fieldDelimiter;
            set { _fieldDelimiter = value; _invalidChars = true; }
        }
        /// <summary>
        /// Gets or sets the component delimiter character used to separate components within a field.
        /// </summary>
        public char ComponentDelimiter
        {
            get => _componentDelimiter;
            set { _componentDelimiter = value; _invalidChars = true; }
        }
        /// <summary>
        /// Gets or sets the repeat delimiter character used to separate repeated fields or components.
        /// </summary>
        public char RepeatDelimiter
        {
            get => _repeatDelimiter;
            set { _repeatDelimiter = value; _invalidChars = true; }
        }
        /// <summary>
        /// Gets or sets the escape character used to denote escaped sequences within HL7 content.
        /// </summary>
        public char EscapeCharacter
        {
            get => _escapeCharacter;
            set { _escapeCharacter = value; _invalidChars = true; }
        }
        /// <summary>
        /// Gets or sets the subcomponent delimiter character used to separate subcomponents within a component.
        /// </summary>
        public char SubComponentDelimiter
        {
            get => _subComponentDelimiter;
            set { _subComponentDelimiter = value; _invalidChars = true; }
        }
        /// <summary>
        /// Gets or sets the segment delimiter string used to separate segments within an HL7 message.
        /// </summary>
        public string SegmentDelimiter { get; set; } = "\r";   // {cr}
        /// <summary>
        /// Gets or sets the string representation for a present but null value in HL7 messages.
        /// </summary>
        public string PresentButNull { get; set; } = "\"\"";   // ""
        /// <summary>
        /// Gets a string containing all delimiter characters used in the current encoding.
        /// </summary>
        public string AllDelimiters => "" + FieldDelimiter + ComponentDelimiter + RepeatDelimiter + (EscapeCharacter == (char)0 ? "" : EscapeCharacter.ToString()) + SubComponentDelimiter;

        private static readonly string[] _segmentDelimiters = { "\r\n", "\n\r", "\r", "\n" };

        private SearchValues<char> _charsThatMightNeedEncoding;

        /// <summary>
        /// Evaluates and sets the delimiter characters based on the provided delimiter string.
        /// </summary>
        /// <param name="delimiters">A string containing delimiter characters in the order: field, component, repetition, escape, subcomponent.</param>
        public void EvaluateDelimiters(string delimiters)
        {
            this.FieldDelimiter = delimiters[0];
            this.ComponentDelimiter = delimiters[1];
            this.RepeatDelimiter = delimiters[2];

            if (delimiters[4] == this.FieldDelimiter)
            {
                this.EscapeCharacter = (char)0;
                this.SubComponentDelimiter = delimiters[3];
            }
            else
            {
                this.EscapeCharacter = delimiters[3];
                this.SubComponentDelimiter = delimiters[4];
            }
        }

        /// <summary>
        /// Determines and sets the segment delimiter used in the given HL7 message.
        /// </summary>
        /// <param name="message">The HL7 message string to analyze.</param>
        /// <exception cref="HL7Exception">Thrown when no valid segment delimiter is found in the message.</exception>
        public void EvaluateSegmentDelimiter(string message)
        {
            foreach (var delim in _segmentDelimiters)
            {
                if (message.Contains(delim))
                {
                    SegmentDelimiter = delim;
                    return;
                }
            }

            throw new HL7Exception("Segment delimiter not found in message", HL7Exception.BadMessage);
        }

        /// <summary>
        /// Encodes a string value by escaping HL7 special characters according to the current encoding rules.
        /// </summary>
        /// <param name="val">The string value to encode.</param>
        /// <returns>The encoded string with special characters escaped.</returns>
        public string Encode(string val)
        {
            if (val == null)
                return PresentButNull;

            if (val.Length == 0)
                return val;

            if (val.AsSpan().IndexOfAny(CharsThatMightNeedEncoding()) < 0)
                return val;

            var sb = new StringBuilder(val.Length + 8);
            AppendEncoded(sb, val.AsSpan());
            return sb.ToString();
        }

        /// <summary>
        /// Decodes an encoded HL7 string by converting escaped sequences back to their original characters.
        /// </summary>
        /// <param name="encodedValue">The encoded HL7 string to decode.</param>
        /// <returns>The decoded string with escape sequences replaced by their corresponding characters.</returns>
        public string Decode(string encodedValue)
        {
            if (string.IsNullOrEmpty(encodedValue))
                return encodedValue;

            if (encodedValue.IndexOf(EscapeCharacter) < 0)
                return encodedValue;

            if (string.IsNullOrWhiteSpace(encodedValue))
                return encodedValue;

            var result = new StringBuilder(encodedValue.Length);
            DecodeSpan(encodedValue.AsSpan(), result);
            return result.ToString();
        }

        /// <summary>
        /// Appends <c>Encode(Decode(raw))</c> to the builder, which is what happens to every piece of text
        /// when a message is parsed and serialized again. When the text has no escape sequences and
        /// nothing that needs encoding (the usual case), it is copied as it is and nothing is allocated.
        /// </summary>
        /// <param name="sb">The builder to append to.</param>
        /// <param name="raw">The raw (still encoded) text of one piece between delimiters.</param>
        public void AppendReencoded(StringBuilder sb, ReadOnlySpan<char> raw)
        {
            if (raw.Length == 0)
                return;

            if (raw.IndexOf(EscapeCharacter) < 0
                && raw.IndexOfAny(CharsThatMightNeedEncoding()) < 0
                && !raw.SequenceEqual(PresentButNull.AsSpan()))
            {
                sb.Append(raw);
                return;
            }

            if (raw.SequenceEqual(PresentButNull.AsSpan()))
            {
                sb.Append(PresentButNull);
                return;
            }

            var decoded = new StringBuilder(raw.Length);
            DecodeSpan(raw, decoded);
            AppendEncoded(sb, decoded);
        }

        /// <summary>
        /// Decodes a hexadecimal string (e.g. "0D0A") into its corresponding string value.
        /// </summary>
        /// <param name="hex">The hexadecimal string to decode.</param>
        /// <returns>The decoded string, or an empty string if <paramref name="hex"/> is <c>null</c> or empty.</returns>
        public static string DecodeHexString(string hex)
        {
            if (string.IsNullOrEmpty(hex))
                return string.Empty;

            var sb = new StringBuilder(hex.Length / 2);
            AppendDecodedHex(hex.AsSpan(), sb);
            return sb.ToString();
        }

        private SearchValues<char> CharsThatMightNeedEncoding()
        {
            if (_invalidChars)
            {
                _charsThatMightNeedEncoding = SearchValues.Create(new[] { '<', '\r', '\n', FieldDelimiter, ComponentDelimiter, RepeatDelimiter, EscapeCharacter, SubComponentDelimiter });
                _invalidChars = false;
            }
            return _charsThatMightNeedEncoding;
        }

        private void AppendEncoded(StringBuilder sb, StringBuilder val)
        {
            if (val == null || val.Length == 0)
                return;

            foreach (ReadOnlyMemory<char> chunk in val.GetChunks())
            {
                AppendEncoded(sb, chunk.Span);
            }
        }

        private void AppendEncoded(StringBuilder sb, ReadOnlySpan<char> val)
        {
            if (val.IsEmpty)
                return;

            if (val.IndexOfAny(CharsThatMightNeedEncoding()) < 0)
            {
                sb.Append(val);
                return;
            }

            for (int i = 0; i < val.Length; i++)
            {
                char c = val[i];

                if (c == '<')
                {
                    if (val.Length >= i + 3 && val[i + 1] == 'B' && val[i + 2] == '>')
                    {
                        sb.Append(this.EscapeCharacter).Append('H').Append(this.EscapeCharacter);
                        i += 2;
                        continue;
                    }
                    if (val.Length >= i + 4 && val[i + 1] == '/' && val[i + 2] == 'B' && val[i + 3] == '>')
                    {
                        sb.Append(this.EscapeCharacter).Append('N').Append(this.EscapeCharacter);
                        i += 3;
                        continue;
                    }
                    if (val.Length >= i + 4 && val[i + 1] == 'B' && val[i + 2] == 'R' && val[i + 3] == '>')
                    {
                        sb.Append(this.EscapeCharacter).Append(".br").Append(this.EscapeCharacter);
                        i += 3;
                        continue;
                    }
                }

                if (c == this.ComponentDelimiter)
                    sb.Append(this.EscapeCharacter).Append('S').Append(this.EscapeCharacter);
                else if (c == this.EscapeCharacter)
                    sb.Append(this.EscapeCharacter).Append('E').Append(this.EscapeCharacter);
                else if (c == this.FieldDelimiter)
                    sb.Append(this.EscapeCharacter).Append('F').Append(this.EscapeCharacter);
                else if (c == this.RepeatDelimiter)
                    sb.Append(this.EscapeCharacter).Append('R').Append(this.EscapeCharacter);
                else if (c == this.SubComponentDelimiter)
                    sb.Append(this.EscapeCharacter).Append('T').Append(this.EscapeCharacter);
                else if (c == 10 || c == 13)
                {
                    sb.Append(this.EscapeCharacter)
                      .Append('X')
                      .Append(((int)c).ToString("X2", CultureInfo.InvariantCulture))
                      .Append(this.EscapeCharacter);
                }
                else
                {
                    sb.Append(c);
                }
            }
        }

        private void DecodeSpan(ReadOnlySpan<char> span, StringBuilder result)
        {
            char esc = this.EscapeCharacter;

            for (int i = 0; i < span.Length; i++)
            {
                char c = span[i];
                if (c != esc)
                {
                    result.Append(c);
                    continue;
                }

                int searchStart = i + 1;
                if (searchStart >= span.Length)
                {
                    result.Append(esc);
                    break;
                }

                int relEnd = span.Slice(searchStart).IndexOf(esc);
                if (relEnd < 0)
                {
                    result.Append(esc);
                    result.Append(span[searchStart]);
                    i = searchStart;
                    continue;
                }

                ReadOnlySpan<char> seq = span.Slice(searchStart, relEnd);
                i = searchStart + relEnd;

                if (seq.IsEmpty)
                    continue;

                if (seq.Equals("H", StringComparison.Ordinal))
                    result.Append("<B>");
                else if (seq.Equals("N", StringComparison.Ordinal))
                    result.Append("</B>");
                else if (seq.Equals("F", StringComparison.Ordinal))
                    result.Append(this.FieldDelimiter);
                else if (seq.Equals("S", StringComparison.Ordinal))
                    result.Append(this.ComponentDelimiter);
                else if (seq.Equals("T", StringComparison.Ordinal))
                    result.Append(this.SubComponentDelimiter);
                else if (seq.Equals("R", StringComparison.Ordinal))
                    result.Append(this.RepeatDelimiter);
                else if (seq.Equals("E", StringComparison.Ordinal))
                    result.Append(esc);
                else if (seq.Equals(".br", StringComparison.Ordinal))
                    result.Append("<BR>");
                else if (seq.Length > 1 && (seq[0] == 'X' || seq[0] == 'x'))
                    AppendDecodedHex(seq.Slice(1), result);
                else
                    result.Append(seq);
            }
        }

        private static void AppendDecodedHex(ReadOnlySpan<char> hex, StringBuilder result)
        {
            if (hex.IsEmpty || (hex.Length & 1) != 0)
                return;

            int byteCount = hex.Length >> 1;
            Span<byte> bytes = byteCount <= 128 ? stackalloc byte[byteCount] : new byte[byteCount];

            for (int i = 0; i < byteCount; i++)
            {
                if (!byte.TryParse(hex.Slice(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
                    return;
            }

            if (byteCount == 1)
            {
                result.Append(char.ConvertFromUtf32(bytes[0]));
            }
            else if (byteCount == 2 && bytes[0] == 0)
            {
                result.Append(char.ConvertFromUtf32(bytes[1]));
            }
            else
            {
                int charCount = System.Text.Encoding.UTF8.GetCharCount(bytes);
                Span<char> chars = charCount <= 128 ? stackalloc char[charCount] : new char[charCount];
                int written = System.Text.Encoding.UTF8.GetChars(bytes, chars);
                result.Append(chars.Slice(0, written));
            }
        }
    }
}
