using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Efferent.HL7.V2.Test
{
    [TestClass]
    public class TryGetTests
    {
        [TestMethod]
        public void TryGetField_ExistingField_ReturnsTrue()
        {
            var encoding = new HL7Encoding();
            Segment segment = new Segment("PV1", encoding);
            segment.AddNewField("O", 2); // field 2

            Assert.IsTrue(segment.TryGetField(2, out Field field));
            Assert.AreEqual("O", field.Value);
        }

        [TestMethod]
        public void TryGetField_NonExistingField_ReturnsFalse()
        {
            var encoding = new HL7Encoding();
            Segment segment = new Segment("PV1", encoding);
            segment.AddNewField("O", 2);

            Assert.IsFalse(segment.TryGetField(45, out Field field));
            Assert.IsNull(field);
        }

        [TestMethod]
        public void TryGetComponent_ExistingComponent_ReturnsTrue()
        {
            var encoding = new HL7Encoding();
            Field field = new Field("A^B^C", encoding);

            Assert.IsTrue(field.TryGetComponent(2, out Component component));
            Assert.AreEqual("B", component.Value);
        }

        [TestMethod]
        public void TryGetComponent_NonExistingComponent_ReturnsFalse()
        {
            var encoding = new HL7Encoding();
            Field field = new Field("A^B", encoding);

            Assert.IsFalse(field.TryGetComponent(5, out Component component));
            Assert.IsNull(component);
        }

        [TestMethod]
        public void TryGetRepetition_ExistingRepetition_ReturnsTrue()
        {
            var encoding = new HL7Encoding();
            Field field = new Field("A~B~C", encoding);

            Assert.IsTrue(field.TryGetRepetition(2, out Field repetition));
            Assert.AreEqual("B", repetition.Value);
        }

        [TestMethod]
        public void TryGetRepetition_NonExistingRepetition_ReturnsFalse()
        {
            var encoding = new HL7Encoding();
            Field field = new Field("A", encoding);

            Assert.IsFalse(field.TryGetRepetition(2, out Field repetition));
            Assert.IsNull(repetition);
        }

        [TestMethod]
        public void TryGetSubComponent_ExistingSubComponent_ReturnsTrue()
        {
            var encoding = new HL7Encoding();
            Component component = new Component("A&B&C", encoding);

            Assert.IsTrue(component.TryGetSubComponent(2, out SubComponent subComponent));
            Assert.AreEqual("B", subComponent.Value);
        }

        [TestMethod]
        public void TryGetSubComponent_NonExistingSubComponent_ReturnsFalse()
        {
            var encoding = new HL7Encoding();
            Component component = new Component("A", encoding);

            Assert.IsFalse(component.TryGetSubComponent(5, out SubComponent subComponent));
            Assert.IsNull(subComponent);
        }

        [TestMethod]
        public void TryGetField_OnParsedMessage_MatchesIssueExample()
        {
            var message = new Message(HL7Test.HL7_ADT);
            message.ParseMessage();

            // PV1 field 44 is the discharge date in the sample ADT message
            var pv1 = message.Segments("PV1")[0];

            Assert.IsTrue(pv1.TryGetField(44, out Field dischargeDate));
            Assert.AreEqual("199912271408", dischargeDate.Value);

            // A field beyond the message length should not exist
            Assert.IsFalse(pv1.TryGetField(999, out Field missing));
            Assert.IsNull(missing);
        }
    }
}
