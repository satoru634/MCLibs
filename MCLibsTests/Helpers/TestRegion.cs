using System.IO;
using fNbt;

namespace MCLibsTests.Helpers
{
    /// <summary>
    /// テスト用のリージョンファイル（.mca）を作成するヘルパー
    /// </summary>
    public static class TestRegion
    {
        /// <summary>
        /// リージョンファイルのセクターサイズ
        /// </summary>
        public const int SectorSize = 4096;

        /// <summary>
        /// リージョンファイルを作成する（親ディレクトリも作成する）。
        /// </summary>
        /// <param name="path">作成するファイルのパス</param>
        /// <param name="chunks">チャンク座標（リージョン内 0～31）・圧縮形式（1: GZip、2: ZLib）・NBT の組</param>
        /// <returns>作成したファイルのパス</returns>
        public static string Create(string path, params (int x, int z, byte compression, NbtCompound root)[] chunks)
        {
            using var region = new MemoryStream();
            region.Write(new byte[SectorSize * 2]);   // ヘッダー（位置テーブル＋タイムスタンプ）

            foreach (var chunk in chunks)
            {
                var nbtCompression = chunk.compression == 1 ? NbtCompression.GZip : NbtCompression.ZLib;
                byte[] data = new NbtFile(chunk.root).SaveToBuffer(nbtCompression);
                int sectorOffset = (int)(region.Length / SectorSize);
                int sectorCount = (data.Length + 5 + SectorSize - 1) / SectorSize;

                // チャンク本体: 長さ(4byte, BE) + 圧縮形式(1byte) + データ、セクター境界までゼロ埋め
                byte[] body = new byte[sectorCount * SectorSize];
                WriteBigEndian(body, 0, data.Length + 1, 4);
                body[4] = chunk.compression;
                data.CopyTo(body, 5);
                region.Seek(0, SeekOrigin.End);
                region.Write(body);

                // 位置テーブル: オフセット(3byte, BE) + セクター数(1byte)
                byte[] location = new byte[4];
                WriteBigEndian(location, 0, sectorOffset, 3);
                location[3] = (byte)sectorCount;
                region.Seek(4 * (chunk.x + chunk.z * 32), SeekOrigin.Begin);
                region.Write(location);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, region.ToArray());
            return path;
        }

        /// <summary>
        /// チャンクの圧縮データを壊す（長さと圧縮形式はそのままで、データの先頭を 0xFF で上書きする）。
        /// </summary>
        /// <param name="path">リージョンファイルのパス</param>
        /// <param name="x">チャンク座標 X（リージョン内 0～31）</param>
        /// <param name="z">チャンク座標 Z（リージョン内 0～31）</param>
        public static void CorruptChunk(string path, int x, int z)
        {
            byte[] region = File.ReadAllBytes(path);
            int dataOffset = ReadSectorOffset(region, x, z) * SectorSize + 5;
            for (int i = 0; i < 16; i++)
            {
                region[dataOffset + i] = 0xFF;
            }

            File.WriteAllBytes(path, region);
        }

        /// <summary>
        /// チャンクの長さ（圧縮形式の1バイトを含む）を書き換える。
        /// </summary>
        /// <param name="path">リージョンファイルのパス</param>
        /// <param name="x">チャンク座標 X（リージョン内 0～31）</param>
        /// <param name="z">チャンク座標 Z（リージョン内 0～31）</param>
        /// <param name="length">長さ</param>
        public static void SetChunkLength(string path, int x, int z, int length)
        {
            byte[] region = File.ReadAllBytes(path);
            WriteBigEndian(region, ReadSectorOffset(region, x, z) * SectorSize, length, 4);
            File.WriteAllBytes(path, region);
        }

        /// <summary>
        /// 位置テーブルの、チャンクの位置（セクター）とセクター数を書き換える。
        /// </summary>
        /// <param name="path">リージョンファイルのパス</param>
        /// <param name="x">チャンク座標 X（リージョン内 0～31）</param>
        /// <param name="z">チャンク座標 Z（リージョン内 0～31）</param>
        /// <param name="sectorOffset">位置（セクター）</param>
        /// <param name="sectorCount">セクター数</param>
        public static void SetLocation(string path, int x, int z, int sectorOffset, int sectorCount)
        {
            byte[] region = File.ReadAllBytes(path);
            int index = 4 * (x + z * 32);
            WriteBigEndian(region, index, sectorOffset, 3);
            region[index + 3] = (byte)sectorCount;
            File.WriteAllBytes(path, region);
        }

        /// <summary>
        /// 位置テーブルから、チャンクの位置（セクター）を読む。
        /// </summary>
        private static int ReadSectorOffset(byte[] region, int x, int z)
        {
            int index = 4 * (x + z * 32);
            return (region[index] << 16) | (region[index + 1] << 8) | region[index + 2];
        }

        /// <summary>
        /// 値をビッグエンディアンで書き込む。
        /// </summary>
        private static void WriteBigEndian(byte[] buffer, int offset, int value, int length)
        {
            for (int i = 0; i < length; i++)
            {
                buffer[offset + i] = (byte)(value >> (8 * (length - 1 - i)));
            }
        }
    }
}
