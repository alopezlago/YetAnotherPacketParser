using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using YetAnotherPacketParser;
using YetAnotherPacketParser.Ast;
using YetAnotherPacketParser.Parser;

namespace YetAnotherPacketParserTests
{
    [TestClass]
    public class NoteTests
    {
        [DataTestMethod]
        [DataRow("Note to player: description acceptable. This event", "Note to player: description acceptable.")]
        [DataRow("  Note to players: description acceptable. This event", "Note to players: description acceptable.")]
        [DataRow("NOTE FOR THE PLAYERS - Two answers required. This event", "NOTE FOR THE PLAYERS - Two answers required.")]
        [DataRow("Player note: description acceptable. This event", "Player note: description acceptable.")]
        [DataRow("[Note to players: Two answers. Give both.] This event", "[Note to players: Two answers. Give both.]")]
        [DataRow("(Note to players: name the (fictional) city) This event", "(Note to players: name the (fictional) city)")]
        [DataRow(
            "Note to players: the work by J. Smith or Dr. Jones is needed. This event",
            "Note to players: the work by J. Smith or Dr. Jones is needed.")]
        [DataRow("Note to players: ready? \"This\" event", "Note to players: ready?")]
        public void FindsNoteToPlayers(string question, string expectedNote)
        {
            QuestionNotes notes = Find(question);
            Assert.IsNotNull(notes, "No notes found");
            Assert.AreEqual(expectedNote, notes.ToPlayers?.UnformattedText);
            Assert.IsNull(notes.ToModerator);
        }

        [DataTestMethod]
        [DataRow("Note to moderator: read slowly. This event", "Note to moderator: read slowly.")]
        [DataRow("Moderator’s note: read slowly. This event", "Moderator’s note: read slowly.")]
        [DataRow("Note to reader: read slowly. This event", "Note to reader: read slowly.")]
        public void FindsNoteToModerator(string question, string expectedNote)
        {
            QuestionNotes notes = Find(question);
            Assert.IsNotNull(notes, "No notes found");
            Assert.AreEqual(expectedNote, notes.ToModerator?.UnformattedText);
            Assert.IsNull(notes.ToPlayers);
        }

        [DataTestMethod]
        [DataRow("This event had a note to players: run. It ended.")]
        [DataRow("Notes for players of this instrument are low. It is big.")]
        [DataRow("Note to players: description acceptable")]
        [DataRow("Note to players: description acceptable.")]
        [DataRow("Note to players: description acceptable this event")]
        [DataRow("[Note to players: description acceptable. This event")]
        [DataRow("")]
        public void NoNoteFound(string question)
        {
            Assert.IsNull(Find(question));
        }

        [TestMethod]
        public void FindsBothNotesInEitherOrder()
        {
            QuestionNotes notes = Find(
                "Note to moderator: read slowly. Note to players: description acceptable. This event");
            Assert.AreEqual("Note to moderator: read slowly.", notes.ToModerator.UnformattedText);
            Assert.AreEqual("Note to players: description acceptable.", notes.ToPlayers.UnformattedText);

            notes = Find("Note to players: two answers", "Note to moderator: read slowly", "This event. Ended");
            Assert.AreEqual("Note to players: two answers", notes.ToPlayers.UnformattedText);
            Assert.AreEqual("Note to moderator: read slowly", notes.ToModerator.UnformattedText);
        }

        [TestMethod]
        public void NoteToBothAudiencesIsInBothFields()
        {
            QuestionNotes notes = Find("Note to moderators and players: two answers required. This event");
            Assert.AreEqual(
                "Note to moderators and players: two answers required.", notes.ToPlayers.UnformattedText);
            Assert.AreEqual(notes.ToPlayers.UnformattedText, notes.ToModerator.UnformattedText);
        }

        [TestMethod]
        public void NoteOnItsOwnLineIsTheWholeLine()
        {
            QuestionNotes notes = Find("Note to players: Two answers. Give both.", "This event");
            Assert.AreEqual("Note to players: Two answers. Give both.", notes.ToPlayers.UnformattedText);
        }

