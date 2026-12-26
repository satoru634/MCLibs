using MCALib.Data;
using MCALib.Resources;
using MCToolsCommonLib.Utils;

namespace MCALib.Utils
{
    /// <summary>
    /// 出来事の記録（<see cref="CivilRegistryEntry"/>）を、表示言語の文にする
    /// </summary>
    /// <remarks>
    /// MCA のキー（events.marry など）は MCA の jar、死亡メッセージとモブの名前（death.attack.*、entity.minecraft.*）はバニラの jar の言語ファイルから引く。
    /// 言語は <see cref="MCAStrings.Culture"/> で、呼び出すたびに決める。
    /// </remarks>
    /// <param name="nameResolver">MCA の jar から名前を引く部品（jar が無くてもよい）</param>
    /// <param name="vanillaJar">バニラの jar（無ければ null。死亡の記録は翻訳キーと名前になる）</param>
    public sealed class CivilRegistryTranslator(McaNameResolver nameResolver, JarLoader? vanillaJar)
    {
        /// <summary>
        /// 記録の文を作る。
        /// </summary>
        /// <param name="entry">記録</param>
        /// <returns>文（訳が無いときは翻訳キーと名前）</returns>
        public string GetText(CivilRegistryEntry entry)
        {
            return entry.GetText(GetTranslation);
        }

        /// <summary>
        /// 記録の文を、名前とそれ以外の部分に分けて作る。
        /// </summary>
        /// <param name="entry">記録</param>
        /// <returns>文の部分（前から順）</returns>
        public IReadOnlyList<CivilRegistryTextPart> GetParts(CivilRegistryEntry entry)
        {
            return entry.GetParts(GetTranslation);
        }

        /// <summary>
        /// 翻訳キーの翻訳を、MCA の jar、バニラの jar の順に引く。
        /// </summary>
        /// <param name="key">翻訳キー</param>
        /// <returns>翻訳（どちらにも無ければ null）</returns>
        private string? GetTranslation(string key)
        {
            return nameResolver.GetTranslation(key) ?? vanillaJar?.GetTranslation(key, MCAStrings.GetMinecraftLanguageCode());
        }
    }
}
