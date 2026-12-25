using fNbt;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MCToolsCommonLib.Utils
{
    /// <summary>
    /// Minecraftのリージョンファイルを操作するためのクラス
    /// </summary>
    public class MCRegion : IDisposable
    {
        /// <summary>
        /// MCRegionのデータを格納するメモリストリーム
        /// </summary>
        private MemoryStream _regionData;

        /// <summary>
        /// セクターの大きさ（バイト）
        /// </summary>
        private const int SectorSize = 4096;

        /// <summary>
        /// ヘッダー（位置テーブルとタイムスタンプ）の大きさ（バイト）
        /// </summary>
        private const int HeaderSize = SectorSize * 2;

        /// <summary>
        /// 破棄済みフラグ
        /// </summary>
        private bool _disposed = false;

        /// <summary>
        /// コンストラクタ
        /// </summary>
        public MCRegion()
        {
            _regionData = new MemoryStream();
        }

        /// <summary>
        /// Disposeメソッド
        /// </summary>
        /// <param name="disposing"></param>
        protected virtual void Dispose(bool disposing)
        {
            if (_disposed == false)
            {
                _disposed = true;
                _regionData.Dispose();

                if (disposing == true)
                {
                    GC.SuppressFinalize(this);
                }
            }
        }

        /// <summary>
        /// Disposeメソッド
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
        }

        /// <summary>
        /// デストラクタ
        /// </summary>
        ~MCRegion()
        {
            Dispose(false);
        }

        /// <summary>
        /// 指定されたパスのリージョンファイルを読み込む
        /// </summary>
        /// <remarks>
        /// 読み込み専用で開き、ほかのプロセスの読み書き・削除を妨げない（Minecraft がワールドを開いていて、リージョンファイルを書き込みできる形で開いているときも読める）。
        /// </remarks>
        /// <param name="regionPath">リージョンファイルパス</param>
        public void ReadFile(string regionPath)
        {
            using (FileStream fs = OpenRead(regionPath))
            {
                fs.CopyTo(_regionData);
                _regionData.Seek(0, SeekOrigin.Begin);
            }

            return;
        }

        /// <summary>
        /// リージョンファイルを、読み込み専用で、ほかのプロセスの読み書き・削除を妨げない形で開く（<see cref="ReadFile"/> が使う）
        /// </summary>
        /// <param name="regionPath">リージョンファイルパス</param>
        /// <returns>開いたファイル</returns>
        static internal FileStream OpenRead(string regionPath)
        {
            return new FileStream(regionPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }

        /// <summary>
        /// 指定されたチャンクのヘッダーオフセットを取得する
        /// </summary>
        /// <param name="chunkX">チャンクX座標</param>
        /// <param name="chunkZ">チャンクZ座標</param>
        /// <returns></returns>
        public int HeaderOffset(int chunkX, int chunkZ)
        {
            // C# の % は負の値に対して負の結果を返すため、リージョン内座標(0～31)に補正する
            int localX = ((chunkX % 32) + 32) % 32;
            int localZ = ((chunkZ % 32) + 32) % 32;
            return 4 * (localX + localZ * 32);
        }

        /// <summary>
        /// 指定されたチャンクの位置を取得する
        /// </summary>
        /// <param name="chunkX">チャンクX座標</param>
        /// <param name="chunkZ">チャンクZ座標</param>
        /// <returns>チャンクのオフセット、セクター数</returns>
        public (int offset, int sectors) GetChunkLocation(int chunkX, int chunkZ)
        {
            // チャンクのオフセットを取得
            int bufOffset = HeaderOffset(chunkX, chunkZ);
            int chunkOffset = GetChunkOffset(bufOffset);

            if (chunkOffset == -1)
            {
                return (0, 0);
            }

            // セクター数を取得
            _regionData.Seek(bufOffset + 3, SeekOrigin.Begin);
            int sectors = _regionData.ReadByte();
            return (chunkOffset, sectors);
        }

        /// <summary>
        /// 指定されたチャンクのデータをNBTフォーマットで取得する
        /// </summary>
        /// <param name="chunkX">チャンクX座標</param>
        /// <param name="chunkZ">チャンクZ座標</param>
        /// <returns>チャンクデータ(NBTフォーマット)</returns>
        public NbtTag? GetChunkData(int chunkX, int chunkZ)
        {
            // チャンクの位置を取得
            (int offset, int sectors) location = GetChunkLocation(chunkX, chunkZ);
            if (location == (0, 0))
            {
                return null;
            }

            // チャンクのオフセットを計算
            int offset = location.offset * 4096;

            // チャンクのデータがリージョンファイルの範囲内にあるか確認
            int length = GetDataLength(offset);
            if (!CheckCompression(offset + 4))
            {
                return null;
            }

            _regionData.Seek(0, SeekOrigin.Begin);
            NbtFile nbt = new NbtFile();

            // チャンクのデータを読み込む
            try
            {
                nbt.LoadFromBuffer(_regionData.GetBuffer(), offset + 5, length - 1, NbtCompression.ZLib, null);
            }
            catch
            {
                return null;
            }

            return nbt.RootTag;
        }

        /// <summary>
        /// 指定されたチャンクのデータをNBTフォーマットで取得する。<see cref="GetChunkData"/> と違い、チャンクが無いときと、チャンクはあるのに読めないときを区別する。
        /// </summary>
        /// <remarks>
        /// <para>読めないのは、ヘッダー（8192 バイト）が途中で切れている・位置がヘッダーやファイルの外を指している・セクター数が 0・長さが割り当てられたセクターやファイルの外まである・ZLib 以外の圧縮形式（GZip・無圧縮・外部ファイル）・圧縮や NBT が壊れているときです。</para>
        /// <para>0 バイトのファイルは、Minecraft と同じく、チャンクが1つも無いリージョンとして扱います。</para>
        /// </remarks>
        /// <param name="chunkX">チャンクX座標</param>
        /// <param name="chunkZ">チャンクZ座標</param>
        /// <param name="chunkData">チャンクデータ(NBTフォーマット)。チャンクが無いとき・読めないときは null</param>
        /// <returns>読めたとき・チャンクが無いときは true、チャンクはあるのに読めないときは false</returns>
        public bool TryGetChunkData(int chunkX, int chunkZ, out NbtTag? chunkData)
        {
            chunkData = null;

            // 0 バイトのファイルは空のリージョン。ヘッダー（位置テーブルとタイムスタンプ）が途中で切れているファイルは、どのチャンクの位置も信用できない
            if (_regionData.Length == 0)
            {
                return true;
            }

            if (_regionData.Length < HeaderSize)
            {
                return false;
            }

            // チャンクの位置を取得
            (int offset, int sectors) location = GetChunkLocation(chunkX, chunkZ);
            if (location == (0, 0))
            {
                return true;
            }

            // 先頭の2セクターはヘッダー。セクター数が 0 の位置も壊れている
            if ((location.offset < HeaderSize / SectorSize) || (location.sectors == 0))
            {
                return false;
            }

            // 長さ(4バイト)と圧縮形式(1バイト)と、それに続くデータが、割り当てられたセクターとファイルの中にあるか確認
            // （Minecraft も、割り当てられたセクターを超える長さのチャンクは読まない）
            long offset = (long)location.offset * SectorSize;
            if (offset + 5 > _regionData.Length)
            {
                return false;
            }

            int length = GetDataLength((int)offset);
            if ((length <= 1) || (4L + length > (long)location.sectors * SectorSize) || (offset + 4 + length > _regionData.Length))
            {
                return false;
            }

            _regionData.Seek(offset + 4, SeekOrigin.Begin);
            if (_regionData.ReadByte() != 2)
            {
                return false;
            }

            NbtFile nbt = new NbtFile();
            try
            {
                nbt.LoadFromBuffer(_regionData.GetBuffer(), (int)offset + 5, length - 1, NbtCompression.ZLib, null);
            }
            catch
            {
                // 圧縮・NBT の壊れ方によって例外の型が決まっていないため、すべて読めなかったものとして扱う
                return false;
            }

            chunkData = nbt.RootTag;
            return true;
        }

        /// <summary>
        /// 指定されたオフセットからチャンクのオフセットを取得する
        /// </summary>
        /// <param name="offset">オフセット</param>
        /// <returns>チャンクのオフセット</returns>
        private int GetChunkOffset(int offset)
        {
            // チャンクのオフセットを取得
            _regionData.Seek(offset, SeekOrigin.Begin);
            List<byte> temp = _regionData.GetBuffer().Skip((int)_regionData.Position).Take(3).ToList();
            temp.Insert(0, 0);
            byte[] chunkOffset = temp.ToArray();

            // チャンクのオフセットが4バイトでない場合はエラー
            if (chunkOffset.Length != 4)
            {
                return -1;
            }

            // リトルエンディアンの場合はバイトオーダーを逆にする
            if (BitConverter.IsLittleEndian)
            {
                Array.Reverse(chunkOffset);
            }

            // チャンクのオフセットをint型に変換
            return BitConverter.ToInt32(chunkOffset, 0);
        }

        /// <summary>
        /// 指定されたオフセットからデータ長を取得する
        /// </summary>
        /// <param name="offset">オフセット</param>
        /// <returns>データ長</returns>
        private int GetDataLength(int offset)
        {
            // データ長を取得
            _regionData.Seek(offset, SeekOrigin.Begin);
            byte[] temp = _regionData.GetBuffer().Skip((int)_regionData.Position).Take(4).ToArray();

            // リトルエンディアンの場合はバイトオーダーを逆にする
            if (BitConverter.IsLittleEndian)
            {
                Array.Reverse(temp);
            }

            // データ長をint型に変換
            return BitConverter.ToInt32(temp, 0);
        }

        /// <summary>
        /// 圧縮されたデータか確認する
        /// </summary>
        /// <param name="offset">オフセット</param>
        /// <returns>圧縮されている場合はfalse、圧縮されていない場合はtrue</returns>
        private bool CheckCompression(int offset)
        {
            _regionData.Seek(offset, SeekOrigin.Begin);
            int compression = _regionData.ReadByte();
            if (compression == 1)
            {
                return false;
            }

            return true;
        }
    }
}
