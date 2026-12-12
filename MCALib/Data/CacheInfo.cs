namespace MCALib.Data
{
    /// <summary>
    /// 中間キャッシュ（<c>&lt;出力先&gt;/&lt;ワールド名&gt;/</c> の <c>_region/</c>・<c>entities_list.json</c>）の情報。
    /// <c>cache_info.json</c> として保存する。
    /// </summary>
    public class CacheInfo
    {
        /// <summary>
        /// 中間キャッシュの形式のバージョン（ファイルが無い場合は 0）
        /// </summary>
        public int SchemaVersion { get; set; }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        public CacheInfo()
        {
            SchemaVersion = 0;
        }
    }
}
