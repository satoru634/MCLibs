using fNbt;
using MCALib.Data;
using MCToolsCommonLib.Common;

namespace MCALib.Utils.Format
{
    /// <summary>
    /// MCA Reborn の村人の NBT を、A・B 形式から C 形式（MCADataVersion = 1）に変換する。
    /// </summary>
    /// <remarks>
    /// MCA 7.7.x の変換処理（net.conczin.mca.datafix の McaDataFixers.update と PersonalityAndTraitsFix）の移植。
    /// 規則は docs/mca-version-differences.md（利用側ツール）の 3・4 のとおり。
    /// <list type="bullet">
    /// <item>元の NBT は変えず、コピーに対して変換する。</item>
    /// <item>キー名を対応表（<see cref="LegacyKeys"/>）で C 形式の名前に変える。旧キーと新キーが両方あるときは新キーの値を残す。対応表に無いキーはそのまま残す。</item>
    /// <item>性格（int または文字列）を名前空間付きの ID に、特性のキーを名前空間付きの小文字の ID に、髪の色（float 3つ）を ARGB の int に変える。</item>
    /// <item>旧来の入れ子の形式（MCA のデータが <c>MCAData</c> の compound に入っている）は、中身を変換して直下に移す。</item>
    /// <item>C 形式・未知の形式（MCADataVersion が 2 以上）は変換しない（コピーだけを返す）。</item>
    /// </list>
    /// </remarks>
    public static class McaEntityNormalizer
    {
        /// <summary>
        /// 旧来の入れ子の形式で MCA のデータが入っている compound のキー
        /// </summary>
        public const string LegacyMcaDataKey = "MCAData";

        /// <summary>
        /// 染めていない髪の色（C 形式の HairColor の既定値）
        /// </summary>
        public const int UndyedHairColor = unchecked((int)0xFF000000);

        /// <summary>
        /// 旧キー → C 形式のキーの対応表（MCA の PersonalityAndTraitsFix.LEGACY_KEYS と同じ）
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> LegacyKeys = new Dictionary<string, string>
        {
            ["babyItem"] = "BabyItem",
            ["wood"] = "Wood",
            ["color"] = "Color",
            ["isProcreating"] = "IsProcreating",
            ["lastProcreation"] = "LastProcreation",
            ["memories"] = "Memories",
            ["personality"] = "Personality",
            ["traits"] = "Traits",
            ["mood"] = "Mood",
            ["moveState"] = "MoveState",
            ["activeChore"] = "ActiveChore",
            ["choreAssigningPlayer"] = "ChoreAssigningPlayer",
            ["isPanicking"] = "IsPanicking",
            ["wearArmor"] = "WearArmor",
            ["clothes"] = "Clothes",
            ["hair"] = "Hair",
            ["ageState"] = "AgeState",
            ["infectionProgress"] = "InfectionProgress",
            ["growthAmount"] = "GrowthAmount",
            ["attackStage"] = "AttackStage",
            ["hasBaby"] = "HasBaby",
            ["isBabyMale"] = "IsBabyMale",
            ["babyAge"] = "BabyAge",
            ["buildings"] = "HomeVillage",
            ["gender"] = "Gender",
            ["gene_size"] = "GeneSize",
            ["gene_width"] = "GeneWidth",
            ["gene_breast"] = "GeneBreast",
            ["gene_melanin"] = "GeneMelanin",
            ["gene_hemoglobin"] = "GeneHemoglobin",
            ["gene_eumelanin"] = "GeneEumelanin",
            ["gene_pheomelanin"] = "GenePheomelanin",
            ["gene_skin"] = "GeneSkin",
            ["gene_face"] = "GeneFace",
            ["gene_eyebrightness"] = "GeneEyeBrightness",
            ["gene_voice"] = "GeneVoice",
            ["gene_voice_tone"] = "GeneVoiceTone",
        };

