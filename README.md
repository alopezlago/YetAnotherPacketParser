# Yet Another Packet Parser

## Introduction

Yet Another Packet Parser (YAPP) is a parser for quiz bowl packets written in C#. Some of its features are
- Converts packets in a docx or HTML file to JSON or HTML
- [MODAQ](https://github.com/alopezlago/MODAQ) can read the JSON packets it outputs
- Can convert each packet in a zip file
- Specific error messages that give a line number and text near where the parser failed

You can try out a simple demo of the parser [here](https://www.quizbowlreader.com/yapp.html).


## Usage

### Command-line program

The command line program takes in a docx file and writes it to another file (by default, JSON)

`YetAnotherPacketParserCommandLine.exe -i C:\qbsets\packet1.docx -o C:\qbsets\packet1.json`

If you want to output it to an HTML file, set the format to html

`YetAnotherPacketParserCommandLine.exe -i C:\qbsets\packet1.docx -o C:\qbsets\packet1.json -f html`

To write the packet in the yapp2 format, set the format to yapp2

`YetAnotherPacketParserCommandLine.exe -i C:\qbsets\packet1.docx -o C:\qbsets\packet1.json -f yapp2`

To see the list of all flags, run

`YetAnotherPacketParserCommandLine.exe --help`


### Library

YAPP comes with a C# library that is consumable through Nuget. You need to get the stream to the file and set the right compiler options, then call `PacketConverter.ConvertPackets`. For example, to convert a packet to HTML, you can use something like

```
IPacketConverterOptions packetCompilerOptions = new HtmlPacketCompilerOptions()
{
    StreamName = "packet1.html",
    PrettyPrint = options.PrettyPrint
};

IEnumerable<ConvertResult> results;
using (FileStream fileStream = new FileStream("C:\\qbsets\\packet1.docx", FileMode.Open, FileAccess.Read, FileShare.Read))
{
    results = await PacketConverter.ConvertPacketsAsync(fileStream, packetCompilerOptions);
}

ConvertResult compileResult = outputResults.First();
if (!compileResult.Result.Success)
{
    Console.Error.WriteLine(compileResult.Result);
    return;
}

File.WriteAllText(options.Output, compileResult.Result.Value);
```

Note that the method can take in a zip file too, and it will return all of the packets it attempted to parse.


## yapp2

yapp2 is a backwards-compatible superset of the JSON YAPP writes. It carries things plain JSON packets cannot: which
words a pronunciation guide covers, the notes to players and moderators, and the rules of the game the packet is
written for. Set `Yapp2Format` on
`JsonPacketCompilerOptions` (or pass `-f yapp2` on the command line, or `?format=yapp2` to the API) to write it.

The format is specified in [YAPP2_FORMAT.md](YAPP2_FORMAT.md). A yapp2 packet is the same packet, plus

- a top-level `"version": "yapp2/1.5"`,
- an `anchored` object on any question that has an anchor, holding every text field of the question again with `<pg>`
  tags around the anchored words, and a `canonicalHash` of the plain text it was made from,
- `noteToPlayers` and `noteToModerator` strings on any tossup or bonus that starts with those notes, and
- a top-level `gameFormat` object, when you give YAPP one.

```json
{
  "version": "yapp2/1.5",
  "tossups": [
    {
      "number": 1,
      "question": "Denis Diderot (\"DID-er-OW\") edited this work.",
      "answer": "<b><u>Encyclopédie</u></b>",
      "anchored": {
        "question": "Denis <pg>Diderot</pg> (\"DID-er-OW\") edited this work.",
        "answer": "<b><u>Encyclopédie</u></b>",
        "canonicalHash": "d9faa5084611cecf01eef6236bc2a5ae4806c3f882592ee709d6ea94edfb43fa"
      }
    }
  ]
}
```

The canonical fields are byte-for-byte what YAPP writes without yapp2, and the tag only ever appears in `anchored`, so
a reader that has never heard of yapp2 reads a yapp2 packet correctly and ignores the extra fields. `anchored` is left
off entirely when a question has no anchors, which is most of them. A packet with no anchors, notes or game format is
written as plain JSON, with no `version`, since it has nothing yapp2 to say.

`canonicalHash` is there because packets get edited by hand after they're parsed. If someone fixes a typo in `question`
and leaves `anchored` alone, the hash no longer matches, and a reader knows to fall back to the canonical text rather
than undo the fix. [YAPP2_FORMAT.md](YAPP2_FORMAT.md#canonicalhash) gives the exact algorithm.

The anchored words are ordinary question words: they are read aloud, they count toward word counts, and they are
buzzable. The guide itself is none of those things.

### Where anchors come from

YAPP finds an anchor in a .docx file by looking for **colored text that a pronunciation guide immediately follows**.
Authoring tools tint the anchored words so a writer can see what a guide is attached to, and that tint is what YAPP
reads.

Colored text with no guide after it is left alone, so coloring text for any other reason does not turn it into an
anchor - and neither does a grayed-out guide, which is colored text that follows nothing. The guide has to start
within about three characters of the anchor, so a parenthetical later in the sentence isn't mistaken for one, and a
power marker `(*)` doesn't count as a guide because it has no letters in it.

In an HTML file, wrap the anchored words in a `<pg>` tag instead. The tag is explicit, so it is an anchor whether or not
a guide follows it.

### Notes to players and moderators

When a tossup or a bonus leadin starts with a labeled note, YAPP copies it to its own field:

```json
{
  "question": "<em>Note to players: description acceptable.</em> This event began when...",
  "answer": "...",
  "noteToPlayers": "Note to players: description acceptable."
}
```

`noteToModerator` works the same way, and a question can have both. The note **stays in `question`** so that readers
that don't know these fields still show it. A reader that does use them should skip the note at the start of the
question; [YAPP2_FORMAT.md](YAPP2_FORMAT.md#notetoplayers-and-notetomoderator) says how.

Labels look like "Note to players:", "Note for the moderator:" or "Player note:", with a colon or dash. "Teams" means
players, and "reader" means the moderator. "Note to moderators and players:" fills in both fields. The note ends at

- its closing bracket, if it's written like `[Note to players: ...]`,
- the end of its line, if the question starts on the next one,
- the end of the italics, if the whole note is italicized, or
- the end of its first sentence.

A note with no clear end is left in the question without a field. Notes in other places, such as on a line before the
question number, in a bonus part, or in an answer line, don't get a field either.

### Game format

A packet doesn't say how many tossups are in regulation or what a power is worth, so readers have had to set the game
up by hand. Give YAPP the format and it writes a `gameFormat` object into each packet:

`YetAnotherPacketParserCommandLine.exe -i C:\qbsets\packet1.docx -o C:\qbsets\packet1.json -f yapp2 -g macf`

```json
"gameFormat": {
  "displayName": "mACF with powers",
  "regulationTossupCount": 20,
  "minimumOvertimeQuestionCount": 1,
  "overtimeIncludesBonuses": false,
  "powers": [{ "marker": "(*)", "points": 15 }],
  "negValue": -5,
  "bonusesBounceBack": false,
  "timeoutsAllowed": 1,
  "tossupsOnly": false,
  "pronunciationGuideMarkers": ["(\"", "\")"]
}
```

`-g` takes one of the named formats below, or the path to a JSON file with your own. A file only needs the rules you
want to set; anything left out is left to the reader. Superpowers are just more than one entry in `powers`:

```json
{ "regulationTossupCount": 24, "powers": [{ "marker": "(+)", "points": 20 }, { "marker": "(*)", "points": 15 }] }
```

| Name | Regulation tossups | Powers | Negs | Bonuses bounce back |
|---|---|---|---|---|
| `acf` | 20 | none | -5 | no |
| `macf` | 20 | `(*)` = 15 | -5 | no |
| `pace` | 20 | `(*)` = 20 | none | no |

The API takes the named formats as `?format=yapp2&gameFormat=pace`, and in code you set `GameFormat` on
`JsonPacketCompilerOptions` (`GameFormat.TryGetPreset("pace", out GameFormat? format)` gets a named one). The field names
match MODAQ's game format. Powers are named by their marker rather than by word position, since the marker is already in
the question text. YAPP logs a warning when a format's power marker isn't in any of the packet's tossups, or when the
packet has fewer tossups than the format's regulation count, since either usually means the wrong format was picked.

yapp2 1.1 also defines an optional `readingOrder` for packets whose tossups and bonuses interlace. YAPP never writes
it: it reads all of a document's tossups and then all of its bonuses, so a packet it produces is always in the default
order, which is exactly what leaving the field out means.


## Development

### Requirements:
- [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) to build the .NET 8 and .NET 10 targets.
- The [.NET 10 runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) to run tests or applications targeting .NET 10.
- NuGet packages are downloaded by `dotnet build` or `dotnet restore`.

Use `dotnet test` to test both targets. When running or publishing a multi-targeted application, select a framework with
`--framework net8.0` or `--framework net10.0`.
