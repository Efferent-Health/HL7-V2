using System;

namespace Efferent.HL7.V2
{
    /// <summary>
    /// Serves as the abstract base class for all HL7 message elements,
    /// handling value encoding and decoding.
    /// </summary>
    /// <remarks>
    /// Elements created by the message parser do not copy their text. They keep a
    /// <see cref="ReadOnlyMemory{T}"/> slice of the original message, and the child
    /// elements (fields, components, sub-components) are only created when something
    /// asks for them. Reading or writing <see cref="Value"/> behaves exactly as before.
    /// </remarks>
    public abstract class MessageElement
    {
        // The raw (still encoded) text, either as a string or as a slice of a larger string.
        private string _raw = string.Empty;
        private ReadOnlyMemory<char> _slice;
        private bool _isSlice;

        // True when the raw text changed (or was never split) and the children must be (re)built.
        private bool _unparsed;

        /// <summary>
        /// Gets or sets the value of the message element.
        /// Automatically decodes encoded HL7 values when getting.
        /// Setting the value schedules the child elements to be rebuilt the next time they are used.
        /// </summary>
        public string Value
        {
            get
            {
                string raw = RawValue;
                return raw == Encoding.PresentButNull ? null : Encoding.Decode(raw);
            }
            set
            {
                _raw = value;
                _slice = default;
                _isSlice = false;
                _unparsed = true;
            }
        }

        /// <summary>
        /// Gets the raw encoded string value without decoding.
        /// </summary>
        public string UndecodedValue
        {
            get
            {
                string raw = RawValue;
                return raw == Encoding.PresentButNull ? null : raw;
            }
        }

        /// <summary>
        /// Gets the HL7 encoding characters used for this element.
        /// </summary>
        public HL7Encoding Encoding { get; protected set; }

        /// <summary>
        /// Gets the raw encoded text as a string. When the element was created from a slice of
        /// the original message, the string is created (and cached) on first use.
        /// </summary>
        protected string RawValue
        {
            get
            {
                if (_isSlice && _raw == null)
                    _raw = _slice.ToString();

                return _raw;
            }
        }

        /// <summary>
        /// Gets the raw encoded text without allocating.
        /// </summary>
        protected ReadOnlyMemory<char> RawMemory => _isSlice ? _slice : _raw.AsMemory();

        /// <summary>
        /// True while the raw text has not been split into child elements yet. In that state the
        /// raw text is the single source of truth for this element.
        /// </summary>
        internal bool IsUnparsed => _unparsed;

        /// <summary>
        /// Points this element at a slice of the original message, without copying it.
        /// </summary>
        internal void SetRaw(ReadOnlyMemory<char> raw)
        {
            _slice = raw;
            _raw = null;
            _isSlice = true;
            _unparsed = true;
        }

        /// <summary>
        /// Builds the child elements if they are out of date. Called by every accessor
        /// that exposes children.
        /// </summary>
        protected void EnsureParsed()
        {
            if (_unparsed)
            {
                _unparsed = false;
                ProcessValue();
            }
        }

        /// <summary>
        /// Splits the raw value into child elements.
        /// This abstract method is intended to be implemented by subclasses and is invoked lazily.
        /// </summary>
        protected abstract void ProcessValue();
    }
}
