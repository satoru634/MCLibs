using System.Text.Json;
using MCToolsCommonLib.BaseData;

namespace MCModelRenderer.Utils
{
    /// <summary>
    /// 上から見たときのブロックのテクスチャ
    /// </summary>
    /// <param name="Texture">テクスチャの場所（例: minecraft:block/stone）</param>
    /// <param name="IsTinted">ゲームが色を付けることのある面か（モデルの <c>tintindex</c>。上の面が無く、代わりのテクスチャを使うときは true）</param>
    /// <param name="IsUpright">形はあるが、上を向いている面が無いか（草・花・つるなど、立っている板だけのブロック）</param>
    internal sealed record TopTexture(string Texture, bool IsTinted, bool IsUpright = false);

    /// <summary>
    /// ブロックの状態から、上の面のテクスチャを探す（blockstates とモデルの JSON を読む）
    /// </summary>
    /// <remarks>
    /// スレッドセーフではない。
    /// </remarks>
    /// <param name="jars">jar の読み込み部品</param>
    internal sealed class BlockTextureResolver(ResourceJars jars)
    {
        /// <summary>
        /// 親をたどる数の上限（自分自身や互いを親にしているモデルで、止まらなくならないようにする）
        /// </summary>
        private const int MaxParents = 32;

        /// <summary>
        /// JSON の読み方（MOD のファイルには、コメントや余分なコンマが入っていることがある）
        /// </summary>
        private static readonly JsonDocumentOptions JsonOptions = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

        /// <summary>
        /// 読んだ blockstates（ブロック ID → 内容。無い・壊れているときは null）
        /// </summary>
        private readonly Dictionary<string, JsonElement?> _blockStates = [];

        /// <summary>
        /// 読んだモデル（場所 → 内容。無い・壊れているときは null）
        /// </summary>
        private readonly Dictionary<string, JsonElement?> _models = [];

        /// <summary>
        /// 上の面のテクスチャを探す。上の面が無ければ、代わりに壊したときの破片（<c>particle</c>）のテクスチャを返す。
        /// </summary>
        /// <param name="block">ブロックの状態</param>
        /// <returns>テクスチャ。blockstates・モデル・テクスチャの指定が見つからないときは null</returns>
        public TopTexture? Find(BlockState block)
        {
            if (!_blockStates.TryGetValue(block.Name, out JsonElement? root))
            {
                root = ReadJson(block.Name, "blockstates");
                _blockStates[block.Name] = root;
            }

            if (root is not JsonElement definition)
            {
                return null;
            }

            TopFace? best = null;
            string? particle = null;
            bool hasElements = false;
            bool hasTopSide = false;
            foreach ((string model, int rotationX) in FindModels(definition, block))
            {
                (JsonElement? elements, Dictionary<string, string> textures) = LoadModel(model);
                if ((elements is JsonElement list) && (FindTopFace(list, rotationX, textures) is TopFace face) && ((best == null) || face.IsBetterThan(best)))
                {
                    best = face;
                }

                hasElements |= elements?.GetArrayLength() > 0;

                // 面があるかだけを見る（独自の方式のモデルでは、上の面があっても、テクスチャが決まらないことがある）
                hasTopSide |= elements?.EnumerateArray().Any(element => GetFace(element, GetTopSide(rotationX)) != null) ?? false;
                particle ??= ResolveTexture("#particle", textures);
            }

            if (best != null)
            {
                return new TopTexture(best.Texture, best.IsTinted);
            }

            return (particle != null) ? new TopTexture(particle, true, hasElements && !hasTopSide) : null;
        }

        /// <summary>
        /// リソースの場所（minecraft:block/stone など）から、jar の中のパスを作る。
        /// </summary>
        /// <param name="location">場所（名前空間が無ければ minecraft）</param>
        /// <param name="folder">フォルダ（blockstates・models・textures）</param>
        /// <param name="extension">拡張子</param>
        public static string GetPath(string location, string folder, string extension)
        {
            int colon = location.IndexOf(':');
            string nameSpace = (colon <= 0) ? "minecraft" : location[..colon];
            return $"assets/{nameSpace}/{folder}/{location[(colon + 1)..]}{extension}";
        }

        /// <summary>
        /// JSON を読む。
        /// </summary>
        /// <returns>内容。無い・壊れている・オブジェクトでないときは null</returns>
        private JsonElement? ReadJson(string location, string folder)
        {
            return ParseObject(jars.Read(GetPath(location, folder, ".json")));
        }

