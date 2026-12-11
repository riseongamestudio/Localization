using Topten.RichTextKit.Utils;
namespace Topten.RichTextKit {
    internal sealed class BidiData {
        internal Slice<Directionality> Types;
        internal Slice<PairedBracketType> PairedBracketTypes;
        internal Slice<int> PairedBracketValues;
        internal sbyte ParagraphEmbeddingLevel;
        internal bool HasBrackets, HasX9Removals, HasIsolates;
    }
}