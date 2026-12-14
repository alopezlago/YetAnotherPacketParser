namespace YetAnotherPacketParser.Ast
{
    /// <summary>
    /// The notes at the start of a tossup or bonus, such as "Note to players: description acceptable."
    /// </summary>
    /// <remarks>The text here is a copy. The notes are still part of the question or leadin they came from.</remarks>
    internal class QuestionNotes
    {
        public QuestionNotes(FormattedText? toPlayers, FormattedText? toModerator)
        {
            this.ToPlayers = toPlayers;
            this.ToModerator = toModerator;
        }

        /// <summary>
        /// The note that should be read to the players, including its label, or <c>null</c> if there isn't one.
        /// </summary>
        public FormattedText? ToPlayers { get; }

        /// <summary>
        /// The note that's only for the moderator, including its label, or <c>null</c> if there isn't one.
        /// </summary>
        public FormattedText? ToModerator { get; }
    }
}
