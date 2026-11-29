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

        private SearchValues<char> CharsThatMightNeedEncoding()
        {
            if (_invalidChars)
            {
                _charsThatMightNeedEncoding = SearchValues.Create(new[] { '<', '\r', '\n', FieldDelimiter, ComponentDelimiter, RepeatDelimiter, EscapeCharacter, SubComponentDelimiter });
                _invalidChars = false;
            }
            return _charsThatMightNeedEncoding;
        }

        /// <summary>
        /// Appends <c>Encode(Decode(raw))</c> to the builder, which is what happens to every piece of text
        /// when a message is parsed and serialized again. When the text has no escape sequences and
        /// nothing that needs encoding (the usual case), it is copied as it is and nothing is allocated.
        /// </summary>
        /// <param name="sb">The builder to append to.</param>
        /// <param name="raw">The raw (still encoded) text of one piece between delimiters.</param>
        internal void AppendReencoded(StringBuilder sb, ReadOnlySpan<char> raw)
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

            string text = raw.ToString();
            sb.Append(Encode(text == PresentButNull ? null : Decode(text)));
        }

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
        public  string Encode(string val)
        {
            if (val == null)
                return PresentButNull;

            if (val.Length == 0)
                return val;

            // If there's nothing that needs encoding, just return the value as-is
            if (val.AsSpan().IndexOfAny(CharsThatMightNeedEncoding()) < 0)
                return val;

            var sb = new StringBuilder();

            for (int i = 0; i < val.Length; i++)
            {
                char c = val[i];

                bool continueEncoding = true;
                if (c == '<')
                {
                    continueEncoding = false;
                    // special case <B>
                    if (val.Length >= i + 3 && val[i+1] == 'B' && val[i+2] == '>')
                    {
                        sb.Append(this.EscapeCharacter);
                        sb.Append('H');
                        sb.Append(this.EscapeCharacter);
                        i += 2; // +1 in loop
                    }
                    // special case </B>
                    else if (val.Length >= i + 4 && val[i + 1] == '/' && val[i + 2] == 'B' && val[i + 3] == '>')
                    {
                        sb.Append(this.EscapeCharacter);
                        sb.Append('N');
                        sb.Append(this.EscapeCharacter);
                        i += 3; // +1 in loop
                    }
                    // special case <BR>
                    else if (val.Length >= i + 4 && val[i + 1] == 'B' && val[i + 2] == 'R' && val[i + 3] == '>')
                    {
                        sb.Append(this.EscapeCharacter);
                        sb.Append(".br");
                        sb.Append(this.EscapeCharacter);
                        i += 3; // +1 in loop
                    }
                    else
                    {
                        continueEncoding = true;
                    }
                }

                if (continueEncoding)
                {
                    if (c == this.ComponentDelimiter)
                    {
                        sb.Append(this.EscapeCharacter);
                        sb.Append('S');
                        sb.Append(this.EscapeCharacter);
                    }
                    else if (c == this.EscapeCharacter)
                    {
                        sb.Append(this.EscapeCharacter);
                        sb.Append('E');
                        sb.Append(this.EscapeCharacter);
                    }
                    else if (c == this.FieldDelimiter)
                    {
                        sb.Append(this.EscapeCharacter);
                        sb.Append('F');
                        sb.Append(this.EscapeCharacter);
                    }
                    else if (c == this.RepeatDelimiter)
                    {
                        sb.Append(this.EscapeCharacter);
                        sb.Append('R');
                        sb.Append(this.EscapeCharacter);
                    }
                    else if (c == this.SubComponentDelimiter)
                    {
                        sb.Append(this.EscapeCharacter);
                        sb.Append('T');
                        sb.Append(this.EscapeCharacter);
                    }
                    else if (c == 10 || c == 13) // All other non-visible characters will be preserved
                    {
                        string v = string.Format(CultureInfo.InvariantCulture, "{0:X2}", (int)c);

                        if ((v.Length % 2) != 0) // make number of digits even, this test would only be needed for values > 0xFF
                            v = "0" + v;

                        sb.Append(this.EscapeCharacter);
                        sb.Append('X');
                        sb.Append(v);
                        sb.Append(this.EscapeCharacter);
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
            }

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

            // Most values have no escape sequences: one vectorized scan, and nothing else to do
            if (encodedValue.IndexOf(EscapeCharacter) < 0)
                return encodedValue;

            if (string.IsNullOrWhiteSpace(encodedValue))
                return encodedValue;

            var result = new StringBuilder();

            for (int i = 0; i < encodedValue.Length; i++)
            {
                char c = encodedValue[i];

                if (c != this.EscapeCharacter)
                {
                    result.Append(c);
                    continue;
                }

                i++;
                int li = encodedValue.IndexOf(this.EscapeCharacter, i);

                if (li == -1)
                {
                    // throw new HL7Exception("Invalid escape sequence in HL7 string");
                    result.Append(this.EscapeCharacter);

                    if (i<encodedValue.Length)
                        result.Append(encodedValue[i]);
                    continue;
                }

                string seq = encodedValue.Substring(i, li-i);
                i = li;

                if (seq.Length == 0)
                    continue;

                switch (seq)
                {
                    case "H": // Start higlighting
                        result.Append("<B>");
                        break;
                    case "N": // normal text (end highlighting)
                        result.Append("</B>");
                        break;
                    case "F": // field separator
                        result.Append(this.FieldDelimiter);
                        break;
                    case "S": // component separator
                        result.Append(this.ComponentDelimiter);
                        break;
                    case "T": // subcomponent separator
                        result.Append(this.SubComponentDelimiter);
                        break;
                    case "R": // repetition separator
                        result.Append(this.RepeatDelimiter);
                        break;
                    case "E": // escape character
                        result.Append(this.EscapeCharacter);
                        break;
                    case ".br":
                        result.Append("<BR>");
                        break;
                    default:
                        if (seq[0]=='X')
                            result.Append(DecodeHexString(seq.Substring(1)));
                        else
                            result.Append(seq);
                        break;
                }
            }

            return result.ToString();
        }

        /// <summary>
        /// Decodes a hexadecimal string representation into its corresponding Unicode string.
        /// </summary>
        /// <param name="hex">A string containing hexadecimal digits representing encoded bytes.</param>
        /// <returns>The decoded Unicode string.</returns>
        public static string DecodeHexString(string hex)
        {
            int numberChars = hex.Length;
            byte[] bytes = new byte[numberChars / 2];

            for (int i = 0; i < numberChars; i += 2)
                bytes[i / 2] = Convert.ToByte(hex.Substring(i, 2), 16);

            string str;

            if (bytes.Length == 1)
                // str = Encoding.ASCII.GetString(bytes);
                str = char.ConvertFromUtf32(bytes[0]);
            else if (bytes.Length == 2 && bytes[0] == 0)
                str = char.ConvertFromUtf32(bytes[1]);
            else
                str = Encoding.UTF8.GetString(bytes);

            return str;
        }
    }
}
