using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ProjectCE.Core
{
    /// <summary>
    /// 고른 꾸미기 옷(부위마다 옷 id 하나). 빈 문자열은 기본 옷, <see cref="Bare"/>는 벗은 것.
    ///
    /// 번호가 아니라 id로 들고 있는 이유: 옷을 추가하거나 순서를 바꿔도 이미 저장한 차림이 다른 옷으로 바뀌지 않게.
    /// 계정(로비 서버)에는 JSON으로, 대기실에서는 문자열 하나로 주고받는다. 둘 다 밖에서 온 값이라 이상하면 기본 옷으로 읽는다.
    /// </summary>
    public readonly struct CharacterLook : IEquatable<CharacterLook>
    {
        public const int PartCount = 4;
        /// <summary>그 부위에 아무것도 입지 않는다는 id. 저장된 차림에도 들어가므로 바꾸지 않는다.</summary>
        public const string Bare = "None";

        private const int MaxIdLength = 32;
        private const char Separator = '|';

        // 계정에 저장하는 JSON의 칸 이름. 순서 = CosmeticPart. 바꾸면 이미 저장된 차림을 못 읽는다.
        private static readonly string[] JsonNames = { "hat", "top", "bottom", "shoes" };

        private readonly string _hat, _top, _bottom, _shoes;

        public CharacterLook(string hat, string top, string bottom, string shoes)
        {
            _hat = Clean(hat);
            _top = Clean(top);
            _bottom = Clean(bottom);
            _shoes = Clean(shoes);
        }

        /// <summary>그 부위에 고른 옷 id. 기본 옷이면 빈 문자열.</summary>
        public string Get(CosmeticPart part) => part switch
        {
            CosmeticPart.Hat => _hat,
            CosmeticPart.Top => _top,
            CosmeticPart.Bottom => _bottom,
            CosmeticPart.Shoes => _shoes,
            _ => null,
        } ?? "";

        /// <summary>한 부위만 바꾼 차림.</summary>
        public CharacterLook With(CosmeticPart part, string id) => new CharacterLook(
            part == CosmeticPart.Hat ? id : _hat,
            part == CosmeticPart.Top ? id : _top,
            part == CosmeticPart.Bottom ? id : _bottom,
            part == CosmeticPart.Shoes ? id : _shoes);

        /// <summary>벗은 부위를 뺀, 이 차림으로 입고 있는 것들.</summary>
        public TravelWear Worn => new TravelWear((byte)(
            (Get(CosmeticPart.Hat) != Bare ? TravelWear.Hat : 0)
            | (Get(CosmeticPart.Top) != Bare ? TravelWear.Top : 0)
            | (Get(CosmeticPart.Bottom) != Bare ? TravelWear.Bottom : 0)
            | (Get(CosmeticPart.Shoes) != Bare ? TravelWear.Shoes : 0)));

        // ---- 계정 저장 ----

        public JObject ToJson()
        {
            var json = new JObject();
            for (var i = 0; i < PartCount; i++)
            {
                json[JsonNames[i]] = Get((CosmeticPart)i);
            }

            return json;
        }

        public static CharacterLook FromJson(JToken json)
        {
            if (!(json is JObject saved))
            {
                return default;
            }

            string Read(int part) => saved[JsonNames[part]] is JValue { Type: JTokenType.String } value ? (string)value : "";
            return new CharacterLook(Read(0), Read(1), Read(2), Read(3));
        }

        // ---- 대기실 네트워크 ----

        public string Pack() => string.Join(Separator.ToString(), Get(CosmeticPart.Hat), Get(CosmeticPart.Top), Get(CosmeticPart.Bottom), Get(CosmeticPart.Shoes));

        public static CharacterLook Unpack(string packed)
        {
            // 다른 PC가 보낸 값이라 터무니없이 길면 나누지도 않는다.
            if (string.IsNullOrEmpty(packed) || packed.Length > PartCount * (MaxIdLength + 1))
            {
                return default;
            }

            var ids = packed.Split(Separator);
            return ids.Length == PartCount ? new CharacterLook(ids[0], ids[1], ids[2], ids[3]) : default;
        }

        // id는 영문·숫자·밑줄만. 아니면 기본 옷.
        private static string Clean(string id) =>
            !string.IsNullOrEmpty(id) && id.Length <= MaxIdLength &&
            id.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_')
                ? id
                : "";

        public bool Equals(CharacterLook other) => Pack() == other.Pack();
        public override bool Equals(object obj) => obj is CharacterLook other && Equals(other);
        public override int GetHashCode() => Pack().GetHashCode();
    }
}
