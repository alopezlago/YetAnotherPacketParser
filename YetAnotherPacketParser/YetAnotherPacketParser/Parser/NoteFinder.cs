using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using YetAnotherPacketParser.Ast;

namespace YetAnotherPacketParser.Parser
{
    /// <summary>
    /// Finds the notes to players and moderators at the start of a question.
    /// </summary>
    /// <remarks>
    /// The label ("Note to players:") makes the start of a note easy to find, but nothing marks where most notes end and
    /// the question begins. When it isn't clear, this picks the shorter note, because readers skip the note when they
    /// show the question, and skipping part of the question is worse than showing part of the note with it.
    /// </remarks>
    internal static class NoteFinder
    {
        private const string AudiencePattern = "(?:players?|teams?|moderators?|mods?|readers?)(?:\\(s\\))?";

        // Matches "Note to players:", "Notes for the moderator -", "Moderator note:", "[Note to players and moderators:".
        // The colon or dash is required, so a question that starts "Notes for players of this instrument" isn't a note.
        private const string LabelPattern =
            "(?<bracket>[\\[({])?\\s*(?:" +
            "notes?\\s+(?:to|for)\\s+(?:the\\s+)?(?<audience>" + AudiencePattern + ")" +
            "(?:\\s*(?:and|&|/|,)\\s*(?:the\\s+)?(?<audience>" + AudiencePattern + "))?" +
            "|(?<audience>" + AudiencePattern + ")(?:['’]s?)?\\s+notes?" +
            ")\\s*(?::|[-–—]\\s)\\s*";

        private const RegexOptions LabelOptions =
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled | RegexOptions.ExplicitCapture;

        private static readonly Regex LabelAtIndexRegex = new Regex("\\G" + LabelPattern, LabelOptions);
        private static readonly Regex NextLabelRegex = new Regex("(?<=\\s)" + LabelPattern, LabelOptions);

        // The end of a sentence that another one could follow. Initials and common titles end in a period without ending
        // the sentence.
        private static readonly Regex SentenceEndRegex = new Regex(
            "(?:(?<!\\b(?:Mr|Mrs|Ms|Dr|St|vs|\\p{Lu}))\\.|[!?])[\"'”’)\\]]*(?=\\s*$|\\s+[^\\p{Ll}\\s])",
            RegexOptions.CultureInvariant | RegexOptions.Compiled | RegexOptions.ExplicitCapture);
        private static readonly Regex EndsWithSentenceRegex = new Regex(
            "[.!?][\"'”’)\\]]*$",
            RegexOptions.CultureInvariant | RegexOptions.Compiled | RegexOptions.ExplicitCapture);

        /// <summary>
        /// Finds the notes at the start of a question.
        /// </summary>
        /// <param name="text">The text of the tossup's question or the bonus's leadin</param>
        /// <param name="lineBreaks">The indexes in the text where a new line started in the document, in ascending
        /// order. The text itself doesn't record these.</param>
        /// <returns>The notes, or <c>null</c> if the question doesn't start with any.</returns>
        public static QuestionNotes? Find(FormattedText text, IReadOnlyCollection<int> lineBreaks)
        {
            Verify.IsNotNull(text, nameof(text));
            Verify.IsNotNull(lineBreaks, nameof(lineBreaks));

            string unformattedText = text.UnformattedText;
            FormattedText? toPlayers = null;
            FormattedText? toModerator = null;

            int index = SkipWhitespace(unformattedText, 0);
            while (true)
            {
                Match label = LabelAtIndexRegex.Match(unformattedText, index);
                if (!label.Success)
                {
                    break;
                }

                int end = FindEnd(text, unformattedText, label, lineBreaks);
                int nextIndex = end < 0 ? end : SkipWhitespace(unformattedText, end);
                if (nextIndex < 0 || nextIndex >= unformattedText.Length)
                {
                    // We can't tell the note from the question, so leave it as part of the question
                    break;
                }

                bool isToPlayers = false;
                bool isToModerator = false;
                foreach (Capture audience in label.Groups["audience"].Captures)
                {
                    bool isPlayers = audience.Value.StartsWith("player", StringComparison.OrdinalIgnoreCase) ||
                        audience.Value.StartsWith("team", StringComparison.OrdinalIgnoreCase);
                    isToPlayers |= isPlayers;
                    isToModerator |= !isPlayers;
                }

                if ((isToPlayers && toPlayers != null) || (isToModerator && toModerator != null))
                {
                    // There's only room for one note of each type
                    break;
                }

                FormattedText note = text.Substring(index, end - index);
                toPlayers = isToPlayers ? note : toPlayers;
                toModerator = isToModerator ? note : toModerator;
                index = nextIndex;
            }

            return toPlayers == null && toModerator == null ? null : new QuestionNotes(toPlayers, toModerator);
        }