        /// <summary>
        /// A・B 形式の性格の名前（列挙型の順番。小文字）
        /// </summary>
        public static readonly IReadOnlyList<string> LegacyPersonalityNames =
        [
            "unassigned",
            "athletic",
            "confident",
            "friendly",
            "flirty",
            "witty",
            "shy",
            "gloomy",
            "sensitive",
            "greedy",
            "odd",
            "lazy",
            "grumpy",
            "peppy",
        ];

        /// <summary>
        /// A・B 形式の性格の順番 → C 形式の性格の ID（MCA の PersonalityAndTraitsFix.LEGACY_PERSONALITIES と同じ）
        /// </summary>
        public static readonly IReadOnlyList<string> LegacyPersonalityIds =
        [
            "mca:unassigned",   // UNASSIGNED
            "mca:unassigned",   // ATHLETIC（特性 mca:athletic に移った）
            "mca:confident",    // CONFIDENT
            "mca:friendly",     // FRIENDLY
            "mca:flirty",       // FLIRTY
            "mca:upbeat",       // WITTY
            "mca:introverted",  // SHY
            "mca:gloomy",       // GLOOMY
            "mca:sensitive",    // SENSITIVE
            "mca:greedy",       // GREEDY
            "mca:odd",          // ODD
            "mca:relaxed",      // LAZY
            "mca:crabby",       // GRUMPY
            "mca:peppy",        // PEPPY
        ];

        /// <summary>
        /// 名前が変わった性格（名前空間 mca のパス。MCA の PersonalityAndTraitsFix.LEGACY_PERSONALITY_NAMES と同じ）
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> RenamedPersonalities = new Dictionary<string, string>
        {
            ["athletic"] = "unassigned",
            ["witty"] = "upbeat",
            ["shy"] = "introverted",
            ["lazy"] = "relaxed",
            ["grumpy"] = "crabby",
        };

        /// <summary>
        /// 性格の ATHLETIC から移った特性の ID
        /// </summary>
        public const string AthleticTraitId = "mca:athletic";

        /// <summary>
        /// 村人の NBT を C 形式に変換する。
        /// </summary>
        /// <param name="entity">村人のエンティティの NBT（compound）。変更しない</param>
        /// <returns>変換の結果</returns>
        static public McaNormalizationResult Normalize(NbtCompound entity)
        {
            McaDataFormat format = McaFormatDetector.Detect(entity);
            if (format == McaDataFormat.Unknown)
            {
                return new McaNormalizationResult(CloneCompound(entity), format, "");
            }

            (NbtCompound updated, string? personalityName) = UpdatePayload(entity, format);

            // 旧来の入れ子の形式：MCAData の中身を変換して直下に移す（MCA の McaDataFixers.update と同じ）
            if (updated.TryGet(LegacyMcaDataKey, out NbtTag? nestedTag) && (nestedTag is NbtCompound nested))
            {
                McaDataFormat nestedFormat = McaFormatDetector.Detect(nested);
                if (nestedFormat == McaDataFormat.Unknown)
                {
                    return new McaNormalizationResult(updated, format, personalityName ?? "");
                }

                (NbtCompound migratedNested, string? nestedPersonalityName) = UpdatePayload(nested, nestedFormat);
                updated.Remove(LegacyMcaDataKey);
                foreach (NbtTag tag in migratedNested.Tags.ToList())
                {
                    Put(updated, tag.Name!, tag);
                }

                // MCA のデータは入れ子の側にあるので、形式は入れ子の側のものとする。
                // 性格は入れ子の側にあればそちら（上書きされるため）、無ければ直下のもの。
                if (migratedNested.Contains("Personality"))
                {
                    personalityName = nestedPersonalityName;
                }

                return new McaNormalizationResult(updated, nestedFormat, personalityName ?? "");
            }

            return new McaNormalizationResult(updated, format, personalityName ?? "");
        }

