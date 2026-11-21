using System.Collections;

namespace SiaTemplate63.Migration.Runtime;

// Our own game-independent seams, not claims about the game's Mono API.
// The real adapters remain pending target-assembly inspection.
internal interface IArrangementLog
{
    void Message(string text);
    void Warning(string text);
    void Error(string text);
}
internal interface IArrangementSettings { bool KeepContainers { get; } }
internal interface IMainThreadJobHost { void Start(IEnumerator job); }
internal interface IArrangementExportSink { void WriteText(string relativePath, string content); }
