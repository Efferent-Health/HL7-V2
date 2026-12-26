using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Efferent.HL7.V2
{
    public class Message
    {
        private List<ReadOnlyMemory<char>> allSegments = null;
        internal Dictionary<string, List<Segment>> SegmentList { get; set; } = new Dictionary<string, List<Segment>>();

        public string HL7Message { get; set; }
        public string Version { get; set; }
        public string MessageStructure { get; set; }
        public string MessageControlID { get; set; }
        public string ProcessingID { get; set; }
        public int SegmentCount { get; set; }
        public HL7Encoding Encoding { get; set; } = new HL7Encoding();

        private const char _queryDelimiter = '.';

        public Message()
        {
        }

        public Message(string strMessage)
        {
            HL7Message = strMessage;
        }

        public override bool Equals(object obj)
        {
            if (obj is Message)
                return this.Equals((obj as Message).HL7Message);

            if (obj is string)
            {
                var arr1 = this.HL7Message.Split(this.Encoding.SegmentDelimiter.ToCharArray(), StringSplitOptions.RemoveEmptyEntries);
                var arr2 = (obj as string).Split(this.Encoding.SegmentDelimiter.ToCharArray(), StringSplitOptions.RemoveEmptyEntries);

                DecodeHexaSequences(arr1);

                return arr1.SequenceEqual(arr2);
            }

            return false;
        }

        public override int GetHashCode()
        {
            return this.HL7Message.GetHashCode();
        }

        /// <summary>
        /// Parse the HL7 message in text format
        /// </summary>
        /// <param name="bypassValidation">To parse the message without any validation.</param>
        /// <remarks>Do not use for new messages or messages with added segemnts</remarks>
        /// <exception cref="HL7Exception">Error when parsing the message</exception>
        /// <returns>boolean</returns>
        public bool ParseMessage(bool bypassValidation = false)
        {
            return this.ParseMessage(bypassValidation, false);
        }

        /// <summary>
        /// Parse the HL7 message in text format
        /// </summary>
        /// <param name="bypassValidation">To parse the message without any validation.</param>
        /// <param name="verifyRoundTrip">
        /// When true, the parsed message is serialized again and compared with the original text, and the
        /// result of the comparison is returned. This costs about as much as the parse itself, and it forces
        /// every field of the message to be examined. When false (the default of the other overload),
        /// the method returns true as soon as the message has been parsed.
        /// </param>
        /// <remarks>Do not use for new messages or messages with added segemnts</remarks>
        /// <exception cref="HL7Exception">Error when parsing the message</exception>
        /// <returns>
        /// True when the message was parsed (and, if <paramref name="verifyRoundTrip"/> is true,
        /// serializing it again gives back the original text).
        /// </returns>
        public bool ParseMessage(bool bypassValidation, bool verifyRoundTrip)
        {
            bool isParsed = false;
            bool isValid;

            try
            {
                if (!bypassValidation)
                    isValid = this.validateMessage();
                else
                    isValid = true;
            }
            catch (HL7Exception)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new HL7Exception("Unhandled Exception in validation - " + ex.Message, HL7Exception.BadMessage, ex);
            }

            if (isValid)
            {
                try
                {
                    if (this.allSegments == null || this.allSegments.Count <= 0)
                        this.allSegments = MessageHelper.SplitMessageMemory(HL7Message);

                    int segSeqNo = 0;

                    // Segments are slices of the message text; their fields are only created when used
                    foreach (ReadOnlyMemory<char> segmentText in this.allSegments)
                    {
                        ReadOnlySpan<char> span = segmentText.Span;

                        if (span.IsWhiteSpace())
                            continue;

                        Segment newSegment = new Segment(this.Encoding)
                        {
                            Name = MessageHelper.GetSegmentName(span.Slice(0, 3)),
                            SequenceNo = segSeqNo++
                        };

                        newSegment.SetRaw(segmentText);

                        this.AddNewSegment(newSegment);
                    }

                    this.SegmentCount = segSeqNo;

                    if (verifyRoundTrip)
                    {
                        string strSerializedMessage;

                        try
                        {
                            strSerializedMessage = this.SerializeMessage(false);
                        }
                        catch (HL7Exception ex)
                        {
                            throw new HL7Exception("Failed to serialize parsed message with error - " + ex.Message, HL7Exception.ParsingError, ex);
                        }

                        if (!string.IsNullOrEmpty(strSerializedMessage))
                        {
                            this.Encoding.EvaluateSegmentDelimiter(this.HL7Message);

                            if (this.Equals(strSerializedMessage))
                                isParsed = true;
                        }
                        else
                        {
                            throw new HL7Exception("Unable to serialize to original message - ", HL7Exception.ParsingError);
                        }
                    }
                    else
                    {
                        if (segSeqNo == 0)
                            throw new HL7Exception("Unable to serialize to original message - ", HL7Exception.ParsingError);

                        // The validation (which was skipped when bypassing it) is what detects the segment delimiter
                        if (bypassValidation)
                            this.Encoding.EvaluateSegmentDelimiter(this.HL7Message);

                        isParsed = true;
                    }
                }
                catch (Exception ex)
                {
                    throw new HL7Exception("Failed to parse the message with error - " + ex.Message, HL7Exception.ParsingError, ex);
                }
            }

            return isParsed;
        }

        /// <summary>
        /// Forces every segment, field, component and sub-component of the message to be created now.
        /// </summary>
        /// <remarks>
        /// Parsing is lazy: the parts of the message that are read are created on first use. A message that is
        /// only read from a single thread does not need this. Call it once after parsing if the same message
        /// will be read from several threads at the same time, because creating parts on first use is not thread safe.
        /// </remarks>
        public void ForceFullParse()
        {
            foreach (List<Segment> segments in SegmentList.Values)
            {
                foreach (Segment segment in segments)
                    segment.ParseAll();
            }
        }

        /// <summary>
        /// Serialize the message in text format
        /// </summary>
        /// <param name="validate">Validate the message before serializing</param>
        /// <remarks>Only use true in when serializing a previously existing message</remarks>
        /// <exception cref="HL7Exception">Error when validating or serializing the message</exception>
        /// <returns>string with HL7 message</returns>
        public string SerializeMessage(bool validate = false)
        {
            var strMessage = new StringBuilder(this.HL7Message?.Length ?? 256);

            this.AppendSerializedMessage(strMessage);

            return strMessage.ToString();
        }

        /// <summary>
        /// Writes all the segments, in order, into the string builder.
        /// </summary>
        private void AppendSerializedMessage(StringBuilder strMessage)
        {
            List<Segment> _segListOrdered = getAllSegmentsInOrder();

            try
            {
                foreach (var seg in _segListOrdered)
                {
                    seg.SerializeSegment(strMessage);
                }
            }
            catch (Exception ex)
            {
                throw new HL7Exception("Failed to serialize the message with error - " + ex.Message, HL7Exception.SerializationError, ex);
            }
        }

        /// <summary>
        /// Serializes the message to a Stream
        /// </summary>
        /// <param name="stream">The Stream to write to</param>
        /// <param name="validate">Validate the message before serializing</param>
        /// <remarks>Uses UTF-8 encoding. Use the overload with a StreamWriter parameter to control this behaviour.</remarks>
        /// <remarks>Only use true when serializing a previously existing message</remarks>
        /// <exception cref="HL7Exception">Error when validating or serializing the message</exception>
        public async Task SerializeMessageAsync(Stream stream, bool validate = false)
        {
            using var streamWriter = new StreamWriter(stream, System.Text.Encoding.UTF8, 1024, true);
            await SerializeMessageAsync(streamWriter, validate);
        }

        /// <summary>
        /// Serializes the message to a TextWriter
        /// </summary>
        /// <param name="streamWriter">The TextWriter to use</param>
        /// <param name="validate">Validate the message before serializing</param>
        /// <remarks>Only use true when serializing a previously existing message</remarks>
        /// <exception cref="HL7Exception">Error when validating or serializing the message</exception>
        public async Task SerializeMessageAsync(TextWriter streamWriter, bool validate = false)
        {
            if (validate && !this.validateMessage())
                throw new HL7Exception("Failed to validate the updated message", HL7Exception.BadMessage);

            // The message is built in memory (no per-segment awaits), then handed to the writer in one go
            var strMessage = new StringBuilder(this.HL7Message?.Length ?? 256);

            this.AppendSerializedMessage(strMessage);

            try
            {
                await streamWriter.WriteAsync(strMessage).ConfigureAwait(false);
                await streamWriter.FlushAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                throw new HL7Exception("Failed to serialize the message with error - " + ex.Message, HL7Exception.SerializationError, ex);
            }
        }

        /// <summary>
        /// Get the Value of specific Field/Component/SubComponent
        /// </summary>
        /// <param name="strValueFormat">Field/Component position in format SEGMENTNAME.FieldIndex.ComponentIndex.SubComponentIndex example PID.5.2</param>
        /// <exception cref="HL7Exception">Error if field/component index is not valid</exception>
        /// <returns>Value of specified field/component/subcomponent</returns>
        public string GetValue(string strValueFormat)
        {
            // The query is read in place: no Split, no intermediate strings
            Span<int> starts = stackalloc int[4];
            Span<int> lengths = stackalloc int[4];

            if (!TryParseQuery(strValueFormat, starts, lengths, out int comCount))
                throw new HL7Exception("Request format is not valid: " + strValueFormat);

            ReadOnlySpan<char> query = strValueFormat.AsSpan();

            if (!MessageHelper.TryParseSegmentRef(query.Slice(starts[0], lengths[0]), out ReadOnlySpan<char> segCode, out int repIndex))
                throw new HL7Exception("Request format is not valid: " + strValueFormat);

            int segmentOccurrence = repIndex > 0 ? repIndex - 1 : 0;
            string segmentName = MessageHelper.GetSegmentName(segCode);

            if (!SegmentList.TryGetValue(segmentName, out List<Segment> segmentsWithName))
                throw new HL7Exception("Segment name not available: " + strValueFormat);

            var segment = segmentsWithName[segmentOccurrence];
            string strValue = string.Empty;

            if (comCount == 4)
            {
                if (MessageHelper.TryParse1To999(query.Slice(starts[2], lengths[2]), out int componentIndex)
                    && MessageHelper.TryParse1To999(query.Slice(starts[3], lengths[3]), out int subComponentIndex))
                {
                    try
                    {
                        var field = getField(segment, query.Slice(starts[1], lengths[1]));
                        strValue = field.ComponentList[componentIndex - 1].SubComponentList[subComponentIndex - 1].Value;
                    }
                    catch (Exception ex)
                    {
                        throw new HL7Exception("SubComponent not available - " + strValueFormat + " Error: " + ex.Message, ex);
                    }
                }
            }
            else if (comCount == 3)
            {
                if (MessageHelper.TryParse1To999(query.Slice(starts[2], lengths[2]), out int componentIndex))
                {
                    try
                    {
                        var field = getField(segment, query.Slice(starts[1], lengths[1]));
                        strValue = field.ComponentList[componentIndex - 1].Value;
                    }
                    catch (Exception ex)
                    {
                        throw new HL7Exception("Component not available - " + strValueFormat + " Error: " + ex.Message, ex);
                    }
                }
            }
            else if (comCount == 2)
            {
                try
                {
                    var field = getField(segment, query.Slice(starts[1], lengths[1]));
                    strValue = field.Value;
                }
                catch (Exception ex)
                {
                    throw new HL7Exception("Field not available - " + strValueFormat + " Error: " + ex.Message, ex);
                }
            }
            else
            {
                try
                {
                    strValue = segment.Value;
                }
                catch (Exception ex)
                {
                    throw new HL7Exception("Segment value not available - " + strValueFormat + " Error: " + ex.Message, ex);
                }
            }

            return this.Encoding.Decode(strValue);
        }

        /// <summary>
        /// Validates a value query such as PID.5.2 and records where its first four parts are,
        /// without allocating. Does the same checks as <see cref="validateValueFormat"/>.
        /// </summary>
        /// <param name="query">The query text.</param>
        /// <param name="starts">Receives the start of each of the first four parts.</param>
        /// <param name="lengths">Receives the length of each of the first four parts.</param>
        /// <param name="count">Receives the number of parts in the query.</param>
        /// <returns>True when the query is valid.</returns>
        private static bool TryParseQuery(string query, Span<int> starts, Span<int> lengths, out int count)
        {
            count = 0;
            int start = 0;

            for (int i = 0; i <= query.Length; i++)
            {
                if (i < query.Length && query[i] != '.')
                    continue;

                ReadOnlySpan<char> part = query.AsSpan(start, i - start);
                bool isPartValid;

                if (count == 0)
                    isPartValid = MessageHelper.TryParseSegmentRef(part, out _, out _);
                else if (count == 1)
                    isPartValid = MessageHelper.TryParseFieldRef(part, out _, out _);
                else
                    isPartValid = MessageHelper.TryParse1To999(part, out _);

                if (!isPartValid)
                    return false;

                if (count < starts.Length)
                {
                    starts[count] = start;
                    lengths[count] = part.Length;
                }

                count++;
                start = i + 1;
            }

            return count >= 2;
        }

        /// <summary>
        /// Sets the Value of specific Field/Component/SubComponent in matching Segments
        /// </summary>
        /// <param name="strValueFormat">Field/Component position in format SEGMENTNAME.FieldIndex.ComponentIndex.SubComponentIndex example PID.5.2</param>
        /// <param name="strValue">Value for the specified field/component</param>
        /// <exception cref="HL7Exception">Error if field/component index is not valid</exception>
        /// <returns>boolean</returns>
        public bool SetValue(string strValueFormat, string strValue)
        {
            bool isSet = false;
            string segmentName;
            int componentIndex;
            var allComponents = strValueFormat.Split(_queryDelimiter);
            int comCount = allComponents.Length;
            bool isValid = validateValueFormat(allComponents);

            if (isValid)
            {
                segmentName = allComponents[0];

                if (SegmentList.TryGetValue(segmentName, out var segments))
                {
                    foreach (var segment in segments)
                    {
                        if (comCount == 4)
                        {
                            if (Int32.TryParse(allComponents[2], out componentIndex))
                            {
                                if (Int32.TryParse(allComponents[3], out int subComponentIndex))
                                {
                                    try
                                    {
                                        var field = getField(segment, allComponents[1]);
                                        field.ComponentList[componentIndex - 1].SubComponentList[subComponentIndex - 1].Value = strValue;
                                        isSet = true;
                                    }
                                    catch (Exception ex)
                                    {
                                        throw new HL7Exception("SubComponent not available - " + strValueFormat + " Error: " + ex.Message, ex);
                                    }
                                }
                            }
                        }
                        else if (comCount == 3)
                        {
                            if (Int32.TryParse(allComponents[2], out componentIndex))
                            {
                                try
                                {
                                    var field = getField(segment, allComponents[1]);
                                    field.ComponentList[componentIndex - 1].Value = strValue;
                                    isSet = true;
                                }
                                catch (Exception ex)
                                {
                                    throw new HL7Exception("Component not available - " + strValueFormat + " Error: " + ex.Message, ex);
                                }
                            }
                        }
                        else if (comCount == 2)
                        {
                            try
                            {
                                var field = getField(segment, allComponents[1]);
                                field.Value = strValue;
                                isSet = true;
                            }
                            catch (Exception ex)
                            {
                                throw new HL7Exception("Field not available - " + strValueFormat + " Error: " + ex.Message, ex);
                            }
                        }
                        else
                        {
                            throw new HL7Exception("Cannot overwrite a segment value");
                        }
                    }
                }
                else
                {
                    throw new HL7Exception("Segment name not available");
                }
            }
            else
            {
                throw new HL7Exception("Request format is not valid");
            }

            return isSet;
        }

        /// <summary>
        /// Checks if specified field has components
        /// </summary>
        /// <param name="strValueFormat">Field/Component position in format SEGMENTNAME.FieldIndex.ComponentIndex.SubComponentIndex example PID.5.2</param>
        /// <exception cref="HL7Exception">Error if field/component index is not valid</exception>
        /// <returns>boolean</returns>
        public bool IsComponentized(string strValueFormat)
        {
            var allComponents = strValueFormat.Split(_queryDelimiter);
            int comCount = allComponents.Length;
            bool isValid = validateValueFormat(allComponents);
            bool isComponentized;

            if (isValid)
            {
                var segmentName = allComponents[0];

                if (comCount >= 2)
                {
                    try
                    {
                        var segment = SegmentList[segmentName].First();
                        var field = getField(segment, allComponents[1]);

                        isComponentized = field.IsComponentized;
                    }
                    catch (Exception ex)
                    {
                        throw new HL7Exception("Field not available - " + strValueFormat + " Error: " + ex.Message, ex);
                    }
                }
                else
                {
                    throw new HL7Exception("Field not identified in request");
                }
            }
            else
            {
                throw new HL7Exception("Request format is not valid");
            }

            return isComponentized;
        }

        /// <summary>
        /// Checks if specified fields has repetitions
        /// </summary>
        /// <param name="strValueFormat">Field/Component position in format SEGMENTNAME.FieldIndex.ComponentIndex.SubComponentIndex example PID.5.2</param>
        /// <exception cref="HL7Exception">Error if field/component index is not valid</exception>
        /// <returns>boolean</returns>
        public bool HasRepetitions(string strValueFormat)
        {
            var allComponents = strValueFormat.Split(_queryDelimiter);
            int comCount = allComponents.Length;
            bool isValid = validateValueFormat(allComponents);

            if (isValid)
            {
                var segmentName = allComponents[0];
                var segment = SegmentList[segmentName].First();

                if (comCount >= 2)
                {
                    try
                    {
                        var count = getFieldRepetitions(segment, allComponents[1]);
                        return count > 1;
                    }
                    catch (Exception ex)
                    {
                        throw new HL7Exception("Field not available - " + strValueFormat + " Error: " + ex.Message, ex);
                    }
                }
                else
                {
                    throw new HL7Exception("Field not identified in request");
                }
            }
            else
            {
                throw new HL7Exception("Request format is not valid");
            }
        }

        /// <summary>
        /// Checks if specified component has sub components
        /// </summary>
        /// <param name="strValueFormat">Field/Component position in format SEGMENTNAME.FieldIndex.ComponentIndex.SubComponentIndex example PID.5.2</param>
        /// <exception cref="HL7Exception">Error if field/component index is not valid</exception>
        /// <returns>boolean</returns>
        public bool IsSubComponentized(string strValueFormat)
        {
            bool isSubComponentized = false;
            var allComponents = strValueFormat.Split(_queryDelimiter);
            int comCount = allComponents.Length;
            bool isValid = validateValueFormat(allComponents);

            if (isValid)
            {
                string segmentName = allComponents[0];

                if (comCount >= 3)
                {
                    try
                    {
                        var segment = SegmentList[segmentName].First();
                        var field = getField(segment, allComponents[1]);

                        if (Int32.TryParse(allComponents[2], out int componentIndex))
                            isSubComponentized = field.ComponentList[componentIndex - 1].IsSubComponentized;
                    }
                    catch (Exception ex)
                    {
                        throw new HL7Exception("Component not available - " + strValueFormat + " Error: " + ex.Message, ex);
                    }
                }
                else
                {
                    throw new HL7Exception("Component not identified in request");
                }
            }
            else
            {
                throw new HL7Exception("Request format is not valid");
            }

            return isSubComponentized;
        }

        /// <summary>
        /// Builds the acknowledgement message for this message
        /// </summary>
        /// <param name="bypassValidation">Bypasses validation of the resulting ACK message</param>
        /// <returns>An ACK message if success, otherwise null</returns>
        public Message GetACK(bool bypassValidation = false)
        {
            return this.createAckMessage("AA", false, null, bypassValidation);
        }

        /// <summary>
        /// Builds a negative ack for this message
        /// </summary>
        /// <param name="code">ack code like AR, AE</param>
        /// <param name="errMsg">Error message to be sent with NACK</param>
        /// <param name="bypassValidation">Bypasses validation of the resulting NACK message</param>
        /// <returns>A NACK message if success, otherwise null</returns>
        public Message GetNACK(string code, string errMsg, bool bypassValidation = false)
        {
            return this.createAckMessage(code, true, errMsg, bypassValidation);
        }

        /// <summary>
        /// Adds a segment to the message
        /// </summary>
        /// <param name="newSegment">Segment to be appended to the end of the message</param>
        /// <exception cref="HL7Exception">Error if cannot add the new segment</exception>
        /// <returns>True if added successfully, otherwise false</returns>
        public bool AddNewSegment(Segment newSegment)
        {
            try
            {
                newSegment.SequenceNo = SegmentCount++;

                if (!SegmentList.TryGetValue(newSegment.Name, out List<Segment> segmentsWithName))
                {
                    segmentsWithName = new List<Segment>();
                    SegmentList[newSegment.Name] = segmentsWithName;
                }

                segmentsWithName.Add(newSegment);
                return true;
            }
            catch (Exception ex)
            {
                SegmentCount--;
                throw new HL7Exception("Unable to add new segment. Error - " + ex.Message, ex);
            }
        }

        /// <summary>
        /// Removes a segment from the message
        /// </summary>
        /// <param name="segmentName">Segment to be removed</param>
        /// <param name="index">Zero-based index of the segment to be removed, in case of multiple. Default is 0.</param>
        /// <exception cref="HL7Exception">Error if cannot find or remove the new segment</exception>
        /// <returns>True if found and removed successfully, otherwise false</returns>
        public bool RemoveSegment(string segmentName, int index = 0)
        {
            try
            {
                if (!SegmentList.TryGetValue(segmentName, out var list))
                    return false;

                if (list.Count <= index)
                    return false;

                int removedSequenceNo = list[index].SequenceNo;

                list.RemoveAt(index);
                SegmentCount--;

                // Close the gap, so that a segment added later still goes to the end of the message
                foreach (List<Segment> segments in SegmentList.Values)
                {
                    foreach (Segment segment in segments)
                    {
                        if (segment.SequenceNo > removedSequenceNo)
                            segment.SequenceNo--;
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                throw new HL7Exception("Unable to remove segment. Error - " + ex.Message, ex);
            }
        }

        /// <summary>
        /// Retrieves all segments in the message in their original order.
        /// </summary>
        /// <returns>A list of all segments in the message.</returns>
        public List<Segment> Segments()
        {
            return getAllSegmentsInOrder();
        }

        /// <summary>
        /// Retrieves all segments in the message matching the specified segment name in their original order.
        /// </summary>
        /// <param name="segmentName">The name of the segment to retrieve (case-sensitive, e.g., "PID").</param>
        /// <returns>A list of segments matching the specified name.</returns>
        public List<Segment> Segments(string segmentName)
        {
            if (segmentName == null || !SegmentList.TryGetValue(segmentName, out List<Segment> segmentsWithName))
                return new List<Segment>();

            var result = new List<Segment>(segmentsWithName);

            // The segments of one name are normally already in message order; only sort when they are not
            for (int i = 1; i < result.Count; i++)
            {
                if (result[i].SequenceNo < result[i - 1].SequenceNo)
                    return result.OrderBy(o => o.SequenceNo).ToList();
            }

            return result;
        }

        /// <summary>
        /// Retrieves the first segment in the message matching the specified segment name.
        /// </summary>
        /// <param name="segmentName">The name of the segment to retrieve (case-sensitive, e.g., "PID").</param>
        /// <returns>The first matching segment.</returns>
        /// <exception cref="InvalidOperationException">Thrown if no segment with the specified name exists.</exception>
        public Segment DefaultSegment(string segmentName)
        {
            Segment first = null;

            if (segmentName != null && SegmentList.TryGetValue(segmentName, out List<Segment> segmentsWithName))
            {
                foreach (Segment candidate in segmentsWithName)
                {
                    if (first == null || candidate.SequenceNo < first.SequenceNo)
                        first = candidate;
                }
            }

            if (first == null)
                throw new InvalidOperationException("Sequence contains no matching element");

            return first;
        }

        /// <summary>
        /// Addsthe header segment to a new message
        /// </summary>
        /// <param name="sendingApplication">Sending application name</param>
        /// <param name="sendingFacility">Sending facility name</param>
        /// <param name="receivingApplication">Receiving application name</param>
        /// <param name="receivingFacility">Receiving facility name</param>
        /// <param name="security">Security features. Can be null.</param>
        /// <param name="messageType">Message type ^ trigger event</param>
        /// <param name="messageControlID">Message control unique ID</param>
        /// <param name="processingID">Processing ID ^ processing mode</param>
        /// <param name="version">HL7 message version (2.x)</param>
        public void AddSegmentMSH(string sendingApplication, string sendingFacility, string receivingApplication, string receivingFacility,
            string security, string messageType, string messageControlID, string processingID, string version)
        {
                var dateString = MessageHelper.LongDateWithFractionOfSecond(DateTime.Now);
                var delim = this.Encoding.FieldDelimiter;

                string response = "MSH" + this.Encoding.AllDelimiters + delim +
                    sendingApplication + delim +
                    sendingFacility + delim +
                    receivingApplication + delim +
                    receivingFacility + delim +
                    this.Encoding.Encode(dateString) + delim +
                    (security ?? string.Empty) + delim +
                    messageType + delim +
                    messageControlID + delim +
                    processingID + delim +
                    version + this.Encoding.SegmentDelimiter;

                var message = new Message(response);
                message.ParseMessage();
                this.AddNewSegment(message.DefaultSegment("MSH"));
        }

        /// <summary>
        /// Serialize to MLLP escaped byte array
        /// </summary>
        /// <param name="validate">Optional. Validate the message before serializing</param>
        /// <returns>MLLP escaped byte array</returns>
        public byte[] GetMLLP(bool validate = false)
        {
            string hl7 = this.SerializeMessage(validate);

            return MessageHelper.GetMLLP(hl7);
        }

        /// <summary>
        /// Builds an ACK or NACK message for this message
        /// </summary>
        /// <param name="code">ack code like AA, AR, AE</param>
        /// <param name="isNack">true for generating a NACK message, otherwise false</param>
        /// <param name="errMsg">error message to be sent with NACK</param>
        /// <param name="bypassValidation">Bypasses validation of the resulting ACK/NACK message</param>
        /// <returns>An ACK or NACK message if success, otherwise null</returns>
        private Message createAckMessage(string code, bool isNack, string errMsg, bool bypassValidation)
        {
            var response = new StringBuilder();

            if (this.MessageStructure != "ACK")
            {
                var dateString = MessageHelper.LongDateWithFractionOfSecond(DateTime.Now);
                var msh = this.SegmentList["MSH"].First();
                var delim = this.Encoding.FieldDelimiter;

                // These values were decoded when the message was parsed: escape them again
                var controlID = string.IsNullOrEmpty(this.MessageControlID) ? this.MessageControlID : this.Encoding.Encode(this.MessageControlID);

                response.Append("MSH").Append(this.Encoding.AllDelimiters).Append(delim).Append(msh.FieldList[4].UndecodedValue).Append(delim).Append(msh.FieldList[5].UndecodedValue).Append(delim)
                    .Append(msh.FieldList[2].UndecodedValue).Append(delim).Append(msh.FieldList[3].UndecodedValue).Append(delim)
                    .Append(dateString).Append(delim).Append(delim).Append("ACK").Append(delim).Append(controlID).Append(delim)
                    .Append(this.ProcessingID).Append(delim).Append(this.Version).Append(this.Encoding.SegmentDelimiter);

                response.Append("MSA").Append(delim).Append(code).Append(delim).Append(controlID).Append((isNack ? delim + errMsg : string.Empty)).Append(this.Encoding.SegmentDelimiter);
            }
            else
            {
                return null;
            }

            try
            {
                var message = new Message(response.ToString());
                message.ParseMessage(bypassValidation);
                return message;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Gets a field object within a segment by index
        /// </summary>
        /// <param name="segment">The segment object to search in/param>
        /// <param name="index">The index of the field within the segment/param>
        /// <returns>A Field object</returns>
        private static Field getField(Segment segment, ReadOnlySpan<char> index)
        {
            int repetition = 0;
            if (!MessageHelper.TryParseFieldRef(index, out int fieldIndex, out int repIndex))
                throw new HL7Exception("Invalid field index");

            fieldIndex--;

            if (repIndex > 0)
                repetition = repIndex - 1;

            var field = segment.FieldList[fieldIndex];

            if (field.HasRepetitions)
                return field.RepetitionList[repetition];
            else if (repetition == 0)
                return field;
            else
                return null;
        }

        /// <summary>
        /// Determines if a segment field has repetitions
        /// </summary>
        /// <param name="segment">The segment object to search in/param>
        /// <param name="index">The index of the field within the segment/param>
        /// <returns>A boolean indicating whether the field has repetitions</returns>
        private static int getFieldRepetitions(Segment segment, ReadOnlySpan<char> index)
        {
            if (!MessageHelper.TryParseFieldRef(index, out int fieldIndex, out int repIndex))
                return 0;

            fieldIndex--;

            var field = segment.FieldList[fieldIndex];

            if (field.HasRepetitions)
                return field.RepetitionList.Count;
            else
                return 1;
        }

        /// <summary>
        /// Validates the HL7 message for basic syntax
        /// </summary>
        /// <exception cref="HL7Exception">Throws an exception on any validation issue</exception>
        /// <returns>Only returns true in validation is successful, otherwise will throw an exception</returns>
        private bool validateMessage()
        {
            try
            {
                if (!string.IsNullOrEmpty(HL7Message))
                {
                    // Check message length - MSH+Delimeters+12Fields in MSH
                    if (HL7Message.Length < 20)
                        throw new HL7Exception("Message Length too short: " + HL7Message.Length + " chars.", HL7Exception.BadMessage);

                    // Check if message starts with header segment
                    if (!HL7Message.StartsWith("MSH", StringComparison.Ordinal))
                        throw new HL7Exception("MSH segment not found at the beginning of the message", HL7Exception.BadMessage);

                    this.Encoding.EvaluateSegmentDelimiter(this.HL7Message);

                    // Segments are slices of the message; the message is rewritten once, with one delimiter between them
                    this.allSegments = MessageHelper.SplitMessageMemory(HL7Message);
                    this.NormalizeSegments();

                    string _fieldDelimiters_Message = this.allSegments[0].Slice(3, 8 - 3).ToString();
                    this.Encoding.EvaluateDelimiters(_fieldDelimiters_Message);
                    this.DecomposeMultibyteHexSequences();

                    // Check Segment Name & 4th character of each segment
                    char fourthCharMSH = HL7Message[3];

                    foreach (ReadOnlyMemory<char> segmentText in this.allSegments)
                    {
                        ReadOnlySpan<char> strSegment = segmentText.Span;

                        if (strSegment.IsWhiteSpace())
                            continue;

                        ReadOnlySpan<char> segmentName = strSegment.Slice(0, 3);
                        bool isValidSegmentName = MessageHelper.TryParseSegmentRef(segmentName, out _, out _);

                        if (!isValidSegmentName)
                            throw new HL7Exception("Invalid segment name found: " + strSegment.ToString(), HL7Exception.BadMessage);

                        if (strSegment.Length > 3 && fourthCharMSH != strSegment[3])
                            throw new HL7Exception("Invalid segment found: " + strSegment.ToString(), HL7Exception.BadMessage);
                    }

                    ReadOnlySpan<char> msh = this.allSegments[0].Span;

                    // Count field separators, MSH.12 is required so there should be at least 11 field separators in MSH
                    int countFieldSepInMSH = msh.Count(Encoding.FieldDelimiter);

                    if (countFieldSepInMSH < 11)
                        throw new HL7Exception("MSH segment doesn't contain all the required fields", HL7Exception.BadMessage);

                    // With at least 11 separators the MSH has at least 12 pieces. Only the pieces that are needed
                    // are copied out of it (the old code split the whole segment into strings).
                    char fieldDelimiter = Encoding.FieldDelimiter;

                    // Find Message Version
                    string versionText = this.Encoding.Decode(NthPiece(msh, fieldDelimiter, 11).ToString());
                    int firstComponentEnd = versionText.IndexOf(this.Encoding.ComponentDelimiter);
                    this.Version = firstComponentEnd < 0 ? versionText : versionText.Substring(0, firstComponentEnd);

                    // Find Message Type & Trigger Event
                    try
                    {
                        string MSH_9 = this.Encoding.Decode(NthPiece(msh, fieldDelimiter, 8).ToString());

                        if (!string.IsNullOrEmpty(MSH_9))
                        {
                            var MSH_9_comps = MSH_9.Split(this.Encoding.ComponentDelimiter);

                            if (MSH_9_comps.Length >= 3)
                                this.MessageStructure = MSH_9_comps[2];
                            else if (MSH_9_comps.Length > 0 && MSH_9_comps[0] != null && MSH_9_comps[0].Equals("ACK", StringComparison.Ordinal))
                                this.MessageStructure = "ACK";
                            else if (MSH_9_comps.Length == 2)
                                this.MessageStructure = MSH_9_comps[0] + "_" + MSH_9_comps[1];
                            else
                                throw new HL7Exception("Message Type & Trigger Event value not found in message", HL7Exception.UnsupportedMessageType);
                        }
                        else
                        {
                            throw new HL7Exception("MSH.9 not available", HL7Exception.UnsupportedMessageType);
                        }
                    }
                    catch (System.IndexOutOfRangeException e)
                    {
                        throw new HL7Exception("Can't find message structure (MSH.9.3) - " + e.Message, HL7Exception.UnsupportedMessageType, e);
                    }

                    try
                    {
                        this.MessageControlID = this.Encoding.Decode(NthPiece(msh, fieldDelimiter, 9).ToString());

                        if (string.IsNullOrEmpty(this.MessageControlID))
                            throw new HL7Exception("MSH.10 - Message Control ID not found", HL7Exception.RequiredFieldMissing);
                    }
                    catch (Exception ex)
                    {
                        throw new HL7Exception("Error occured while accessing MSH.10 - " + ex.Message, HL7Exception.RequiredFieldMissing, ex);
                    }

                    try
                    {
                        this.ProcessingID = this.Encoding.Decode(NthPiece(msh, fieldDelimiter, 10).ToString());

                        if (string.IsNullOrEmpty(this.ProcessingID))
                            throw new HL7Exception("MSH.11 - Processing ID not found", HL7Exception.RequiredFieldMissing);
                    }
                    catch (Exception ex)
                    {
                        throw new HL7Exception("Error occured while accessing MSH.11 - " + ex.Message, HL7Exception.RequiredFieldMissing, ex);
                    }
                }
                else
                    throw new HL7Exception("No Message Found", HL7Exception.BadMessage);
            }
            catch (Exception ex)
            {
                throw new HL7Exception("Failed to validate the message with error - " + ex.Message, HL7Exception.BadMessage, ex);
            }

            return true;
        }

        /// <summary>
        /// Returns the piece of the text that sits between the delimiters, counting from zero.
        /// Returns an empty span when the text has fewer pieces.
        /// </summary>
        private static ReadOnlySpan<char> NthPiece(ReadOnlySpan<char> text, char delimiter, int index)
        {
            for (int i = 0; i < index; i++)
            {
                int position = text.IndexOf(delimiter);

                if (position < 0)
                    return ReadOnlySpan<char>.Empty;

                text = text.Slice(position + 1);
            }

            int end = text.IndexOf(delimiter);

            return end < 0 ? text : text.Slice(0, end);
        }

        /// <summary>
        /// Rewrites HL7Message so that it holds the (non-empty) segments, each one followed by the segment
        /// delimiter, and points allSegments at the new text. The text is copied once, into a single string.
        /// </summary>
        private void NormalizeSegments()
        {
            string delimiter = this.Encoding.SegmentDelimiter;
            List<ReadOnlyMemory<char>> segments = this.allSegments;
            int totalLength = 0;

            foreach (ReadOnlyMemory<char> segment in segments)
                totalLength += segment.Length + delimiter.Length;

            string normalized = string.Create(totalLength, (segments, delimiter), static (destination, state) =>
            {
                int position = 0;

                foreach (ReadOnlyMemory<char> segment in state.segments)
                {
                    segment.Span.CopyTo(destination.Slice(position));
                    position += segment.Length;

                    state.delimiter.AsSpan().CopyTo(destination.Slice(position));
                    position += state.delimiter.Length;
                }
            });

            ReadOnlyMemory<char> memory = normalized.AsMemory();
            int offset = 0;

            for (int i = 0; i < segments.Count; i++)
            {
                int length = segments[i].Length;
                segments[i] = memory.Slice(offset, length);
                offset += length + delimiter.Length;
            }

            this.HL7Message = normalized;
        }

        /// <summary>
        /// Get all segments in order as they appear in original message. This the usual order: IN1|1 IN2|1 IN1|2 IN2|2
        /// </summary>
        /// <returns>A list of segments in the proper order</returns>
        private List<Segment> getAllSegmentsInOrder()
        {
            int count = 0;

            foreach (List<Segment> segmentsWithName in SegmentList.Values)
                count += segmentsWithName.Count;

            // The sequence numbers are normally 0..count-1, each used once: put every segment in its place directly
            var ordered = new Segment[count];
            bool isDirectlyOrderable = true;

            foreach (List<Segment> segmentsWithName in SegmentList.Values)
            {
                foreach (Segment seg in segmentsWithName)
                {
                    int sequence = seg.SequenceNo;

                    if ((uint)sequence < (uint)count && ordered[sequence] == null)
                    {
                        ordered[sequence] = seg;
                    }
                    else
                    {
                        isDirectlyOrderable = false;
                        break;
                    }
                }

                if (!isDirectlyOrderable)
                    break;
            }

            if (isDirectlyOrderable)
                return new List<Segment>(ordered);

            // Unusual numbering (for example after removing segments): keep the original stable ordering
            List<Segment> _list = new List<Segment>(count);

            foreach (List<Segment> segmentsWithName in SegmentList.Values)
                _list.AddRange(segmentsWithName);

            return _list.OrderBy(o => o.SequenceNo).ToList();
        }

        /// <summary>
        /// Validates the components of a value's position descriptor
        /// </summary>
        /// <returns>A boolean indicating whether all the components are valid or not</returns>
        private static bool validateValueFormat(string[] allComponents)
        {
            bool isValid = false;

            if (allComponents.Length > 0)
            {
                if (MessageHelper.TryParseSegmentRef(allComponents[0].AsSpan(), out _, out _))
                {
                    for (int i = 1; i < allComponents.Length; i++)
                    {
                        if (i == 1 && MessageHelper.TryParseFieldRef(allComponents[i].AsSpan(), out _, out _))
                            isValid = true;
                        else if (i > 1 && MessageHelper.TryParse1To999(allComponents[i].AsSpan(), out _))
                            isValid = true;
                        else
                            return false;
                    }
                }
                else
                {
                    isValid = false;
                }
            }

            return isValid;
        }

        /// <summary>
        /// Decodes or normalizes hexadecimal escape sequences from all message lines.
        /// </summary>
        /// <param name="message">Array of message lines</param>
        private bool DecodeHexaSequences(IList<string> message, bool decomposeMultibyteLineBreaks = false)
        {
            char esc = Encoding.EscapeCharacter;
            bool hasChanged = false;

            for (int i = 0; i < message.Count; i++)
            {
                if (!message[i].Contains(esc))
                    continue;

                var sb = new StringBuilder(message[i].Length);
                int j = 0;
                bool changed = false;

                while (j < message[i].Length)
                {
                    if (message[i][j] == esc && j + 1 < message[i].Length && message[i][j + 1] == 'X')
                    {
                        int k = j + 2;
                        while (k < message[i].Length && message[i][k] is >= '0' and <= '9' or >= 'A' and <= 'F' or >= 'a' and <= 'f')
                            k++;

                        if (k < message[i].Length && message[i][k] == esc && k > j + 2)
                        {
                            string hexValue = message[i].AsSpan(j + 2, k - j - 2).ToString();

                            if (decomposeMultibyteLineBreaks)
                            {
                                string matchStr = esc + "X" + hexValue + esc;
                                string decoded = DecomposeMultibyteHexSequence(matchStr, hexValue);
                                sb.Append(decoded);
                            }
                            else if (!IsEncodedLineBreakByte(hexValue))
                            {
                                sb.Append(HL7Encoding.DecodeHexString(hexValue));
                            }
                            else
                            {
                                string matchStr = esc + "X" + hexValue + esc;
                                sb.Append(matchStr);
                            }

                            j = k + 1;
                            changed = true;
                            continue;
                        }
                    }

                    sb.Append(message[i][j]);
                    j++;
                }

                if (changed)
                {
                    message[i] = sb.ToString();
                    hasChanged = true;
                }
            }

            return hasChanged;
        }

        /// <summary>
        /// Decomposes multi-byte hexadecimal CR/LF escape sequences to the same one-byte escape form used during serialization.
        /// </summary>
        private void DecomposeMultibyteHexSequences()
        {
            if (this.Encoding.EscapeCharacter == (char)0 || this.allSegments == null || this.allSegments.Count == 0)
                return;

            // DecodeHexaSequences operates on IList<string> and modifies the entries in place,
            // so copy the ReadOnlyMemory<char> segments into strings, decode them, then rebuild
            // both HL7Message and allSegments from the decoded text.
            List<string> segments = new List<string>(this.allSegments.Count);
            foreach (ReadOnlyMemory<char> segment in this.allSegments)
                segments.Add(segment.ToString());

            bool changed = DecodeHexaSequences(segments, decomposeMultibyteLineBreaks: true);
            if (changed)
            {
                string delimiter = this.Encoding.SegmentDelimiter;
                int totalLength = 0;
                foreach (string segment in segments)
                    totalLength += segment.Length + delimiter.Length;

                string normalized = string.Create(totalLength, (segments, delimiter), static (destination, state) =>
                {
                    int position = 0;

                    foreach (string segment in state.segments)
                    {
                        segment.AsSpan().CopyTo(destination.Slice(position));
                        position += segment.Length;

                        state.delimiter.AsSpan().CopyTo(destination.Slice(position));
                        position += state.delimiter.Length;
                    }
                });

                ReadOnlyMemory<char> memory = normalized.AsMemory();
                int offset = 0;
                for (int i = 0; i < segments.Count; i++)
                {
                    int length = segments[i].Length;
                    this.allSegments[i] = memory.Slice(offset, length);
                    offset += length + delimiter.Length;
                }

                this.HL7Message = normalized;
            }
        }

       private string DecomposeMultibyteHexSequence(string matchValue, string hexValue)
        {
            if (hexValue.Length <= 2 || hexValue.Length % 2 != 0 || !ContainsEncodedLineBreak(hexValue))
                return matchValue;

            var result = new StringBuilder(matchValue.Length);

            for (int i = 0; i < hexValue.Length; i += 2)
            {
                result.Append(this.Encoding.EscapeCharacter);
                result.Append('X');
                result.Append(hexValue, i, 2);
                result.Append(this.Encoding.EscapeCharacter);
            }

            return result.ToString();
        }

        private static bool ContainsEncodedLineBreak(string hexValue)
        {
            return Enumerable.Range(0, hexValue.Length / 2)
                .Any(i => IsEncodedLineBreakByte(hexValue.Substring(i * 2, 2)));
        }

        private static bool IsEncodedLineBreakByte(string hexValue)
        {
            return hexValue is "0D" or "0A" or "0d" or "0a";
        }
    }
}
