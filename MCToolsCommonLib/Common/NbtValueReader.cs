using fNbt;

namespace MCToolsCommonLib.Common
{
    /// <summary>
    /// NBT の compound から値を読み取る補助。キーが無いときや型が違うときは、例外にせず既定値を返す。
    /// </summary>
    /// <remarks>
    /// 数値は、Minecraft と同じく数値の型（byte・short・int・long・float・double）を問わず読み、要求された型に変換する。
    /// 小数から整数への変換は切り捨て（負の方向）で、型の範囲を超える値は範囲内に丸める。NaN は 0 とする。
    /// 小数を返すメソッド（<see cref="GetFloat"/>・<see cref="GetDouble"/>）は、NaN・無限大を既定値にする
    /// （JSON に書けず、計算にも使えないため）。double から float に変換して無限大になる値も同じ。
    /// </remarks>
    public static class NbtValueReader
    {
        /// <summary>
        /// タグが数値（byte・short・int・long・float・double）かどうかを返す。
        /// </summary>
        /// <param name="tag">タグ</param>
        /// <returns>数値のタグなら true</returns>
        static public bool IsNumeric(NbtTag? tag)
        {
            return tag?.TagType is NbtTagType.Byte or NbtTagType.Short or NbtTagType.Int
                or NbtTagType.Long or NbtTagType.Float or NbtTagType.Double;
        }

        /// <summary>
        /// 数値のタグの値を double で取得する。
        /// </summary>
        /// <param name="tag">タグ</param>
        /// <param name="value">値（数値でなければ 0）</param>
        /// <returns>数値のタグなら true</returns>
        static public bool TryGetNumber(NbtTag? tag, out double value)
        {
            switch (tag)
            {
                case NbtByte b:
                    // Minecraft の byte は符号付き
                    value = (sbyte)b.Value;
                    return true;
                case NbtShort s:
                    value = s.Value;
                    return true;
                case NbtInt i:
                    value = i.Value;
                    return true;
                case NbtLong l:
                    value = l.Value;
                    return true;
                case NbtFloat f:
                    value = f.Value;
                    return true;
                case NbtDouble d:
                    value = d.Value;
                    return true;
                default:
                    value = 0;
                    return false;
            }
        }

        /// <summary>
        /// int の値を取得する。
        /// </summary>
        /// <param name="tag">compound のタグ</param>
        /// <param name="key">キー</param>
        /// <param name="defaultValue">キーが無いとき・数値でないときの値</param>
        /// <returns>値</returns>
        static public int GetInt(NbtTag? tag, string key, int defaultValue = 0)
        {
            NbtTag? child = GetTag(tag, key);
            switch (child)
            {
                case NbtByte b:
                    return (sbyte)b.Value;
                case NbtShort s:
                    return s.Value;
                case NbtInt i:
                    return i.Value;
                case NbtLong l:
                    // Minecraft（Java）の (int) と同じく下位 32 ビットを使う
                    return unchecked((int)l.Value);
                case NbtFloat f:
                    return FloorToInt(f.Value);
                case NbtDouble d:
                    return FloorToInt(d.Value);
                default:
                    return defaultValue;
            }
        }

        /// <summary>
        /// long の値を取得する。
        /// </summary>
        /// <param name="tag">compound のタグ</param>
        /// <param name="key">キー</param>
        /// <param name="defaultValue">キーが無いとき・数値でないときの値</param>
        /// <returns>値</returns>
        static public long GetLong(NbtTag? tag, string key, long defaultValue = 0)
        {
            NbtTag? child = GetTag(tag, key);
            switch (child)
            {
                case NbtLong l:
                    return l.Value;
                case NbtFloat f:
                    return FloorToLong(f.Value);
                case NbtDouble d:
                    return FloorToLong(d.Value);
                default:
                    return TryGetNumber(child, out double value) ? (long)value : defaultValue;
            }
        }

        /// <summary>
        /// float の値を取得する。
        /// </summary>
        /// <param name="tag">compound のタグ</param>
        /// <param name="key">キー</param>
        /// <param name="defaultValue">キーが無いとき・数値でないとき・NaN や無限大のときの値</param>
        /// <returns>値</returns>
        static public float GetFloat(NbtTag? tag, string key, float defaultValue = 0.0F)
        {
            NbtTag? child = GetTag(tag, key);
            float result;
            if (child is NbtFloat f)
            {
                result = f.Value;
            }
            else if (TryGetNumber(child, out double value))
            {
                result = (float)value;
            }
            else
            {
                return defaultValue;
            }

            return float.IsFinite(result) ? result : defaultValue;
        }