        /// <summary>
        /// JSON のオブジェクトを解析する。
        /// </summary>
        /// <param name="data">JSON（null なら null を返す）</param>
        /// <returns>内容。壊れている・オブジェクトでないときは null</returns>
        public static JsonElement? ParseObject(byte[]? data)
        {
            if (data == null)
            {
                return null;
            }

            try
            {
                // BOM があると例外になるので除く
                ReadOnlyMemory<byte> json = data.AsSpan().StartsWith("\uFEFF"u8) ? data.AsMemory(3) : data;
                using JsonDocument document = JsonDocument.Parse(json, JsonOptions);
                return (document.RootElement.ValueKind == JsonValueKind.Object) ? document.RootElement.Clone() : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// オブジェクトの値を取得する。
        /// </summary>
        /// <returns>値。オブジェクトでない・キーが無い・型が違うときは null</returns>
        public static JsonElement? Get(JsonElement? parent, string key, JsonValueKind kind)
        {
            return (parent is JsonElement { ValueKind: JsonValueKind.Object } element) && element.TryGetProperty(key, out JsonElement value) && (value.ValueKind == kind)
                ? value
                : null;
        }

        /// <summary>
        /// ブロックの状態に合うモデルを探す。
        /// </summary>
        /// <returns>モデルの場所と、X 軸の回転（度）</returns>
        private static IEnumerable<(string Model, int RotationX)> FindModels(JsonElement definition, BlockState block)
        {
            List<JsonElement> applied = [];
            if (Get(definition, "variants", JsonValueKind.Object) is JsonElement variants)
            {
                List<JsonProperty> all = variants.EnumerateObject().ToList();
                List<JsonProperty> matched = all.Where(variant => MatchesVariant(variant.Name, block)).ToList();

                // プロパティが足りないなどで合うものが無ければ、最初のものを使う（色を求めるだけなので、向きなどが違ってもよい）
                applied.AddRange((matched.Count > 0 ? matched : all).Take(1).Select(variant => variant.Value));
            }

            if (Get(definition, "multipart", JsonValueKind.Array) is JsonElement parts)
            {
                List<JsonElement> all = parts.EnumerateArray().Where(part => (part.ValueKind == JsonValueKind.Object) && part.TryGetProperty("apply", out _)).ToList();
                List<JsonElement> matched = all.Where(part => !part.TryGetProperty("when", out JsonElement when) || MatchesCondition(when, block)).ToList();
                applied.AddRange((matched.Count > 0 ? matched : all.Take(1)).Select(part => part.GetProperty("apply")));
            }

            foreach (JsonElement apply in applied)
            {
                // 配列は、どれかがランダムに選ばれるもの。最初のものを使う
                JsonElement? variant = (apply.ValueKind != JsonValueKind.Array) ? apply : (apply.GetArrayLength() > 0) ? apply[0] : null;
                if (Get(variant, "model", JsonValueKind.String)?.GetString() is string model)
                {
                    yield return (model, (int)GetNumber(Get(variant, "x", JsonValueKind.Number), 0));
                }
            }
        }

        /// <summary>
        /// variants のキー（facing=north,half=top など）が、ブロックの状態に合うか調べる。
        /// </summary>
        private static bool MatchesVariant(string key, BlockState block)
        {
            return key.Split(',', StringSplitOptions.RemoveEmptyEntries).All(condition =>
            {
                string[] pair = condition.Split('=', 2);
                return (pair.Length < 2) || (block.Properties.TryGetValue(pair[0].Trim(), out string? value) && (value == pair[1].Trim()));
            });
        }

        /// <summary>
        /// multipart の条件（<c>when</c>）が、ブロックの状態に合うか調べる。
        /// </summary>
        private static bool MatchesCondition(JsonElement when, BlockState block)
        {
            return (when.ValueKind == JsonValueKind.Object) && when.EnumerateObject().All(condition =>
            {
                if (condition.Value.ValueKind == JsonValueKind.Array)
                {
                    return (condition.Name == "OR")
                        ? condition.Value.EnumerateArray().Any(child => MatchesCondition(child, block))
                        : condition.Value.EnumerateArray().All(child => MatchesCondition(child, block));
                }

                // 値は「side|up」のように複数書ける。先頭の「!」は、どれでもないことを表す（true・数値で書かれていることもある）
                string expected = (condition.Value.ValueKind == JsonValueKind.String) ? condition.Value.GetString()! : condition.Value.GetRawText();
                bool negated = expected.StartsWith('!');
                return block.Properties.TryGetValue(condition.Name, out string? value) && (expected.TrimStart('!').Split('|').Contains(value) != negated);
            });
        }

        /// <summary>
        /// モデルを、親をたどって読む。
        /// </summary>
        /// <returns>elements（子に近いものを使う。無ければ null）と、テクスチャの表（子の値を優先）</returns>
        private (JsonElement? Elements, Dictionary<string, string> Textures) LoadModel(string location)
        {
            JsonElement? elements = null;
            Dictionary<string, string> textures = [];
            string? next = location;
            for (int i = 0; (next != null) && (i < MaxParents); i++)
            {
                if (!_models.TryGetValue(next, out JsonElement? model))
                {
                    model = ReadJson(next, "models");
                    _models[next] = model;
                }

                elements ??= Get(model, "elements", JsonValueKind.Array);
                if (Get(model, "textures", JsonValueKind.Object) is JsonElement table)
                {
                    foreach (JsonProperty texture in table.EnumerateObject().Where(texture => texture.Value.ValueKind == JsonValueKind.String))
                    {
                        textures.TryAdd(texture.Name, texture.Value.GetString()!);
                    }
                }

                next = Get(model, "parent", JsonValueKind.String)?.GetString();
            }

            return (elements, textures);
        }

        /// <summary>
        /// モデルを X 軸で回したときに、上に来る面を求める（例: 横向きの原木は x=90 で、モデルの south が上になる）。
        /// </summary>
        private static string GetTopSide(int rotationX)
        {
            return (((rotationX % 360) + 360) % 360) switch
            {
                90 => "south",
                180 => "down",
                270 => "north",
                _ => "up",
            };
        }

        /// <summary>
        /// 要素の面を取得する。
        /// </summary>
        /// <returns>面。無いときは null</returns>
        private static JsonElement? GetFace(JsonElement element, string side)
        {
            return Get(Get(element, "faces", JsonValueKind.Object), side, JsonValueKind.Object);
        }

        /// <summary>
        /// 上を向いている面のうち、いちばん広いもの（同じ広さなら高いもの）を探す。
        /// </summary>
        private static TopFace? FindTopFace(JsonElement elements, int rotationX, Dictionary<string, string> textures)
        {
            string side = GetTopSide(rotationX);
            TopFace? best = null;
            foreach (JsonElement element in elements.EnumerateArray())
            {
                if ((GetFace(element, side) is not JsonElement face)
                    || (Get(face, "texture", JsonValueKind.String)?.GetString() is not string name)
                    || (ResolveTexture(name, textures) is not string texture)
                    || !TryGetPoint(element, "from", out double[] from) || !TryGetPoint(element, "to", out double[] to))
                {
                    continue;
                }

                bool isVertical = side is "up" or "down";
                double area = Math.Abs((to[0] - from[0]) * (isVertical ? (to[2] - from[2]) : (to[1] - from[1])));
                double height = side switch
                {
                    "up" => to[1],
                    "down" => -from[1],
                    "south" => to[2],
                    _ => -from[2],
                };
                var candidate = new TopFace(texture, Get(face, "tintindex", JsonValueKind.Number) is JsonElement tint && (GetNumber(tint, -1) >= 0), area, height);
                if ((area > 0) && ((best == null) || candidate.IsBetterThan(best)))
                {
                    best = candidate;
                }
            }

            return best;
        }

        /// <summary>
        /// テクスチャの変数（#top など）を、場所になるまでたどる。
        /// </summary>
        /// <returns>場所。変数が決まっていないときは null</returns>
        private static string? ResolveTexture(string name, Dictionary<string, string> textures)
        {
            for (int i = 0; i < MaxParents; i++)
            {
                // # の無い変数名も、同じ名前の変数があれば変数とみなす（Minecraft も受け付ける）
                string key = name.TrimStart('#');
                if (!textures.TryGetValue(key, out string? value))
                {
                    return name.StartsWith('#') ? null : name;
                }

                name = value;
            }

            return null;
        }

        /// <summary>
        /// 座標（3つの数の配列）を読む。
        /// </summary>
        private static bool TryGetPoint(JsonElement element, string key, out double[] point)
        {
            point = (Get(element, key, JsonValueKind.Array) is JsonElement array) ? array.EnumerateArray().Select(value => GetNumber(value, double.NaN)).ToArray() : [];
            return (point.Length == 3) && point.All(double.IsFinite);
        }

        /// <summary>
        /// 数を読む。
        /// </summary>
        private static double GetNumber(JsonElement? element, double defaultValue)
        {
            return (element is JsonElement { ValueKind: JsonValueKind.Number } number) && number.TryGetDouble(out double value) ? value : defaultValue;
        }

        /// <summary>
        /// 上を向いている面
        /// </summary>
        private sealed record TopFace(string Texture, bool IsTinted, double Area, double Height)
        {
            /// <summary>
            /// こちらのほうが、上から見たときの色として合っているか（広いほう。同じ広さなら高いほう）
            /// </summary>
            public bool IsBetterThan(TopFace other) => (Area > other.Area) || ((Area == other.Area) && (Height > other.Height));
        }
    }
}
