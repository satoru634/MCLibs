using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MCALib.Data
{
    /// <summary>
    /// MCA Reborn の jar のバージョン（META-INF/mods.toml の version。例: 7.6.12+1.20.1、7.7.0-beta.1+1.20.1）。
    /// </summary>
    /// <remarks>
    /// 比較は SemVer と同じ規則で行う。+ 以降（ビルドメタデータ。Minecraft のバージョン）は比較に使わず、
    /// -beta.N などのプレリリースは正式版より前に並べる。
    /// </remarks>
    public sealed class McaModVersion : IComparable<McaModVersion>, IEquatable<McaModVersion>
    {
        /// <summary>
        /// 新しい形式（C 形式）になった最初の版。この版から、性格の言語キーが変換後の ID（personality.upbeat など）になる。
        /// </summary>
        public static readonly McaModVersion V1DataFormat = Parse("7.7.0-beta.1");

        /// <summary>
        /// スキンの顔と髪の構成が変わった最初の版。この版から、髪は層（skins/layered_hair）で描き、顔のテクスチャは性別のフォルダが無くなり、
        /// 目の色は虹彩の部分に掛けるようになる（スキンの組み立て方式は <see cref="Utils.VillagerSkinGenerator.CreateComposer"/> で選ぶ）。
        /// </summary>
        public static readonly McaModVersion LayeredSkin = Parse("7.6.28-beta.1");

        /// <summary>
        /// 親族の判定（<c>FamilyTreeNode.isRelative</c>）が、共通の先祖がいるかの判定に変わった最初の版。
        /// それより前は、家系図の親子を 8 回までたどって着くかで判定する（<see cref="Utils.MarriageCandidateFinder"/> で使う）。
        /// </summary>
        public static readonly McaModVersion AncestorBasedRelatives = Parse("7.6.28-beta.1");

        /// <summary>
        /// メジャーバージョン
        /// </summary>
        public int Major { get; }

        /// <summary>
        /// マイナーバージョン
        /// </summary>
        public int Minor { get; }

        /// <summary>
        /// パッチバージョン
        /// </summary>
        public int Patch { get; }

        /// <summary>
        /// プレリリースの識別子（例: beta.1 なら ["beta", "1"]）。正式版なら空
        /// </summary>
        public IReadOnlyList<string> PreRelease { get; }

        /// <summary>
        /// ビルドメタデータ（+ 以降。例: 1.20.1）。無ければ空文字
        /// </summary>
        public string BuildMetadata { get; }

        /// <summary>
        /// 元の文字列（前後の空白は除く）
        /// </summary>
        public string Text { get; }

        /// <summary>
        /// プレリリース（beta など）かどうか
        /// </summary>
        public bool IsPreRelease => PreRelease.Count > 0;

        /// <summary>
        /// 解析済みの値から作る。
        /// </summary>
        private McaModVersion(int major, int minor, int patch, IReadOnlyList<string> preRelease, string buildMetadata, string text)
        {
            Major = major;
            Minor = minor;
            Patch = patch;
            PreRelease = preRelease;
            BuildMetadata = buildMetadata;
            Text = text;
        }

        /// <summary>
        /// バージョンの文字列を解析する。
        /// </summary>
        /// <param name="text">バージョンの文字列</param>
        /// <returns>バージョン</returns>
        /// <exception cref="FormatException">バージョンの形になっていないとき</exception>
        static public McaModVersion Parse(string text)
        {
            if (!TryParse(text, out McaModVersion? version))
            {
                throw new FormatException($"Invalid MCA version: {text}");
            }

            return version;
        }

        /// <summary>
        /// バージョンの文字列を解析する。
        /// </summary>
        /// <remarks>
        /// 形は「&lt;メジャー&gt;[.&lt;マイナー&gt;[.&lt;パッチ&gt;]][-&lt;プレリリース&gt;][+&lt;ビルドメタデータ&gt;]」。
        /// 省略したマイナー・パッチは 0 とする。数値の部分は 0 以上の整数。
        /// プレリリースとビルドメタデータは、ドット区切りの空でない識別子（英数字と - だけ。SemVer と同じ）。
        /// + や - の後ろが空のとき、+ が2つ以上あるときは失敗する。
        /// </remarks>
        /// <param name="text">バージョンの文字列（null・空なら失敗）</param>
        /// <param name="version">解析したバージョン（失敗したときは null）</param>
        /// <returns>解析できたら true</returns>
        static public bool TryParse(string? text, [NotNullWhen(true)] out McaModVersion? version)
        {
            version = null;
            string trimmed = text?.Trim() ?? "";
            if (trimmed == "")
            {
                return false;
            }

            // + 以降はビルドメタデータ（比較には使わない）
            string core = trimmed;
            string buildMetadata = "";
            int plus = core.IndexOf('+');
            if (plus >= 0)
            {
                buildMetadata = core.Substring(plus + 1);
                core = core.Substring(0, plus);
                if (!AreValidIdentifiers(buildMetadata))
                {
                    return false;
                }
            }

            // - 以降はプレリリース
            string[] preRelease = Array.Empty<string>();
            int hyphen = core.IndexOf('-');
            if (hyphen >= 0)
            {
                string preReleaseText = core.Substring(hyphen + 1);
                core = core.Substring(0, hyphen);
                if (!AreValidIdentifiers(preReleaseText))
                {
                    return false;
                }

                preRelease = preReleaseText.Split('.');
            }

            string[] numbers = core.Split('.');
            if (numbers.Length > 3)
            {
                return false;
            }

            var parts = new int[3];
            for (int i = 0; i < numbers.Length; i++)
            {
                if ((numbers[i] == "") || !numbers[i].All(char.IsAsciiDigit)
                    || !int.TryParse(numbers[i], NumberStyles.None, CultureInfo.InvariantCulture, out parts[i]))
                {
                    return false;
                }
            }

            version = new McaModVersion(parts[0], parts[1], parts[2], preRelease, buildMetadata, trimmed);
            return true;
        }

        /// <summary>
        /// プレリリース・ビルドメタデータの識別子の並びが SemVer の形か確かめる。
        /// </summary>
        /// <param name="text">ドット区切りの識別子の並び（例: beta.1、1.20.1）</param>
        /// <returns>空でない識別子（英数字と - だけ）がドットで区切られていれば true</returns>
        static private bool AreValidIdentifiers(string text)
        {
            return text.Split('.').All(id => (id != "") && id.All(c => char.IsAsciiLetterOrDigit(c) || (c == '-')));
        }

        /// <summary>
        /// バージョンを比べる（SemVer の規則。ビルドメタデータは比べない）。
        /// </summary>
        /// <param name="other">比べる相手（null はどのバージョンよりも前）</param>
        /// <returns>この版が前なら負、同じなら 0、後なら正</returns>
        public int CompareTo(McaModVersion? other)
        {
            if (other is null)
            {
                return 1;
            }

            int result = Major.CompareTo(other.Major);
            if (result == 0)
            {
                result = Minor.CompareTo(other.Minor);
            }

            if (result == 0)
            {
                result = Patch.CompareTo(other.Patch);
            }

            return result != 0 ? result : ComparePreRelease(PreRelease, other.PreRelease);
        }

        /// <summary>
        /// プレリリースを比べる（SemVer の規則）。
        /// </summary>
        /// <remarks>
        /// 正式版（識別子なし）はプレリリースより後。識別子は前から順に比べ、数字だけの識別子は数値で、
        /// それ以外は文字コード順で比べる。数字だけの識別子は、それ以外の識別子より前。すべて同じなら、識別子の少ない方が前。
        /// </remarks>
        static private int ComparePreRelease(IReadOnlyList<string> a, IReadOnlyList<string> b)
        {
            if ((a.Count == 0) || (b.Count == 0))
            {
                return b.Count.CompareTo(a.Count);
            }

            for (int i = 0; (i < a.Count) && (i < b.Count); i++)
            {
                bool aNumeric = a[i].All(char.IsAsciiDigit);
                bool bNumeric = b[i].All(char.IsAsciiDigit);
                int result;
                if (aNumeric && bNumeric)
                {
                    // 桁数の多い数字は大きい（先頭の 0 を除いて比べる。int に収まらない数字も比べられる）
                    string aDigits = a[i].TrimStart('0');
                    string bDigits = b[i].TrimStart('0');
                    result = aDigits.Length != bDigits.Length
                        ? aDigits.Length.CompareTo(bDigits.Length)
                        : string.CompareOrdinal(aDigits, bDigits);
                }
                else if (aNumeric != bNumeric)
                {
                    result = aNumeric ? -1 : 1;
                }
                else
                {
                    result = string.CompareOrdinal(a[i], b[i]);
                }

                if (result != 0)
                {
                    return Math.Sign(result);
                }
            }

            return a.Count.CompareTo(b.Count);
        }

        /// <summary>
        /// 同じバージョンかどうか（ビルドメタデータは比べない）
        /// </summary>
        public bool Equals(McaModVersion? other)
        {
            return CompareTo(other) == 0;
        }

        /// <inheritdoc/>
        public override bool Equals(object? obj)
        {
            return obj is McaModVersion other && Equals(other);
        }

        /// <inheritdoc/>
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(Major);
            hash.Add(Minor);
            hash.Add(Patch);
            foreach (string id in PreRelease)
            {
                // 数字の識別子は先頭の 0 を除く（比較で同じになるものは同じハッシュにする）
                hash.Add(id.All(char.IsAsciiDigit) ? id.TrimStart('0') : id, StringComparer.Ordinal);
            }

            return hash.ToHashCode();
        }

        /// <summary>
        /// 元の文字列を返す。
        /// </summary>
        public override string ToString()
        {
            return Text;
        }

        /// <summary>
        /// 同じバージョンかどうか（ビルドメタデータは比べない。null 同士は同じ）
        /// </summary>
        public static bool operator ==(McaModVersion? left, McaModVersion? right) => left is null ? right is null : left.Equals(right);

        /// <summary>
        /// 違うバージョンかどうか
        /// </summary>
        public static bool operator !=(McaModVersion? left, McaModVersion? right) => !(left == right);

        /// <summary>
        /// 左が前のバージョンかどうか（null はどのバージョンよりも前）
        /// </summary>
        public static bool operator <(McaModVersion? left, McaModVersion? right) => Compare(left, right) < 0;

        /// <summary>
        /// 左が前か同じバージョンかどうか（null はどのバージョンよりも前）
        /// </summary>
        public static bool operator <=(McaModVersion? left, McaModVersion? right) => Compare(left, right) <= 0;

        /// <summary>
        /// 左が後のバージョンかどうか（null はどのバージョンよりも前）
        /// </summary>
        public static bool operator >(McaModVersion? left, McaModVersion? right) => Compare(left, right) > 0;

        /// <summary>
        /// 左が後か同じバージョンかどうか（null はどのバージョンよりも前）
        /// </summary>
        public static bool operator >=(McaModVersion? left, McaModVersion? right) => Compare(left, right) >= 0;

        /// <summary>
        /// null を含めて比べる（null はどのバージョンよりも前）。
        /// </summary>
        static private int Compare(McaModVersion? left, McaModVersion? right)
        {
            if (left is null)
            {
                return right is null ? 0 : -1;
            }

            return left.CompareTo(right);
        }
    }
}
