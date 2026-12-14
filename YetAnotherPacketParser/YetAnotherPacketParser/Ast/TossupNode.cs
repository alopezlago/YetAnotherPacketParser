using System;

namespace YetAnotherPacketParser.Ast
{
    internal class TossupNode
    {
        public TossupNode(int number, QuestionNode question, string? metadata = null, QuestionNotes? notes = null)
        {
            this.Number = number;
            this.Question = question ?? throw new ArgumentNullException(nameof(question));
            this.Metadata = metadata;
            this.Notes = notes;
        }

        public int Number { get; }

        public QuestionNode Question { get; }

        public string? Metadata { get; }

        public QuestionNotes? Notes { get; }
    }
}
