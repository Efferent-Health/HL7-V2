using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Efferent.HL7.V2
{
    public class Field : MessageElement
    {
        private List<Field> _RepetitionList;
        private ComponentCollection _componentList;
        private bool _isComponentized = false;
        private bool _hasRepetitions = false;

        /// <summary>
        /// The components of this field. Built on first use.
        /// </summary>
        internal ComponentCollection ComponentList
        {
            get
            {
                EnsureParsed();
                return _componentList ??= new ComponentCollection();
            }
            set
            {
                EnsureParsed();
                _componentList = value;
            }
        }

        public bool IsComponentized
        {
            get
            {
                EnsureParsed();
                return _isComponentized;
            }
            set
            {
                EnsureParsed();
                _isComponentized = value;
            }
        }

        public bool HasRepetitions
        {
            get
            {
                EnsureParsed();
                return _hasRepetitions;
            }
            set
            {
                EnsureParsed();
                _hasRepetitions = value;
            }
        }

        public bool IsDelimitersField { get; set; } = false;

        internal List<Field> RepetitionList
        {
            get
            {
                EnsureParsed();
                return _RepetitionList ??= new List<Field>();
            }
            set
            {
                EnsureParsed();
                _RepetitionList = value;
            }
        }

        /// <summary>
        /// Splits the field into repetitions or components. Invoked lazily, the first time
        /// the field's structure is needed. The pieces are slices of the field's own text.
        /// </summary>
        protected override void ProcessValue()
        {
            if (this.IsDelimitersField)  // Special case for the delimiters fields (MSH)
            {
                var subcomponent = new SubComponent(this.RawValue, this.Encoding);

                ComponentCollection delimiterComponents = _componentList ??= new ComponentCollection();
                delimiterComponents.Clear();
                Component component = new Component(this.Encoding, true);

                component.SubComponentList.Add(subcomponent);

                delimiterComponents.Add(component);
                return;
            }

            ReadOnlyMemory<char> memory = RawMemory;
            ReadOnlySpan<char> span = memory.Span;
            char repeatDelim = this.Encoding.RepeatDelimiter;
            char componentDelim = this.Encoding.ComponentDelimiter;

            _hasRepetitions = span.IndexOf(repeatDelim) >= 0;

            if (_hasRepetitions)
            {
                var repetitions = new List<Field>();
                _RepetitionList = repetitions;
                int start = 0;

                while (true)
                {
                    int nextDelim = span.Slice(start).IndexOf(repeatDelim);

                    ReadOnlyMemory<char> part = nextDelim < 0
                        ? memory.Slice(start)
                        : memory.Slice(start, nextDelim);

                    repetitions.Add(new Field(part, this.Encoding, false));

                    if (nextDelim < 0)
                        break;

                    start += nextDelim + 1;
                }
            }
            else
            {
                var components = new ComponentCollection();
                _componentList = components;
                int start = 0;

                while (true)
                {
                    int nextDelim = span.Slice(start).IndexOf(componentDelim);

                    ReadOnlyMemory<char> part = nextDelim < 0
                        ? memory.Slice(start)
                        : memory.Slice(start, nextDelim);

                    components.Add(new Component(part, this.Encoding));

                    if (nextDelim < 0)
                        break;

                    start += nextDelim + 1;
                }

                _isComponentized = components.Count > 1;
            }
        }

        public Field(HL7Encoding encoding)
        {
            this.Encoding = encoding;
        }

        public Field(string value, HL7Encoding encoding)
        {
            this.Encoding = encoding;
            this.Value = value;
        }

        /// <summary>
        /// Initializes a field over a slice of the original message (no copy).
        /// </summary>
        internal Field(ReadOnlyMemory<char> raw, HL7Encoding encoding, bool isDelimitersField)
        {
            this.Encoding = encoding;
            this.IsDelimitersField = isDelimitersField;
            this.SetRaw(raw);
        }

        /// <summary>
        /// Adds a new component to the component list of the field.
        /// </summary>
        /// <param name="com">The component to add.</param>
        /// <returns>True if the component was added successfully.</returns>
        /// <exception cref="HL7Exception">Thrown when unable to add the new component.</exception>
        public bool AddNewComponent(Component com)
        {
            try
            {
                this.ComponentList.Add(com);
                return true;
            }
            catch (Exception ex)
            {
                throw new HL7Exception("Unable to add new component Error - " + ex.Message, ex);
            }
        }

        /// <summary>
        /// Adds a new component to the component list of the field at the specified position.
        /// </summary>
        /// <param name="component">The component to add.</param>
        /// <param name="position">The position at which to add the component (1-based index).</param>
        /// <returns>True if the component was added successfully.</returns>
        /// <exception cref="HL7Exception">Thrown when unable to add the new component.</exception>
        public bool AddNewComponent(Component component, int position)
        {
            try
            {
                this.ComponentList.Add(component, position);
                return true;
            }
            catch (Exception ex)
            {
                throw new HL7Exception("Unable to add new component Error - " + ex.Message, ex);
            }
        }

        /// <summary>
        /// Retrieves the component at the specified position.
        /// </summary>
        /// <param name="position">The position of the component to retrieve (1-based index).</param>
        /// <returns>The component at the specified position.</returns>
        /// <exception cref="HL7Exception">Thrown when the component is not available at the specified position.</exception>
        public Component Components(int position)
        {
            position--;

            try
            {
                return ComponentList[position];
            }
            catch (Exception ex)
            {
                throw new HL7Exception("Component not available Error - " + ex.Message, ex);
            }
        }

        /// <summary>
        /// Attempts to retrieve the component at the specified one-based position within the field.
        /// </summary>
        /// <param name="position">The one-based position of the component to retrieve.</param>
        /// <param name="component">When this method returns, contains the <see cref="Component"/> at the specified
        /// position if it exists; otherwise, <c>null</c>.</param>
        /// <returns><c>true</c> if the component exists at the specified position; otherwise, <c>false</c>.</returns>
        public bool TryGetComponent(int position, out Component component)
        {
            position--;
            component = this.ComponentList[position];
            return component != null;
        }

        /// <summary>
        /// Retrieves all components of the field.
        /// </summary>
        /// <returns>A list of all components in the field.</returns>
        public List<Component> Components()
        {
            return ComponentList;
        }

        /// <summary>
        /// Retrieves all repetitions of the field if any exist.
        /// </summary>
        /// <returns>A list of field repetitions if they exist; otherwise, null.</returns>
        public List<Field> Repetitions()
        {
            if (this.HasRepetitions)
                return RepetitionList;

            return null;
        }

        /// <summary>
        /// Retrieves a specific repetition of the field.
        /// </summary>
        /// <param name="repetitionNumber">The repetition number to retrieve (1-based index).</param>
        /// <returns>The field repetition at the specified repetition number if it exists; otherwise, null.</returns>
        public Field Repetitions(int repetitionNumber)
        {
            if (this.HasRepetitions)
                return RepetitionList[repetitionNumber - 1];

            return null;
        }

        /// <summary>
        /// Attempts to retrieve the repetition at the specified one-based repetition number.
        /// </summary>
        /// <param name="repetitionNumber">The repetition number to retrieve (1-based index).</param>
        /// <param name="repetition">When this method returns, contains the <see cref="Field"/> repetition at the
        /// specified repetition number if it exists; otherwise, <c>null</c>.</param>
        /// <returns><c>true</c> if the repetition exists at the specified repetition number; otherwise, <c>false</c>.</returns>
        public bool TryGetRepetition(int repetitionNumber, out Field repetition)
        {
            repetition = null;

            if (this.HasRepetitions && repetitionNumber >= 1 && repetitionNumber <= RepetitionList.Count)
            {
                repetition = RepetitionList[repetitionNumber - 1];
                return true;
            }

            return false;
        }

        /// <summary>
        /// Removes any trailing components that have empty values from the component list.
        /// </summary>
        /// <returns>True if the operation was successful.</returns>
        /// <exception cref="HL7Exception">Thrown when an error occurs while removing trailing components.</exception>
        public bool RemoveEmptyTrailingComponents()
        {
            try
            {
                ComponentCollection components = ComponentList;

                for (var eachComponent = components.Count - 1; eachComponent >= 0; eachComponent--)
                {
                    if (components[eachComponent].Value == "")
                        components.Remove(components[eachComponent]);
                    else
                        break;
                }

                return true;
            }
            catch (Exception ex)
            {
                throw new HL7Exception("Error removing trailing components - " + ex.Message, ex);
            }
        }

        /// <summary>
        /// Adds a field to the list of repeating fields.
        /// </summary>
        /// <param name="field">The field to add as a repetition.</param>
        /// <exception cref="HL7Exception">
        /// Thrown when the field is not marked as having repetitions (HasRepetitions must be true).
        /// </exception>
        public void AddRepeatingField(Field field)
        {
            if (!this.HasRepetitions)
                throw new HL7Exception("Repeating field must have repetitions (HasRepetitions = true)");

            RepetitionList.Add(field);
        }

        /// <summary>
        /// Serializes a field into a string with proper encoding.
        /// </summary>
        /// <param name="strMessage">A StringBuilder to write the serialized field into.</param>
        public void SerializeField(StringBuilder strMessage)
        {
            this.AppendComponents(strMessage);
        }

        /// <summary>
        /// Asynchronously serializes a field into a TextWriter with proper encoding.
        /// </summary>
        /// <param name="writer">A TextWriter to write the serialized field into.</param>
        /// <returns>A task representing the asynchronous serialization operation.</returns>
        public async Task SerializeFieldAsync(TextWriter writer)
        {
            var sb = new StringBuilder();
            this.AppendComponents(sb);
            await writer.WriteAsync(sb).ConfigureAwait(false);
        }

        /// <summary>
        /// Serializes the components of this field (the repetitions are handled by the caller).
        /// </summary>
        private void AppendComponents(StringBuilder sb)
        {
            ComponentCollection components = this.ComponentList;

            if (components.Count > 0)
            {
                int indexCom = 0;

                foreach (Component com in components)
                {
                    indexCom++;

                    com.AppendTo(sb, this.Encoding);

                    if (indexCom < components.Count)
                        sb.Append(this.Encoding.ComponentDelimiter);
                }
            }
            else
            {
                sb.Append(this.Encoding.Encode(this.Value));
            }
        }

        /// <summary>
        /// Serializes this field the way a segment needs it: delimiter fields are written as they are,
        /// repetitions are joined with the repetition delimiter, and fields that were never split
        /// are written straight from their raw text.
        /// </summary>
        internal void AppendTo(StringBuilder sb)
        {
            if (this.IsDelimitersField)
            {
                sb.Append(this.UndecodedValue);
                return;
            }

            if (this.IsUnparsed)
            {
                this.AppendRawReencoded(sb);
                return;
            }

            if (this.HasRepetitions)
            {
                List<Field> repetitions = this.RepetitionList;

                for (int j = 0; j < repetitions.Count; j++)
                {
                    if (j > 0)
                        sb.Append(this.Encoding.RepeatDelimiter);

                    repetitions[j].AppendComponents(sb);
                }
            }
            else
            {
                this.AppendComponents(sb);
            }
        }

        /// <summary>
        /// Writes an unparsed field by walking its raw text once. Every piece between delimiters
        /// is decoded and re-encoded (as parsing and serializing would do); the delimiters are copied.
        /// </summary>
        private void AppendRawReencoded(StringBuilder sb)
        {
            HL7Encoding enc = this.Encoding;
            ReadOnlySpan<char> span = RawMemory.Span;
            char repeatDelim = enc.RepeatDelimiter;
            char componentDelim = enc.ComponentDelimiter;
            char subComponentDelim = enc.SubComponentDelimiter;
            int start = 0;

            while (true)
            {
                int idx = span.Slice(start).IndexOfAny(repeatDelim, componentDelim, subComponentDelim);

                if (idx < 0)
                {
                    enc.AppendReencoded(sb, span.Slice(start));
                    return;
                }

                enc.AppendReencoded(sb, span.Slice(start, idx));
                sb.Append(span[start + idx]);
                start += idx + 1;
            }
        }

        /// <summary>
        /// Forces every lazily created child to be built.
        /// </summary>
        internal void ParseAll()
        {
            foreach (Component component in ComponentList)
                component?.ParseAll();

            if (HasRepetitions)
            {
                foreach (Field repetition in RepetitionList)
                    repetition.ParseAll();
            }
        }
    }
}
