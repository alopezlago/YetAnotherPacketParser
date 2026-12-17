using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using YetAnotherPacketParser;

namespace YetAnotherPacketParserTests
{
    [TestClass]
    public class MagicWordDetectorTests
    {
        [TestMethod]
        public async Task IsZipFileSuccess()
        {
            // Base 64 encoded zip file with an empty HTML document
            const string zipWithHtmlString = "UEsDBBQAAAAIAAmmRVN3dFe2EwAAABoAAAAOAAAAZW1wdHlIdG1sLmh0bWyzySjJzbGzScpPqbSz0YdSYDEAUEsBAj8AFAAAAAgACaZFU3d0V7YTAAAAGgAAAA4AJAAAAAAAAAAgAAAAAAAAAGVtcHR5SHRtbC5odG1sCgAgAAAAAAABABgARu6F/2S61wFoW8n/ZLrXAcibZ/VkutcBUEsFBgAAAAABAAEAYAAAAD8AAAAAAA==";
            byte[] zipBytes = Convert.FromBase64String(zipWithHtmlString);
            using (Stream stream = new MemoryStream(zipBytes))
            {
                Tuple<bool, Stream> result = await MagicWordDetector.IsZipFile(stream);
                Assert.IsTrue(result.Item1);
                Assert.AreEqual(stream.Length, result.Item2.Length, "Stream length changed");

                byte[] resultBytes = new byte[stream.Length];
                Assert.AreEqual(stream.Length, result.Item2.Read(resultBytes), "Unexpected number of bytes read back");
                CollectionAssert.AreEqual(zipBytes, resultBytes, "Zip was modified");
            }
        }

        [TestMethod]
        public async Task IsZipFileFailsOnHtml()
        {
            const string html = "<html><body><p>1. Here is a question</p><br>Answer: Answer</br></body></html>";
            byte[] fileBytes = Encoding.UTF8.GetBytes(html);
            using (Stream stream = new MemoryStream(fileBytes))
            {
                Tuple<bool, Stream> result = await MagicWordDetector.IsZipFile(stream);
                Assert.IsFalse(result.Item1);
                Assert.AreEqual(stream.Length, result.Item2.Length, "Stream length changed");

                byte[] resultBytes = new byte[stream.Length];
                Assert.AreEqual(stream.Length, result.Item2.Read(resultBytes), "Unexpected number of bytes read back");
                CollectionAssert.AreEqual(fileBytes, resultBytes, "Stream was modified");
            }
        }

        [TestMethod]
        public async Task PositionChangesKeepUnderlyingStreamInSync()
        {
            byte[] bytes = [0x50, 0x4b, 0x03, 0x04, 10, 20, 30, 40, 50, 60];
            using (Stream stream = new MemoryStream(bytes))
            {
                Tuple<bool, Stream> result = await MagicWordDetector.IsZipFile(stream);
                Assert.IsTrue(result.Item1);
                Stream peekableStream = result.Item2;

                peekableStream.Position = 5;
                peekableStream.Position = 8;
                Assert.AreEqual(8L, peekableStream.Position);
                Assert.AreEqual(50, peekableStream.ReadByte());

                peekableStream.Position = 2;
                byte[] actual = new byte[5];
                Assert.AreEqual(actual.Length, await peekableStream.ReadAsync(actual, 0, actual.Length));
                CollectionAssert.AreEqual(new byte[] { 0x03, 0x04, 10, 20, 30 }, actual);
                Assert.AreEqual(7L, peekableStream.Position);

                peekableStream.Position = 4;
                Assert.AreEqual(10, peekableStream.ReadByte());
            }
        }

        [TestMethod]
        public async Task SeekFromCurrentUsesLogicalPositionInsidePeekBuffer()
        {
            byte[] bytes = [0x50, 0x4b, 0x03, 0x04, 10, 20, 30, 40];
            using (Stream stream = new MemoryStream(bytes))
            {
                Stream peekableStream = (await MagicWordDetector.IsZipFile(stream)).Item2;
                Assert.AreEqual(1L, peekableStream.Seek(1, SeekOrigin.Current));
                Assert.AreEqual(2L, peekableStream.Seek(1, SeekOrigin.Current));
                Assert.AreEqual(0x03, peekableStream.ReadByte());
                Assert.AreEqual(5L, peekableStream.Seek(2, SeekOrigin.Current));
                Assert.AreEqual(20, peekableStream.ReadByte());
            }
        }

        [TestMethod]
        public async Task ShortSynchronousReadsDoNotOverrunPeekBuffer()
        {
            byte[] bytes = [0x50, 0x4b, 0x03, 0x04, 10, 20];
            using (Stream stream = new MemoryStream(bytes))
            {
                Stream peekableStream = (await MagicWordDetector.IsZipFile(stream)).Item2;
                byte[] actual = [99, 99, 99, 99, 99];
                Assert.AreEqual(0, peekableStream.Read(actual, 1, 0));
                CollectionAssert.AreEqual(new byte[] { 99, 99, 99, 99, 99 }, actual);
                Assert.AreEqual(1, peekableStream.Read(actual, 1, 1));
                CollectionAssert.AreEqual(new byte[] { 99, 0x50, 99, 99, 99 }, actual);
                Assert.AreEqual(1L, peekableStream.Position);
            }
        }
    }
}
