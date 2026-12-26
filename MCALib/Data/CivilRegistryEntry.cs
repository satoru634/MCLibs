using System.Text.Json;
using MCToolsCommonLib.Common;

namespace MCALib.Data
{
    /// <summary>
    /// 出来事の記録の1件
    /// </summary>
    /// <remarks>
    /// 記録には翻訳キーと名前だけが入っていて、日時は無い。文は表示言語で変わるので、<see cref="GetParts"/>・<see cref="GetText"/> で呼び出すたびに作る。
    /// </remarks>
    public sealed class CivilRegistryEntry
    {
        /// <summary>
        /// 結婚の翻訳キー（引数は夫婦の名前）
        /// </summary>
        public const string MarriageKey = "events.marry";

        /// <summary>
        /// 出生の翻訳キー（引数は両親の名前）
        /// </summary>
        public const string BirthKey = "events.baby";

        /// <summary>
        /// 死亡の翻訳キーの接頭辞（Minecraft の死亡メッセージ。引数は死んだ人・相手・使った道具の順）
        /// </summary>
        public const string DeathKeyPrefix = "death.";

        /// <summary>
        /// 記録の JSON（読めないときは null）
        /// </summary>
        private readonly JsonElement? _root;

        /// <summary>
        /// 翻訳キーの引数ごとの人（名前でない引数は null）
        /// </summary>
        private readonly IReadOnlyList<CivilRegistryPerson?> _argumentPeople;

        /// <summary>
        /// 記録の文字列そのまま（JSON テキスト）
        /// </summary>
        public string Json { get; }

        /// <summary>
        /// 翻訳キー（例: events.marry。無いとき・<c>text</c> が本文になるときは空）
        /// </summary>
        public string TranslationKey { get; }

        /// <summary>
        /// 種類
        /// </summary>
        public CivilRegistryEventKind Kind { get; }

        /// <summary>
        /// 名前が出てくる人（引数の順。結婚は夫婦、出生は両親、死亡は死んだ人と、名前のある相手）
        /// </summary>
        public IReadOnlyList<CivilRegistryPerson> People { get; }

        /// <summary>
        /// コンストラクタ
        /// </summary>
        /// <param name="json">記録の文字列（JSON テキスト。読めなくても例外にせず、種類を「その他」にする）</param>
        public CivilRegistryEntry(string json)
        {
            ArgumentNullException.ThrowIfNull(json);
            Json = json;
            _root = Parse(json);
            TranslationKey = (_root is JsonElement element) ? JsonTextComponent.GetTranslationKey(element) : "";
            Kind = GetKind(TranslationKey);
            _argumentPeople = ((_root is JsonElement root) && (TranslationKey.Length > 0)) ? JsonTextComponent.GetArguments(root).Select(ReadPerson).ToList() : [];
            People = _argumentPeople.OfType<CivilRegistryPerson>().ToList();
        }

        /// <summary>
        /// 翻訳キーから種類を決める。
        /// </summary>
        /// <param name="translationKey">翻訳キー</param>
        /// <returns>種類</returns>
        public static CivilRegistryEventKind GetKind(string translationKey)
        {
            return translationKey switch
            {
                MarriageKey => CivilRegistryEventKind.Marriage,
                BirthKey => CivilRegistryEventKind.Birth,
                _ when translationKey.StartsWith(DeathKeyPrefix, StringComparison.Ordinal) => CivilRegistryEventKind.Death,
                _ => CivilRegistryEventKind.Other,
            };
        }

        /// <summary>
        /// 記録の文を作る。
        /// </summary>
        /// <param name="translate">翻訳キーから翻訳文を引く処理（無ければ null を返す）</param>
        /// <returns>文（<see cref="GetParts"/> をつなげたもの）</returns>
        public string GetText(Func<string, string?> translate)
        {
            return string.Concat(GetParts(translate).Select(part => part.Text));
        }

        /// <summary>
        /// 記録の文を、名前とそれ以外の部分に分けて作る。
        /// </summary>
        /// <remarks>
        /// 訳が無いときは「&lt;翻訳キー&gt; (&lt;名前&gt;, &lt;名前&gt;)」にする。JSON として読めない・文字が1つも無い記録は、記録の文字列をそのまま返す。
        /// </remarks>
        /// <param name="translate">翻訳キーから翻訳文を引く処理（無ければ null を返す）</param>
        /// <returns>文の部分（前から順）</returns>
        public IReadOnlyList<CivilRegistryTextPart> GetParts(Func<string, string?> translate)
        {
            ArgumentNullException.ThrowIfNull(translate);
            List<CivilRegistryTextPart> parts = new List<CivilRegistryTextPart>();
            if (_root is JsonElement root)
            {
                if (JsonTextComponent.GetTemplate(root, translate) is string template)
                {
                    AddTranslatedParts(parts, root, template, translate);
                }
                else
                {
                    AddText(parts, JsonTextComponent.ToPlainText(root, translate));
                }
            }

            return parts.Count > 0 ? parts : [new CivilRegistryTextPart(Json)];
        }

