using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace NetcodeTests
{
    [TestFixture]
    public class ReaderWriterTests
    {
        [Test]
        public void NetworkReadWrite_TestRandomValues()
        {
            var random = new System.Random(192831);

            var buffer = new uint[1024 * 1024];
            for (int i = 0; i < 100; ++i)
            {
                var schema = NetworkTestUtils.GenerateRandomSchema(64, random.Next());
                var values = NetworkTestUtils.GenerateRandomValues(schema, random.Next());

                NetworkTestUtils.WriteValues(values, buffer, schema);
                NetworkTestUtils.ReadAndAssertValues(values, buffer, schema);
            }
        }

        // FixedStrings must use the same format as strings, in both directions
        [Test]
        public unsafe void NetworkReadWrite_FixedStringMatchesString()
        {
            var values = new[] { "", "PreMatch", "Ærøskøbing 東京", new string('x', FixedString64Bytes.UTF8MaxLengthInBytes) };
            var fromString = new uint[256];
            var fromFixed = new uint[256];
            fixed (uint* stringBuffer = fromString, fixedBuffer = fromFixed)
            {
                foreach (var value in values)
                {
                    var schema = new NetworkSchema(0);
                    var writer = new NetworkWriter(stringBuffer, fromString.Length, schema, true);
                    writer.WriteString("s", value);
                    writer.Flush();

                    writer = new NetworkWriter(fixedBuffer, fromFixed.Length, schema);
                    writer.WriteString("s", new FixedString64Bytes(value));
                    writer.Flush();
                    CollectionAssert.AreEqual(fromString, fromFixed);

                    var reader = new NetworkReader(stringBuffer, schema);
                    Assert.AreEqual(value, reader.ReadFixedString64().ToString());
                    reader = new NetworkReader(fixedBuffer, schema);
                    Assert.AreEqual(value, reader.ReadString());
                }
            }
        }

        // Player names are FixedStrings and are formatted into chat messages and the scoreboard
        [Test]
        public void StringFormatter_FixedStringMatchesString()
        {
            var values = new[] { "", "P1", "Ærøskøbing 東京 😀", new string('x', FixedString64Bytes.UTF8MaxLengthInBytes) };
            foreach (var value in values)
            {
                foreach (var format in new[] { "{0}", "<{0}> joined", "{0,8}|", "{0,-8}|" })
                {
                    var fromString = new char[256];
                    var fromFixed = new char[256];
                    var length = StringFormatter.Write(ref fromString, 0, format, value);
                    Assert.AreEqual(length, StringFormatter.Write(ref fromFixed, 0, format, new FixedString64Bytes(value)));
                    Assert.AreEqual(new string(fromString, 0, length), new string(fromFixed, 0, length));
                }
            }
        }

        [Test]
        public unsafe void NetworkReadWrite_FixedStringDoesNotAllocate()
        {
            var data = new uint[256];
            var schema = new NetworkSchema(0);
            fixed (uint* pinned = data)
            {
                var buffer = pinned;
                var warmup = new NetworkWriter(buffer, 256, schema, true);
                warmup.WriteString("s", new FixedString64Bytes("PreMatch"));
                warmup.Flush();

                // The first call can allocate for one-time setup, only the calls after it matter
                TestDelegate writeAndRead = () =>
                {
                    var writer = new NetworkWriter(buffer, 256, schema);
                    writer.WriteString("s", new FixedString64Bytes());
                    var reader = new NetworkReader(buffer, schema);
                    reader.ReadFixedString64();
                };
                writeAndRead();
                Assert.That(writeAndRead, Is.Not.AllocatingGCMemory());

                // Make sure the measurement works, by also measuring the version that does allocate
                warmup = new NetworkWriter(buffer, 256, schema);
                warmup.WriteString("s", new FixedString64Bytes("PreMatch"));
                Assert.That(() =>
                {
                    var reader = new NetworkReader(buffer, schema);
                    reader.ReadString();
                }, Is.AllocatingGCMemory());
            }
        }
    }
}
