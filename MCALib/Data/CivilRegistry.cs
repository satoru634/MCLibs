using System.Globalization;
using System.IO;
using fNbt;
using MCToolsCommonLib.Common;

namespace MCALib.Data
{
    /// <summary>
    /// 村の出来事の記録（data/mca_civil_registry_&lt;村 ID&gt;.dat）。ゲーム内の「住民台帳」にあたる
    /// </summary>
    /// <remarks>
    /// <para>
    /// 記録は新しい順に並んでいる。MCA は新しい記録を先頭に足し、その順で保存する（7.6.12 の CivilRegistryManager.addText が LinkedList.addFirst を呼ぶ）。
    /// </para>
    /// <para>
    /// ファイルは、村がどのディメンションにあってもオーバーワールドの data フォルダに置かれる。
    /// 村 ID はディメンションごとの連番なので、別のディメンションの同じ ID の村とは、1つのファイルを共有する（MCA の仕様で、どちらの村の記録かは見分けられない）。
    /// </para>
    /// </remarks>
    public sealed class CivilRegistry
    {
        /// <summary>
        /// 空の記録
        /// </summary>
        public static CivilRegistry Empty { get; } = new CivilRegistry([]);

        /// <summary>
        /// 記録（新しい順）
        /// </summary>
        public IReadOnlyList<CivilRegistryEntry> Entries { get; }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="entries">記録（新しい順）</param>
        public CivilRegistry(IEnumerable<CivilRegistryEntry> entries)
        {
            Entries = entries.ToList();
        }

        /// <summary>
        /// 記録のファイルのパスを取得する。
        /// </summary>
        /// <param name="worldPath">ワールドのフォルダ（level.dat のある場所。ディメンションのフォルダではない）</param>
        /// <param name="villageId">村 ID</param>
        /// <returns>ファイルのパス</returns>
        public static string GetFilePath(string worldPath, int villageId)
        {
            return Path.Combine(worldPath, "data", $"mca_civil_registry_{villageId.ToString(CultureInfo.InvariantCulture)}.dat");
        }

        /// <summary>
        /// 村の記録を読む。
        /// </summary>
        /// <remarks>
        /// ファイルが無いかどうかは、<see cref="FamilyTree.Load"/> と同じく、開いてみて決める。
        /// </remarks>
        /// <param name="worldPath">ワールドのフォルダ（level.dat のある場所。ディメンションのフォルダではない）</param>
        /// <param name="villageId">村 ID（<see cref="VillageInfo.NoVillageId"/> なら空の記録）</param>
        /// <returns>記録（出来事がまだ無くファイルが無いときは空の記録）</returns>
        /// <exception cref="InvalidDataException">NBT として読めないとき</exception>
        /// <exception cref="IOException">ファイルを読めないとき（ほかのプロセスが開いているなど）</exception>
        /// <exception cref="UnauthorizedAccessException">アクセスを拒否されたとき（パスがフォルダのときも）</exception>
        public static CivilRegistry Load(string worldPath, int villageId)
        {
            if (villageId == VillageInfo.NoVillageId)
            {
                return Empty;
            }

            string path = GetFilePath(worldPath, villageId);
            NbtFile nbt = new NbtFile();
            try
            {
                nbt.LoadFromFile(path);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return Empty;
            }
            catch (Exception ex) when (ex is NbtFormatException or EndOfStreamException or InvalidCastException)
            {
                throw new InvalidDataException($"出来事の記録を読めません: {path}", ex);
            }

            return FromNbt(nbt.RootTag);
        }

        /// <summary>
        /// 記録のファイルの NBT（ルート）から作る。文字列でない要素は読み飛ばす。
        /// </summary>
        /// <param name="root">ルートの NBT（compound でないときは空の記録）</param>
        /// <returns>記録</returns>
        public static CivilRegistry FromNbt(NbtTag? root)
        {
            NbtList? entries = NbtValueReader.GetList(NbtValueReader.GetCompound(root, "data"), "entries");
            return (entries == null) ? Empty : new CivilRegistry(entries.OfType<NbtString>().Select(entry => new CivilRegistryEntry(entry.Value)));
        }
    }
}