        /// <summary>
        /// 1つの compound を C 形式にする（MCA の McaDataFixers.updatePayload に当たる）。
        /// </summary>
        /// <param name="source">変換元（変更しない）</param>
        /// <param name="format">変換元の形式</param>
        /// <returns>変換後の compound（コピー）と、変換前の性格の名前（性格が無いとき・変換しないときは null）</returns>
        static private (NbtCompound data, string? personalityName) UpdatePayload(NbtCompound source, McaDataFormat format)
        {
            if (format is McaDataFormat.V1 or McaDataFormat.Unknown)
            {
                return (CloneCompound(source), null);
            }

            (NbtCompound migrated, string? personalityName) = Rewrite(source);
            Put(migrated, McaFormatDetector.DataVersionKey, new NbtInt(McaFormatDetector.CurrentDataVersion));
            return (migrated, personalityName);
        }

        /// <summary>
        /// キー名と値を C 形式にする（MCA の PersonalityAndTraitsFix.rewrite の移植）。
        /// </summary>
        /// <param name="source">変換元（変更しない）</param>
        /// <returns>変換後の compound と、変換前の性格の名前（性格が無いときは null）</returns>
        static private (NbtCompound data, string? personalityName) Rewrite(NbtCompound source)
        {
            NbtCompound result = CreateCompound(source.Name);
            NbtTag? legacyHairRed = null;
            NbtTag? legacyHairGreen = null;
            NbtTag? legacyHairBlue = null;

            foreach (NbtTag tag in source.Tags)
            {
                string sourceKey = tag.Name ?? "";
                if (sourceKey.Length == 0)
                {
                    continue;
                }

                switch (sourceKey)
                {
                    case "hair_color_red":
                        legacyHairRed = tag;
                        continue;
                    case "hair_color_green":
                        legacyHairGreen = tag;
                        continue;
                    case "hair_color_blue":
                        legacyHairBlue = tag;
                        continue;
                }

                // 新キーは上書き、旧キーは新キーが無いときだけ入れる（どちらが先でも新キーの値が残る）
                string canonicalKey = LegacyKeys.TryGetValue(sourceKey, out string? renamed) ? renamed : sourceKey;
                if ((sourceKey == canonicalKey) || !result.Contains(canonicalKey))
                {
                    Put(result, canonicalKey, tag);
                }
            }

            // 髪の色：HairColor がまだ無いときだけ、float 3つから作る
            if (!result.Contains("HairColor") && ((legacyHairRed != null) || (legacyHairGreen != null) || (legacyHairBlue != null)))
            {
                int hairColor = ConvertLegacyHairColor(LegacyFloat(legacyHairRed), LegacyFloat(legacyHairGreen), LegacyFloat(legacyHairBlue));
                Put(result, "HairColor", new NbtInt(hairColor));
            }

            // 性格
            string? personalityName = null;
            bool legacyAthletic = false;
            if (result.TryGet("Personality", out NbtTag? personality))
            {
                legacyAthletic = IsLegacyAthletic(personality);
                personalityName = GetLegacyPersonalityName(personality);
                NbtTag? migrated = MigratePersonality(personality);
                if (migrated != null)
                {
                    Put(result, "Personality", migrated);
                }
            }

            // 特性
            result.TryGet("Traits", out NbtTag? traits);
            if ((traits != null) || legacyAthletic)
            {
                NbtTag? migrated = MigrateTraits(traits, legacyAthletic);
                if (migrated != null)
                {
                    Put(result, "Traits", migrated);
                }
            }

            return (result, personalityName);
        }

        /// <summary>
        /// A 形式の髪の色（float 3つ。0〜1）を、C 形式の HairColor（ARGB の int）に変換する。
        /// </summary>
        /// <param name="red">赤</param>
        /// <param name="green">緑</param>
        /// <param name="blue">青</param>
        /// <returns>HairColor。3つとも 0 以下なら <see cref="UndyedHairColor"/>（染めていない）</returns>
        static public int ConvertLegacyHairColor(float red, float green, float blue)
        {
            if (!((red > 0.0F) || (green > 0.0F) || (blue > 0.0F)))
            {
                return UndyedHairColor;
            }

            return UndyedHairColor | (ToColorByte(red) << 16) | (ToColorByte(green) << 8) | ToColorByte(blue);
        }

