using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Efferent.HL7.V2
{
    public class Segment : MessageElement
    {
        private FieldCollection _fieldList;
        private List<(int start, int length)> _fieldBoundaries;
        private bool _fieldBoundariesComputed;

        /// <summary>
        /// The fields of this segment. Built from the segment's text on first use.
        /// </summary>
        internal FieldCollection FieldList
        {
            get
            {
                EnsureParsed();
                return _fieldList;
            }
            set
            {
                EnsureParsed();
                _fieldList = value;
            }
        }

        internal int SequenceNo { get; set; }

        /// <summary>
        /// Gets or sets the name of the HL7 segment.
        /// </summary>
        public string Name { get; set; }

        /// <summary>
        /// Initializes a new instance of the <see cref="Segment"/> class with the specified encoding.
        /// </summary>
        /// <param name="encoding">The HL7 encoding rules to use for this segment.</param>
        public Segment(HL7Encoding encoding)
        {
            this.Encoding = encoding;
            _fieldList = new FieldCollection();
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="Segment"/> class with the specified name and encoding.
        /// </summary>
        /// <param name="name">The name of the segment (e.g., "MSH", "PID").</param>
        /// <param name="encoding">The HL7 encoding rules to use for this segment.</param>
        public Segment(string name, HL7Encoding encoding)
        {
            this.Name = name;
            this.Encoding = encoding;
            _fieldList = new FieldCollection();
        }

        /// <summary>
        /// Computes the field boundaries in the segment's raw text. Invoked lazily, the first time
        /// the fields are needed. Individual <see cref="Field"/> objects are created on demand
        /// when a specific field is accessed, not all at once.
        /// </summary>
        protected override void ProcessValue()
        {
            ReadOnlyMemory<char> memory = RawMemory;
            ReadOnlySpan<char> span = memory.Span;
            char fieldDelim = this.Encoding.FieldDelimiter;

            // Find the first field delimiter to skip the segment name (field 0 is segment name)
            int delimIdx = span.IndexOf(fieldDelim);
            if (delimIdx == -1)
                return; // no fields

            int start = delimIdx + 1;
            bool isMsh = this.Name == "MSH";

            _fieldBoundaries ??= new List<(int start, int length)>();
            _fieldBoundaries.Clear();

            int fieldStart = start;
            while (true)
            {
                int nextDelim = span.Slice(fieldStart).IndexOf(fieldDelim);
                int length = nextDelim < 0
                    ? span.Length - fieldStart
                    : nextDelim;

                _fieldBoundaries.Add((fieldStart, length));

                if (nextDelim < 0)
                    break;

                fieldStart += nextDelim + 1;
            }

            // For MSH, field 1 (the delimiter field) is at position 0 in the field list.
            // The boundaries list above starts with MSH.2, so insert a boundary for MSH.1 at the front.
            if (isMsh)
            {
                // MSH.1 is the field delimiter character itself, located at the first field delimiter position
                _fieldBoundaries.Insert(0, (delimIdx, 1));
            }

            _fieldBoundariesComputed = true;
        }

        /// <summary>
        /// Creates a <see cref="Field"/> for the given zero-based field index, slicing the
        /// segment's raw text at the precomputed boundary. Returns null if the index is out of range.
        /// </summary>
        /// <param name="zeroBasedIndex">The zero-based index of the field to create.</param>
        /// <returns>A <see cref="Field"/> slice for that position, or null if out of range.</returns>
        internal Field CreateField(int zeroBasedIndex)
        {
            if (!_fieldBoundariesComputed)
                ProcessValue();

            if (_fieldBoundaries == null || zeroBasedIndex < 0 || zeroBasedIndex >= _fieldBoundaries.Count)
                return null;

            var (start, length) = _fieldBoundaries[zeroBasedIndex];
            ReadOnlyMemory<char> part = RawMemory.Slice(start, length);

            // MSH.1 (index 0) is the delimiter character itself; MSH.2 (index 1) is the
            // delimiters field (e.g., "^~\&"). Both must not be decoded or split.
            bool isDelimitersField = this.Name == "MSH" && (zeroBasedIndex == 0 || zeroBasedIndex == 1);

            return new Field(part, this.Encoding, isDelimitersField);
        }

        /// <summary>
        /// Gets or creates the field at the given zero-based index, materializing fields
        /// in order from the segment's raw text up to the requested index.
        /// </summary>
        /// <param name="zeroBasedIndex">The zero-based index of the field.</param>
        /// <returns>The <see cref="Field"/> at that index, or null if out of range.</returns>
        internal Field GetField(int zeroBasedIndex)
        {
            // Materialize fields in order up to the requested index
            while (_fieldList.Count <= zeroBasedIndex)
            {
                Field f = CreateField(_fieldList.Count);
                if (f == null)
                    break;
                _fieldList.Add(f);
            }

            if (zeroBasedIndex < _fieldList.Count)
                return _fieldList[zeroBasedIndex];

            return null;
        }

        /// <summary>
        /// Creates a deep copy of the current segment, including all its fields and encoding.
        /// </summary>
        /// <returns>A new <see cref="Segment"/> instance with the same content and encoding.</returns>
        public Segment DeepCopy()
        {
            var newSegment = new Segment(this.Name, this.Encoding);
            newSegment.Value = this.Value;

            return newSegment;
        }

        /// <summary>
        /// Adds a new empty field to the segment.
        /// </summary>
        public void AddEmptyField()
        {
            this.AddNewField(string.Empty);
        }

        /// <summary>
        /// Adds a new field with the specified content at the end or at the specified position.
        /// </summary>
        /// <param name="content">The string content of the new field.</param>
        /// <param name="position">The one-based position to insert the field at; if -1, adds at the end.</param>
        public void AddNewField(string content, int position = -1)
        {
            this.AddNewField(new Field(content, this.Encoding), position);
        }

        /// <summary>
        /// Adds a new field with the specified content and delimiter flag.
        /// </summary>
        /// <param name="content">The string content of the new field.</param>
        /// <param name="isDelimiters">If true, marks the field as a delimiters field to prevent decoding.</param>
        public void AddNewField(string content, bool isDelimiters)
        {
            var newField = new Field(this.Encoding);

            if (isDelimiters)
                newField.IsDelimitersField = true; // Prevent decoding

            newField.Value = content;
            this.AddNewField(newField, -1);
        }

        /// <summary>
        /// Adds a new <see cref="Field"/> to the segment at the specified position or at the end.
        /// </summary>
        /// <param name="field">The <see cref="Field"/> object to add.</param>
        /// <param name="position">The one-based position to insert the field at; if -1, adds at the end.</param>
        /// <returns>True if the field was added successfully.</returns>
        /// <exception cref="HL7Exception">Thrown if the field cannot be added to the segment.</exception>
        public bool AddNewField(Field field, int position = -1)
        {
            try
            {
                if (position < 0)
                {
                    this.FieldList.Add(field);
                }
                else
                {
                    position--;
                    this.FieldList.Add(field, position);
                }

                return true;
            }
            catch (Exception ex)
            {
                throw new HL7Exception("Unable to add new field in segment " + this.Name + " Error - " + ex.Message, ex);
            }
        }

        /// <summary>
        /// Retrieves the field at the specified one-based position within the segment.
        /// </summary>
        /// <param name="position">The one-based position of the field to retrieve.</param>
        /// <returns>The <see cref="Field"/> at the specified position.</returns>
        /// <exception cref="HL7Exception">Thrown if the field at the specified position is not available.</exception>
        public Field Fields(int position)
        {
            position--;

            try
            {
                Field field = this.GetField(position);
                if (field == null)
                    throw new HL7Exception("Field not available");
                return field;
            }
            catch (Exception ex)
            {
                throw new HL7Exception("Field not available Error - " + ex.Message, ex);
            }
        }

        /// <summary>
        /// Gets all fields contained within the segment. All fields are materialized on demand.
        /// </summary>
        /// <returns>A list of all <see cref="Field"/> objects in the segment.</returns>
        public List<Field> GetAllFields()
        {
            EnsureParsed();

            // Materialize all fields from the parsed boundaries
            int boundaryCount = _fieldBoundaries?.Count ?? 0;
            for (int i = 0; i < boundaryCount; i++)
                _ = this.GetField(i);

            var allFields = new List<Field>(this.FieldList.Count);

            for (int i = 0; i < this.FieldList.Count; i++)
            {
                Field f = this.GetField(i);
                if (f != null)
                    allFields.Add(f);
            }

            return allFields;
        }

        /// <summary>
        /// Gets the sequence number of the segment within the message.
        /// </summary>
        /// <returns>The sequence number as an integer.</returns>
        public int GetSequenceNo()
        {
            return this.SequenceNo;
        }

        /// <summary>
        /// Serializes the segment into a string builder with proper HL7 encoding.
        /// </summary>
        /// <param name="strMessage">The <see cref="StringBuilder"/> to write the serialized segment to.</param>
        public void SerializeSegment(StringBuilder strMessage)
        {
            strMessage.Append(this.Name);

            EnsureParsed();

            // Materialize all fields from the parsed boundaries so they are in the field list.
            int boundaryCount = _fieldBoundaries?.Count ?? 0;
            for (int i = 0; i < boundaryCount; i++)
                _ = this.GetField(i);

            int fieldCount = this.FieldList.Count;

            if (fieldCount > 0)
                strMessage.Append(Encoding.FieldDelimiter);

            int startField = this.Name == "MSH" ? 1 : 0;

            for (int i = startField; i < fieldCount; i++)
            {
                if (i > startField)
                    strMessage.Append(Encoding.FieldDelimiter);

                this.GetField(i)?.AppendTo(strMessage);
            }

            strMessage.Append(Encoding.SegmentDelimiter);
        }

        /// <summary>
        /// Asynchronously serializes the segment into a <see cref="TextWriter"/> with proper HL7 encoding.
        /// </summary>
        /// <param name="writer">The <see cref="TextWriter"/> to write the serialized segment to.</param>
        /// <returns>A task representing the asynchronous serialization operation.</returns>
        public async Task SerializeSegmentAsync(TextWriter writer)
        {
            var sb = new StringBuilder();
            this.SerializeSegment(sb);
            await writer.WriteAsync(sb).ConfigureAwait(false);
        }

        /// <summary>
        /// Forces every lazily created child to be built.
        /// </summary>
        internal void ParseAll()
        {
            EnsureParsed();

            // Materialize all fields from the parsed boundaries
            int boundaryCount = _fieldBoundaries?.Count ?? 0;
            for (int i = 0; i < boundaryCount; i++)
                _ = this.GetField(i);

            for (int i = 0; i < this.FieldList.Count; i++)
                this.GetField(i)?.ParseAll();
        }
    }
}