        /// <summary>
        /// 翻訳文に引数を埋め込んだ部分と、後ろに続く文（<c>extra</c>）を足す。
        /// </summary>
        /// <param name="parts">追加先</param>
        /// <param name="root">記録の JSON</param>
        /// <param name="template">翻訳文</param>
        /// <param name="translate">翻訳キーから翻訳文を引く処理</param>
        private void AddTranslatedParts(List<CivilRegistryTextPart> parts, JsonElement root, string template, Func<string, string?> translate)
        {
            IReadOnlyList<JsonElement> arguments = JsonTextComponent.GetArguments(root);
            foreach (TextTemplatePart part in JsonTextComponent.SplitTemplate(template, arguments.Count))
            {
                if (part.ArgumentIndex is not int index)
                {
                    AddText(parts, part.Text);
                    continue;
                }

                string text = JsonTextComponent.ToPlainText(arguments[index], translate);
                if (_argumentPeople[index] is CivilRegistryPerson person)
                {
                    // 名前の後ろに続く状態の表示（「 (ついていく)」など）は、名前とは別の部分にする
                    parts.Add(new CivilRegistryTextPart(person.Name, person));
                    AddText(parts, text.Substring(person.Name.Length));
                }
                else
                {
                    AddText(parts, text);
                }
            }

            if (root.TryGetProperty("extra", out JsonElement extra) && (extra.ValueKind == JsonValueKind.Array))
            {
                AddText(parts, JsonTextComponent.ToPlainText(extra, translate));
            }
        }

        /// <summary>
        /// 名前でない部分を足す（空なら何もしない）。
        /// </summary>
        /// <param name="parts">追加先</param>
        /// <param name="text">文字列</param>
        private static void AddText(List<CivilRegistryTextPart> parts, string text)
        {
            if (text.Length > 0)
            {
                parts.Add(new CivilRegistryTextPart(text));
            }
        }

        /// <summary>
        /// 記録の JSON を読む。
        /// </summary>
        /// <param name="json">JSON テキスト</param>
        /// <returns>JSON（読めなければ null）</returns>
        private static JsonElement? Parse(string json)
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(json, JsonTextComponent.DocumentOptions);
                return document.RootElement.Clone();
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// 引数から人を読む。
        /// </summary>
        /// <remarks>
        /// 名前は、文字列か、<c>text</c> に書かれている。翻訳キーの引数は、名前の無いモブの種類（<c>entity.minecraft.zombie</c>）や道具なので、人として扱わない。
        /// </remarks>
        /// <param name="argument">引数</param>
        /// <returns>人（名前でなければ null）</returns>
        private static CivilRegistryPerson? ReadPerson(JsonElement argument)
        {
            string name = (argument.ValueKind == JsonValueKind.String) ? (argument.GetString() ?? "") : GetString(argument, "text");
            return (name.Length > 0) ? new CivilRegistryPerson(name, ReadUuid(argument)) : null;
        }

        /// <summary>
        /// 名前にマウスを置いたときの表示（<c>hoverEvent</c> の <c>show_entity</c>）から UUID を読む。
        /// </summary>
        /// <param name="argument">引数</param>
        /// <returns>UUID（ハイフン区切りの小文字。無ければ空）</returns>
        private static string ReadUuid(JsonElement argument)
        {
            JsonElement? hoverEvent = GetObject(argument, "hoverEvent");
            return (GetString(hoverEvent, "action") == "show_entity") && Guid.TryParse(GetString(GetObject(hoverEvent, "contents"), "id"), out Guid uuid)
                ? uuid.ToString("D")
                : "";
        }

        /// <summary>
        /// オブジェクトの中のオブジェクトを取得する。
        /// </summary>
        /// <param name="element">要素</param>
        /// <param name="name">名前</param>
        /// <returns>オブジェクト（無ければ null）</returns>
        private static JsonElement? GetObject(JsonElement? element, string name)
        {
            return (element is JsonElement { ValueKind: JsonValueKind.Object } value) && value.TryGetProperty(name, out JsonElement property) &&
                (property.ValueKind == JsonValueKind.Object) ? property : null;
        }

        /// <summary>
        /// オブジェクトの中の文字列を取得する。
        /// </summary>
        /// <param name="element">要素</param>
        /// <param name="name">名前</param>
        /// <returns>文字列（無ければ空）</returns>
        private static string GetString(JsonElement? element, string name)
        {
            return (element is JsonElement { ValueKind: JsonValueKind.Object } value) && value.TryGetProperty(name, out JsonElement property) &&
                (property.ValueKind == JsonValueKind.String) ? (property.GetString() ?? "") : "";
        }
    }
}