        /// <summary>
        /// A・B 形式の性格の値を、C 形式の性格の ID に変換する（MCA の PersonalityAndTraitsFix.migratePersonality の移植）。
        /// </summary>
        /// <param name="personality">性格のタグ（数値または文字列）</param>
        /// <returns>変換後のタグ（名前は付けない）。数値・文字列でないときは null（変換しない）</returns>
        static public NbtTag? MigratePersonality(NbtTag personality)
        {
            if (NbtValueReader.TryGetNumber(personality, out double number))
            {
                return new NbtString(ConvertLegacyPersonality(TruncateToInt(number)));
            }

            if (personality is NbtString s)
            {
                return new NbtString(ConvertPersonalityName(s.Value ?? ""));
            }

            return null;
        }

        /// <summary>
        /// A・B 形式の性格の順番を、C 形式の性格の ID に変換する。
        /// </summary>
        /// <param name="ordinal">性格の順番</param>
        /// <returns>性格の ID。範囲外なら mca:unassigned</returns>
        static public string ConvertLegacyPersonality(int ordinal)
        {
            return (ordinal >= 0) && (ordinal < LegacyPersonalityIds.Count) ? LegacyPersonalityIds[ordinal] : LegacyPersonalityIds[0];
        }

        /// <summary>
        /// 文字列で入っている性格（<c>witty</c>、<c>mca:witty</c>、<c>mca:upbeat</c> など）を、C 形式の性格の ID に変換する。
        /// </summary>
        /// <param name="value">性格の文字列</param>
        /// <returns>性格の ID（名前空間付き。名前空間 mca の古い名前は新しい名前に変える。パスが空なら unassigned）</returns>
        static public string ConvertPersonalityName(string value)
        {
            (string ns, string path) = SplitId(value);
            if (ns == "mca")
            {
                path = RenamedPersonalities.TryGetValue(path, out string? renamed) ? renamed : path;
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                path = "unassigned";
            }

            return $"{ns}:{path}";
        }

        /// <summary>
        /// 特性の ID を C 形式にする（小文字にし、<c>:</c> が無ければ <c>mca:</c> を付ける）。
        /// </summary>
        /// <param name="traitId">特性の ID（<c>ALBINISM</c> など）</param>
        /// <returns>C 形式の特性の ID（<c>mca:albinism</c> など）</returns>
        static public string ConvertTraitId(string traitId)
        {
            string normalized = traitId.ToLowerInvariant();
            return normalized.Contains(':') ? normalized : $"mca:{normalized}";
        }

        /// <summary>
        /// 性格が ATHLETIC（特性に移った性格）かどうかを返す（MCA の PersonalityAndTraitsFix.isLegacyAthletic の移植）。
        /// </summary>
        static private bool IsLegacyAthletic(NbtTag personality)
        {
            if (NbtValueReader.TryGetNumber(personality, out double number))
            {
                return TruncateToInt(number) == 1;
            }

            string value = (personality as NbtString)?.Value?.ToLowerInvariant() ?? "";
            return (value == "athletic") || (value == "mca:athletic");
        }

        /// <summary>
        /// 変換前の性格の名前を取得する（表示名を変換前の名前で引くため）。
        /// </summary>
        /// <param name="personality">性格のタグ（数値または文字列）</param>
        /// <returns>性格の名前（小文字。名前空間 mca は付けない）。数値・文字列でないときは null</returns>
        static private string? GetLegacyPersonalityName(NbtTag personality)
        {
            if (NbtValueReader.TryGetNumber(personality, out double number))
            {
                int ordinal = TruncateToInt(number);
                return (ordinal >= 0) && (ordinal < LegacyPersonalityNames.Count) ? LegacyPersonalityNames[ordinal] : LegacyPersonalityNames[0];
            }

            if (personality is NbtString s)
            {
                (string ns, string path) = SplitId(s.Value ?? "");
                if (string.IsNullOrWhiteSpace(path))
                {
                    path = LegacyPersonalityNames[0];
                }

                return ns == "mca" ? path : $"{ns}:{path}";
            }

            return null;
        }

