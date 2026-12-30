using System.Collections.ObjectModel;

namespace MCToolsCommonLib.BaseData
{
    /// <summary>
    /// ブロックの状態（ブロック ID と、向きなどのプロパティ）。ID とプロパティがすべて同じなら等しい（辞書のキーに使える）
    /// </summary>
    public sealed class BlockState : IEquatable<BlockState>
    {
        /// <summary>
        /// ブロック ID（例: minecraft:grass_block）
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// プロパティ（例: snowy → false。無ければ空）
        /// </summary>
        public IReadOnlyDictionary<string, string> Properties { get; }

        /// <summary>
        /// 文字列の表現（例: minecraft:grass_block[snowy=false]。プロパティは名前順）
        /// </summary>
        private readonly string _text;

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="name">ブロック ID</param>
        /// <param name="properties">プロパティ（無ければ null）</param>
        public BlockState(string name, IReadOnlyDictionary<string, string>? properties = null)
        {
            Name = name;
            Properties = (properties == null) ? ReadOnlyDictionary<string, string>.Empty : new Dictionary<string, string>(properties).AsReadOnly();
            _text = (Properties.Count == 0)
                ? name
                : $"{name}[{string.Join(",", Properties.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={pair.Value}"))}]";
        }

        /// <inheritdoc/>
        public bool Equals(BlockState? other) => (other != null) && (_text == other._text);

        /// <inheritdoc/>
        public override bool Equals(object? obj) => Equals(obj as BlockState);

        /// <inheritdoc/>
        public override int GetHashCode() => _text.GetHashCode();

        /// <summary>
        /// 文字列の表現（例: minecraft:grass_block[snowy=false]）を返す。
        /// </summary>
        public override string ToString() => _text;
    }
}