        /// <summary>
        /// double の値を取得する。
        /// </summary>
        /// <param name="tag">compound のタグ</param>
        /// <param name="key">キー</param>
        /// <param name="defaultValue">キーが無いとき・数値でないとき・NaN や無限大のときの値</param>
        /// <returns>値</returns>
        static public double GetDouble(NbtTag? tag, string key, double defaultValue = 0.0)
        {
            return TryGetNumber(GetTag(tag, key), out double value) && double.IsFinite(value) ? value : defaultValue;
        }

        /// <summary>
        /// 真偽値を取得する。Minecraft と同じく、数値が 0 以外なら true とする。
        /// </summary>
        /// <param name="tag">compound のタグ</param>
        /// <param name="key">キー</param>
        /// <param name="defaultValue">キーが無いとき・数値でないときの値</param>
        /// <returns>値</returns>
        static public bool GetBool(NbtTag? tag, string key, bool defaultValue = false)
        {
            NbtTag? child = GetTag(tag, key);
            if (!IsNumeric(child))
            {
                return defaultValue;
            }

            return GetInt(tag, key) != 0;
        }

        /// <summary>
        /// 文字列の値を取得する。
        /// </summary>
        /// <param name="tag">compound のタグ</param>
        /// <param name="key">キー</param>
        /// <param name="defaultValue">キーが無いとき・文字列でないときの値</param>
        /// <returns>値</returns>
        static public string GetString(NbtTag? tag, string key, string defaultValue = "")
        {
            return GetTag(tag, key) is NbtString s ? s.Value ?? defaultValue : defaultValue;
        }

        /// <summary>
        /// int の配列を取得する。
        /// </summary>
        /// <param name="tag">compound のタグ</param>
        /// <param name="key">キー</param>
        /// <returns>値。キーが無いとき・int の配列でないときは空の配列</returns>
        static public int[] GetIntArray(NbtTag? tag, string key)
        {
            return GetTag(tag, key) is NbtIntArray array ? array.Value : [];
        }

        /// <summary>
        /// compound を取得する。
        /// </summary>
        /// <param name="tag">compound のタグ</param>
        /// <param name="key">キー</param>
        /// <returns>compound。キーが無いとき・compound でないときは null</returns>
        static public NbtCompound? GetCompound(NbtTag? tag, string key)
        {
            return GetTag(tag, key) as NbtCompound;
        }

        /// <summary>
        /// リストを取得する。
        /// </summary>
        /// <param name="tag">compound のタグ</param>
        /// <param name="key">キー</param>
        /// <returns>リスト。キーが無いとき・リストでないときは null</returns>
        static public NbtList? GetList(NbtTag? tag, string key)
        {
            return GetTag(tag, key) as NbtList;
        }

        /// <summary>
        /// compound からキーのタグを取得する。
        /// </summary>
        /// <param name="tag">compound のタグ</param>
        /// <param name="key">キー</param>
        /// <returns>タグ。compound でないとき・キーが無いときは null</returns>
        static private NbtTag? GetTag(NbtTag? tag, string key)
        {
            if ((tag is NbtCompound compound) && compound.TryGet(key, out NbtTag? child))
            {
                return child;
            }

            return null;
        }

        /// <summary>
        /// 小数を負の方向に切り捨てて int にする。範囲外は int の範囲に丸め、NaN は 0 とする（Java の (int) と同じ）。
        /// </summary>
        static private int FloorToInt(double value)
        {
            if (double.IsNaN(value))
            {
                return 0;
            }

            return (int)Math.Clamp(Math.Floor(value), int.MinValue, int.MaxValue);
        }

        /// <summary>
        /// 小数を負の方向に切り捨てて long にする。範囲外は long の範囲に丸め、NaN は 0 とする（Java の (long) と同じ）。
        /// </summary>
        static private long FloorToLong(double value)
        {
            if (double.IsNaN(value))
            {
                return 0;
            }

            double floor = Math.Floor(value);
            if (floor >= long.MaxValue)
            {
                return long.MaxValue;
            }

            if (floor <= long.MinValue)
            {
                return long.MinValue;
            }

            return (long)floor;
        }
    }
}
