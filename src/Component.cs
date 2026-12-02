using System;
using System.Collections.Generic;
using System.Text;

namespace Efferent.HL7.V2
{
    /// <summary>
    /// Represents a Component of an HL7 V2 field. A Component may contain
    /// one or more SubComponents separated by the encoding's subcomponent delimiter.
    /// </summary>
    public class Component : MessageElement
    {
        private List<SubComponent> _subComponentList;
        private bool _isSubComponentized = false;
        private readonly bool isDelimiter = false;

        /// <summary>
        /// Internal list of subcomponents for this component. Built on first use.
        /// </summary>
        internal List<SubComponent> SubComponentList
        {
            get
            {
                EnsureParsed();
                return _subComponentList ??= new List<SubComponent>();
            }
            set
            {
                EnsureParsed();
                _subComponentList = value;
            }
        }

        /// <summary>
        /// True when this component contains multiple subcomponents.
        /// </summary>
        public bool IsSubComponentized
        {
            get
            {
                EnsureParsed();
                return _isSubComponentized;
            }
            set
            {
                EnsureParsed();
                _isSubComponentized = value;
            }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="Component"/> class.
        /// Use this constructor when constructing a delimiter marker or when the
        /// value will be set/processed later.
        /// </summary>
        /// <param name="encoding">The HL7 encoding instance describing delimiters.</param>
        /// <param name="isDelimiter">If true, this instance represents a delimiter token rather than a parsed value.</param>
        public Component(HL7Encoding encoding, bool isDelimiter = false)
        {
            this.isDelimiter = isDelimiter;
            this.Encoding = encoding;
        }

        /// <summary>
        /// Initializes a new <see cref="Component"/> from a raw string value and encoding.
        /// The value will be processed into subcomponents when required.
        /// </summary>
        /// <param name="pValue">The raw component string value.</param>
        /// <param name="encoding">The HL7 encoding instance describing delimiters.</param>
        public Component(string pValue, HL7Encoding encoding)
        {
            this.Encoding = encoding;
            this.Value = pValue;
        }

        /// <summary>
        /// Initializes a component over a slice of the original message (no copy).
        /// </summary>
        internal Component(ReadOnlyMemory<char> raw, HL7Encoding encoding)
        {
            this.Encoding = encoding;
            this.SetRaw(raw);
        }

        /// <summary>
        /// Parse the component's current value into SubComponent objects using the
        /// encoding's SubComponentDelimiter. If the instance was created as a delimiter
        /// token, the whole value is treated as a single subcomponent.
        /// Invoked lazily, the first time the subcomponents are needed.
        /// </summary>
        protected override void ProcessValue()
        {
            if (this.isDelimiter)
            {
                SubComponent subComponent = new SubComponent(this.Value, this.Encoding);
                (_subComponentList ??= new List<SubComponent>()).Add(subComponent);
                return;
            }

            ReadOnlyMemory<char> memory = RawMemory;
            ReadOnlySpan<char> span = memory.Span;
            char subCompDelim = this.Encoding.SubComponentDelimiter;
            int start = 0;

            List<SubComponent> list = _subComponentList ??= new List<SubComponent>();
            list.Clear();

            while (true)
            {
                int nextDelim = span.Slice(start).IndexOf(subCompDelim);

                ReadOnlyMemory<char> part = nextDelim < 0
                    ? memory.Slice(start)
                    : memory.Slice(start, nextDelim);

                list.Add(new SubComponent(part, this.Encoding));

                if (nextDelim < 0)
                    break;

                start += nextDelim + 1;
            }

            _isSubComponentized = list.Count > 1;
        }

        /// <summary>
        /// Returns the SubComponent at the given 1-based position.
        /// Throws an <see cref="HL7Exception"/> if the requested position is not available.
        /// </summary>
        /// <param name="position">1-based index of the subcomponent to retrieve.</param>
        /// <returns>The <see cref="SubComponent"/> at the requested position.</returns>
        public SubComponent SubComponents(int position)
        {
            position--;

            try
            {
                return SubComponentList[position];
            }
            catch (Exception ex)
            {
                throw new HL7Exception("SubComponent not available Error-" + ex.Message, ex);
            }
        }

        /// <summary>
        /// Attempts to retrieve the subcomponent at the specified one-based position within the component.
        /// </summary>
        /// <param name="position">1-based index of the subcomponent to retrieve.</param>
        /// <param name="subComponent">When this method returns, contains the <see cref="SubComponent"/> at the
        /// specified position if it exists; otherwise, <c>null</c>.</param>
        /// <returns><c>true</c> if the subcomponent exists at the specified position; otherwise, <c>false</c>.</returns>
        public bool TryGetSubComponent(int position, out SubComponent subComponent)
        {
            position--;
            subComponent = null;

            if (position >= 0 && position < SubComponentList.Count)
            {
                subComponent = SubComponentList[position];
                return true;
            }

            return false;
        }

        /// <summary>
        /// Returns the full list of SubComponents for this Component.
        /// </summary>
        /// <returns>List of <see cref="SubComponent"/> objects (may be empty).</returns>
        public List<SubComponent> SubComponents()
        {
            return SubComponentList;
        }

        /// <summary>
        /// Appends the serialized (encoded) form of this component.
        /// While the component has not been split yet, it is written straight from its raw text
        /// without creating any child objects.
        /// </summary>
        internal void AppendTo(StringBuilder sb, HL7Encoding enc)
        {
            if (IsUnparsed && !this.isDelimiter)
            {
                ReadOnlySpan<char> span = RawMemory.Span;
                char delim = enc.SubComponentDelimiter;
                int start = 0;

                while (true)
                {
                    int idx = span.Slice(start).IndexOf(delim);

                    if (idx < 0)
                    {
                        enc.AppendReencoded(sb, span.Slice(start));
                        return;
                    }

                    enc.AppendReencoded(sb, span.Slice(start, idx));
                    sb.Append(delim);
                    start += idx + 1;
                }
            }

            List<SubComponent> subs = SubComponentList;

            if (subs.Count > 0)
            {
                for (int i = 0; i < subs.Count; i++)
                {
                    if (i > 0)
                        sb.Append(enc.SubComponentDelimiter);

                    sb.Append(enc.Encode(subs[i].Value));
                }
            }
            else
            {
                sb.Append(enc.Encode(this.Value));
            }
        }

        /// <summary>
        /// Forces every lazily created child to be built.
        /// </summary>
        internal void ParseAll()
        {
            _ = SubComponentList;
        }
    }
}