        [TestMethod]
        public void LineBreakInsideQuestionDoesNotExtendNote()
        {
            QuestionNotes notes = Find("Note to players: two answers. In this event,", "a man fell.");
            Assert.AreEqual("Note to players: two answers.", notes.ToPlayers.UnformattedText);
        }

        [TestMethod]
        public void ItalicizedNoteEndsWithItalics()
        {
            FormattedText text = new FormattedText(
                [
                    new FormattedTextSegment("Note to players: Two answers. Give both. ", italic: true),
                    new FormattedTextSegment("This event began. It ended.")
                ]);
            Assert.AreEqual(
                "Note to players: Two answers. Give both.", NoteFinder.Find(text, []).ToPlayers.UnformattedText);
        }

        [TestMethod]
        public async Task Yapp2WritesNotesAndKeepsThemInTheQuestion()
        {
            using (JsonDocument document = JsonDocument.Parse(await Convert(yapp2Format: true)))
            {
                JsonElement root = document.RootElement;
                Assert.AreEqual("yapp2/1.5", root.GetProperty("version").GetString());

                // The & is escaped in the question, so it has to be escaped in the note too
                JsonElement tossup = root.GetProperty("tossups")[0];
                Assert.AreEqual(
                    "Note to players: description &amp; name acceptable.",
                    tossup.GetProperty("noteToPlayers").GetString());
                Assert.IsFalse(tossup.TryGetProperty("noteToModerator", out JsonElement _));
                StringAssert.StartsWith(
                    tossup.GetProperty("question").GetString(),
                    tossup.GetProperty("noteToPlayers").GetString(),
                    "Readers skip the note by finding it at the start of the question");

                JsonElement bonus = root.GetProperty("bonuses")[0];
                Assert.AreEqual("Note to moderator: read slowly.", bonus.GetProperty("noteToModerator").GetString());
                Assert.AreEqual(
                    "Note to moderator: read slowly. Name these, for 10 points each.",
                    bonus.GetProperty("leadin").GetString());
            }
        }

        [TestMethod]
        public async Task PlainJsonHasNoNoteFields()
        {
            string result = await Convert(yapp2Format: false);
            Assert.IsFalse(result.Contains("noteTo"), $"Plain JSON shouldn't have note fields. Packet: {result}");
            Assert.IsFalse(result.Contains("version"), $"Plain JSON shouldn't have a version. Packet: {result}");
            Assert.IsTrue(result.Contains("Note to players"), $"The note should be in the question. Packet: {result}");
        }

        private static QuestionNotes Find(params string[] lines)
        {
            List<int> lineBreaks = new List<int>();
            for (int i = 1; i < lines.Length; i++)
            {
                lineBreaks.Add(lines.Take(i).Sum(line => line.Length));
            }

            return NoteFinder.Find(
                new FormattedText(lines.Select(line => new FormattedTextSegment(line)).ToList()), lineBreaks);
        }

        private static async Task<string> Convert(bool yapp2Format)
        {
            string[] lines =
            [
                "1. Note to players: description & name acceptable.",
                "This event began.",
                "ANSWER: An event",
                "1. Note to moderator: read slowly. Name these, for 10 points each.",
                "[10] This one.",
                "ANSWER: One"
            ];

            using (MemoryStream stream = DocxBuilder.CreateDocx(
                lines.Select(line => DocxBuilder.CreateParagraph(DocxBuilder.CreateRun(line))).ToArray()))
            {
                JsonPacketCompilerOptions options = new JsonPacketCompilerOptions()
                {
                    StreamName = "packet.docx",
                    PrettyPrint = false,
                    Yapp2Format = yapp2Format
                };

                ConvertResult result = await PacketConverter.ConvertPacketAsync(stream, options);
                Assert.IsTrue(result.Result.Success, $"Conversion failed: {result.Result}");
                return result.Result.Value;
            }
        }
    }
}
