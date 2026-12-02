## Object construction

### Create a Message object and pass a raw HL7 message in text format

````cSharp
Message message = new Message(strMsg);

// Parse this message

bool isParsed = false;

try
{
    isParsed = message.ParseMessage();
}
catch (Exception ex)
{
    // Handle the exception
}
`````

### Message extraction

If the HL7 message is coming from a MLLP connection (see [the official documentation](https://www.hl7.org/documentcenter/public/wg/inm/mllp_transport_specification.PDF)), the message needs to be cleared from the MLLP prefixes and suffixes. Also, consider there can be more than one message in a single MLLP frame.

For this purpose, there is an `ExtractMessages()` method, to be used as follows:

````cSharp
// extract the messages from a buffer containing a MLLP frame
var messages = MessageHelper.ExtractMessages(buffer);

// construct and process each message
foreach (var strMsg in messages)
{
    Message message = new Message(strMsg);
    message.ParseMessage(); // Required by most operations
    // do something with the message object
}
````
### Bypass Validation

Under certain conditions, it may be convenient to bypass the validation of the HL7 message by setting a flag in the `ParseMessage()` method, as shown:

````cSharp
Message  message = new Message(strMsg)
message.ParseMessage(true);
````

### Serialization

A message can be serialized as a string by using the `Message.SerializeMessage()` method. The method accepts an optional boolean argument for enabling validation before serializing.

This flag is useful for some scenarios where it is needed to validate a message against its original value.

## Accessing Segments

### Get list of all segments

````cSharp
List<Segment> segList = message.Segments();
`````

### Get List of list of repeated segments by name 

For example if there are multiple IN1 segments

````cSharp
List<Segment> IN1List = message.Segments("IN1");
````

### Access a particular segment occurrence 
i.e. From multiple IN1s providing the index. Note index 1 will return the 2nd element from list

````cSharp
Segment IN1_2 = message.Segments("IN1")[1];
````

### Get count of occurrences of a segemnt

````cSharp
int countIN1 = message.Segments("IN1").Count;
````

### Access first occurrence of any segment

````cSharp
Segment IN1 = message.DefaultSegment("IN1");

// OR

Segment IN1 = message.Segments("IN1")[0];
````

## Accessing Fields

### Access field values

````cSharp
string SendingFacility = message.GetValue("MSH.4");

// OR

string SendingFacility = message.DefaultSegment("MSH").Fields(4).Value;

// OR

string SendingFacility = message.Segments("MSH")[0].Fields(4).Value;
`````

### Segment ocurrences

````cSharp
string ContactPhone = message.GetValue("NK1(2).5"); // Second occurrence of NK1
`````

### Check if field is componentized

````cSharp
bool isComponentized = message.Segments("PID")[0].Fields(5).IsComponentized;

// OR

bool isComponentized = message.IsComponentized("PID.5");
`````

### Check if field has repetitions

````cSharp
bool isRepeated = message.Segments("PID")[0].Fields(3).HasRepetitions;

// OR

bool isRepeated = message.HasRepetitions("PID.3");
````

### Get a list of repeated fields

````cSharp
List<Field> repList = message.Segments("PID")[0].Fields(3).Repetitions();
````

### Get a particular repetition 
i.e. 2nd repetition of PID.3

````cSharp
Field PID3_R2 = message.GetValue("PID.3[2]");

// OR

Field PID3_R2 = message.GetValue("PID.3(2)");
````

### Access some of the required MSH fields with properties

````cSharp
string version = message.Version;
string msgControlID = message.MessageControlID;
string messageStructure = message.MessageStructure;
````

## Accessing Components

### Access a particular component 
i.e. PID.5.1 – Patient Family Name

````cSharp
string PatName1 = message.GetValue("PID.5.1");

// OR

string PatName1 = message.Segments("PID")[0].Fields(5).Components(1).Value;
````

### Check if component is sub componentized

````cSharp
bool isSubComponentized = message.Segments("PV1")[0].Fields(7).Components(1).IsSubComponentized;

// OR

bool isSubComponentized = message.IsSubComponentized("PV1.7.1");
````

## Safe access with TryGet* methods

The `Fields(int)`, `Components(int)`, `Repetitions(int)` and `SubComponents(int)` methods throw an exception when the requested index does not exist. To avoid exceptions and the need to pre-check counts, use the corresponding `TryGet*` methods. Each returns `true` when the element exists and provides it through an `out` parameter, or returns `false` (with `null` output) when it does not.

### Segment.TryGetField

Retrieves a field by its one-based position without throwing.

````cSharp
var pv1 = message.Segments("PV1")[0];

if (pv1.TryGetField(44, out Field dischargeDate))
{
    string date = dischargeDate.Value; // "199912271408"
}
else
{
    // field 44 does not exist
}
````

### Field.TryGetComponent

Retrieves a component by its one-based position without throwing.

````cSharp
var field = message.Segments("PID")[0].Fields(5);

if (field.TryGetComponent(1, out Component component))
{
    string name = component.Value; // e.g. "Smith"
}
else
{
    // component 1 does not exist
}
````

### Field.TryGetRepetition

Retrieves a repetition by its one-based number without throwing. Returns `false` when the field has no repetitions or the number is out of range.

````cSharp
var field = message.Segments("PID")[0].Fields(3);

if (field.TryGetRepetition(2, out Field repetition))
{
    string value = repetition.Value;
}
else
{
    // repetition 2 does not exist
}
````

### Component.TryGetSubComponent

Retrieves a subcomponent by its one-based position without throwing.

````cSharp
var component = message.Segments("PV1")[0].Fields(7).Components(1);

if (component.TryGetSubComponent(2, out SubComponent subComponent))
{
    string value = subComponent.Value;
}
else
{
    // subcomponent 2 does not exist
}
````

### Null elements

Null elements (fields, components or subcomponents), also referred to as Present But Null, are expressed in HL7 messages as double quotes, like (see last field):

````
EVN|A04|20110613083617||""
````

Whenever requested individually, those elements are returned as `null`, rather than double quotes:

````cSharp
var expectEmpty = evn.Fields(3).Value; // Will return an empty string
var expectNull = evn.Fields(4).Value; // Will return null
````

If this behavior is not desirable, it can be disabled by setting `Encoding.PresentButNull` to `null` before parsing:

````cSharp
var message = new Message(msg);
message.Encoding.PresentButNull = null;
message.ParseMessage();
`````

### Date Handling

A couple of date handling methods have been added, for parsing elements containing valid date/times, including time zones, as described in [the HL7 standard](http://www.hl7.eu/refactored/dtDTM.html). Examples:

````csharp
// With time zone
string value1 = "20151231234500.1234+2358";
TimeSpan offset;
DateTime? dt1 = MessageHelper.ParseDateTime(value1, out offset);

// Date/time only
string value2 = "20151231234500";
DateTime? dt2 = MessageHelper.ParseDateTime(value2);
````

`ParseDateTime` will catch exceptions by default and return `null` in case of invalid dates. For preventing this mechanism, add an extra argument as `true`, like:

````csharp
try
{
    var dt1 = MessageHelper.ParseDateTime(value1, out TimeSpan offse, true);
    var dt2 = MessageHelper.ParseDateTime(value2, true);
}
catch 
{
    // do something here
}
````