        /// <summary>
        /// 特性を C 形式にする（MCA の PersonalityAndTraitsFix.migrateTraits の移植）。
        /// </summary>
        /// <param name="traits">特性のタグ（無いときは null）</param>
        /// <param name="addAthletic">特性 mca:athletic を足すか</param>
        /// <returns>変換後の特性（名前は付けない）。特性が compound でないときは null（変換しない）</returns>
        static private NbtCompound? MigrateTraits(NbtTag? traits, bool addAthletic)
        {
            var result = new NbtCompound();
            if (traits != null)
            {
                if (traits is not NbtCompound source)
                {
                    return null;
                }

                foreach (NbtTag tag in source.Tags)
                {
                    string sourceId = tag.Name ?? "";
                    if (sourceId.Length == 0)
                    {
                        continue;
                    }

                    // 名前空間付きの ID は、名前空間の無い同じ ID より優先する
                    string canonicalId = ConvertTraitId(sourceId);
                    if (sourceId.Contains(':') || !result.Contains(canonicalId))
                    {
                        Put(result, canonicalId, tag);
                    }
                }
            }

            if (addAthletic)
            {
                Put(result, AthleticTraitId, new NbtByte(1));
            }

            return result;
        }

        /// <summary>
        /// ID を名前空間とパスに分ける（小文字にする。<c>:</c> が無ければ名前空間は mca）。
        /// </summary>
        static private (string ns, string path) SplitId(string value)
        {
            string normalized = value.ToLowerInvariant();
            int colon = normalized.IndexOf(':');
            return colon >= 0 ? (normalized[..colon], normalized[(colon + 1)..]) : ("mca", normalized);
        }

        /// <summary>
        /// 髪の色のタグの値を取得する（数値でないとき・無いときは 0）。
        /// </summary>
        static private float LegacyFloat(NbtTag? tag)
        {
            return NbtValueReader.TryGetNumber(tag, out double value) ? (float)value : 0.0F;
        }

        /// <summary>
        /// 0〜1 の色の値を 0〜255 にする（Java の Math.round と同じく 0.5 は切り上げ。範囲外は丸める）。
        /// </summary>
        static private int ToColorByte(float value)
        {
            float scaled = value * 255.0F;
            if (float.IsNaN(scaled))
            {
                return 0;
            }

            return (int)Math.Clamp(MathF.Floor(scaled + 0.5F), 0.0F, 255.0F);
        }

        /// <summary>
        /// 数値を 0 の方向に切り捨てて int にする（Java の Number.intValue と同じ。範囲外は丸め、NaN は 0）。
        /// </summary>
        static private int TruncateToInt(double value)
        {
            if (double.IsNaN(value))
            {
                return 0;
            }

            return (int)Math.Clamp(Math.Truncate(value), int.MinValue, int.MaxValue);
        }

        /// <summary>
        /// compound をコピーする。
        /// </summary>
        static private NbtCompound CloneCompound(NbtCompound source)
        {
            return (NbtCompound)source.Clone();
        }

        /// <summary>
        /// 名前を指定して空の compound を作る（名前が null なら名前なし）。
        /// </summary>
        static private NbtCompound CreateCompound(string? name)
        {
            return name == null ? new NbtCompound() : new NbtCompound(name);
        }

        /// <summary>
        /// タグのコピーに名前を付けて compound に入れる。同じ名前のタグがあれば置き換える。
        /// </summary>
        static private void Put(NbtCompound target, string key, NbtTag tag)
        {
            var copy = (NbtTag)tag.Clone();
            copy.Name = key;
            target.Remove(key);
            target.Add(copy);
        }
    }
}