        /// <summary>
        /// Gets the index after the last character in the note, or -1 if we can't tell where the note ends.
        /// </summary>
        private static int FindEnd(
            FormattedText text, string unformattedText, Match label, IReadOnlyCollection<int> lineBreaks)
        {
            int contentStart = label.Index + label.Length;
            Group bracket = label.Groups["bracket"];
            if (bracket.Success)
            {
                return FindClosingBracket(unformattedText, bracket.Index);
            }

            // The note can't go past the line it's on, or into another note
            int limit = unformattedText.Length;
            foreach (int lineBreak in lineBreaks)
            {
                if (lineBreak >= contentStart)
                {
                    limit = lineBreak;
                    break;
                }
            }

            Match nextLabel = NextLabelRegex.Match(unformattedText, contentStart);
            if (nextLabel.Success && nextLabel.Index < limit)
            {
                limit = nextLabel.Index;
            }

            string content = unformattedText.Substring(contentStart, limit - contentStart).TrimEnd();
            if (content.Length == 0)
            {
                return -1;
            }

            Match sentenceEnd = SentenceEndRegex.Match(content);

            // Something other than the question ends the note, so it can be several sentences, or not have a period. If
            // the last sentence isn't finished then the line break is in the middle of the question instead.
            if (limit < unformattedText.Length && (!sentenceEnd.Success || EndsWithSentenceRegex.IsMatch(content)))
            {
                return contentStart + content.Length;
            }

            // Notes are often italicized to separate them from the question
            int italicsEnd = FindItalicsEnd(text, label.Index);
            if (italicsEnd > contentStart && italicsEnd < limit)
            {
                string italicContent = unformattedText.Substring(contentStart, italicsEnd - contentStart).TrimEnd();
                if (EndsWithSentenceRegex.IsMatch(italicContent))
                {
                    return contentStart + italicContent.Length;
                }
            }

            return sentenceEnd.Success ? contentStart + sentenceEnd.Index + sentenceEnd.Length : -1;
        }

        private static int FindClosingBracket(string text, int openIndex)
        {
            char open = text[openIndex];
            char close = open == '[' ? ']' : open == '(' ? ')' : '}';
            int depth = 0;
            for (int i = openIndex; i < text.Length; i++)
            {
                if (text[i] == open)
                {
                    depth++;
                }
                else if (text[i] == close)
                {
                    depth--;
                    if (depth == 0)
                    {
                        return i + 1;
                    }
                }
            }

            return -1;
        }

        /// <summary>
        /// Gets the index where the italics covering <paramref name="start"/> end, or -1 if it isn't italicized.
        /// </summary>
        private static int FindItalicsEnd(FormattedText text, int start)
        {
            int index = 0;
            int italicsEnd = -1;
            foreach (FormattedTextSegment segment in text.Segments)
            {
                index += segment.Text.Length;
                if (index <= start)
                {
                    continue;
                }

                if (!segment.Italic)
                {
                    break;
                }

                italicsEnd = index;
            }

            return italicsEnd;
        }

        private static int SkipWhitespace(string text, int index)
        {
            while (index < text.Length && char.IsWhiteSpace(text[index]))
            {
                index++;
            }

            return index;
        }
    }
}
